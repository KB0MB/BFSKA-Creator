using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using BfskaCreator.Core;

namespace BfskaCreator.Interop
{
    public interface IAnimationReader : IDisposable
    {
        List<Bone> Bones { get; }
        List<Clip> Clips { get; }
        double Fps { get; }
        AnimationData Read(Clip clip,Settings settings,CancellationToken token);
    }

    public sealed class FbxReader : IAnimationReader
    {
        readonly object gate=new object();
        readonly DateTime modified;
        Process worker;
        BinaryReader input;
        BinaryWriter output;
        bool disposed;
        public List<Bone> Bones { get; private set; }
        public List<Clip> Clips { get; }=new List<Clip>();
        public double Fps { get; private set; }
        public string FileName { get; }
        internal int WorkerId { get { return worker.Id; } }

        public FbxReader(string path):this(path,CancellationToken.None) { }
        internal FbxReader(string path,CancellationToken token)
        {
            FileName=Path.GetFullPath(path);
            modified=File.GetLastWriteTimeUtc(FileName);
            Start(token);
        }

        void Start(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(File.GetLastWriteTimeUtc(FileName)!=modified)
                throw new IOException("The FBX changed on disk. Reopen it before exporting.");
            worker=Process.Start(new ProcessStartInfo(typeof(FbxReader).Assembly.Location,"--fbx-worker"){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                RedirectStandardInput=true,RedirectStandardOutput=true
            });
            try{
                output=new BinaryWriter(new BufferedStream(worker.StandardInput.BaseStream));
                input=new BinaryReader(new BufferedStream(worker.StandardOutput.BaseStream,65536));
                using(token.Register(StopWorker)){
                    using(var owner=Process.GetCurrentProcess())output.Write(owner.Id);
                    output.Write(FileName);
                    output.Flush();
                    CheckResponse();
                    Fps=input.ReadDouble();
                    var loadedBones=new List<Bone>();
                    int bones=input.ReadInt32();
                    for(int i=0;i<bones;i++){
                        var bone=new Bone{Name=input.ReadString(),Parent=input.ReadInt32()};
                        for(int j=0;j<bone.RestTransform.Length;j++)bone.RestTransform[j]=input.ReadDouble();
                        loadedBones.Add(bone);
                    }
                    // A cancelled native read may need a fresh worker. Keep the user's edited clip list.
                    bool reopening=Clips.Count!=0;
                    int count=input.ReadInt32();
                    if(reopening&&count!=Clips.Count)throw new InvalidDataException("The FBX take list changed. Reopen the file.");
                    for(int i=0;i<count;i++){
                        string source=input.ReadString();
                        double frames=input.ReadDouble();
                        if(reopening&&(Clips[i].Source!=source||Clips[i].Frames!=frames))
                            throw new InvalidDataException("The FBX take list changed. Reopen the file.");
                        if(!reopening)Clips.Add(new Clip{Index=i,Source=source,Frames=frames,
                            Name=source.Substring(source.IndexOf('|')+1)});
                    }
                    Bones=loadedBones;
                }
                token.ThrowIfCancellationRequested();
            }catch(Exception ex){
                ReleaseWorker();
                token.ThrowIfCancellationRequested();
                if(ex is EndOfStreamException)
                    throw new IOException("The FBX worker exited while opening "+Path.GetFileName(FileName)+".",ex);
                throw;
            }
        }

        void CheckResponse()
        {
            string error=input.ReadString();
            if(error.Length!=0)throw new InvalidDataException(error);
        }

        public AnimationData Read(Clip clip,Settings settings,CancellationToken token)
        {
            settings.Validate();
            token.ThrowIfCancellationRequested();
            AnimationData data;
            lock(gate){
                if(disposed)throw new ObjectDisposedException(nameof(FbxReader));
                if(worker==null)Start(token);
                try{
                    using(token.Register(StopWorker)){
                        output.Write(clip.Index);output.Write(settings.ExportScale);output.Write(settings.TranslationScale);
                        foreach(var bone in Bones){
                            output.Write(settings.ExcludedBones.Contains(bone.Name));
                            output.Write(settings.ExcludedTranslations.Contains(bone.Name));
                        }
                        output.Flush();
                        CheckResponse();
                        data=new AnimationData{Name=clip.Name,Bones=Bones,Start=input.ReadDouble(),End=input.ReadDouble()};
                        int channels=input.ReadInt32();
                        for(int i=0;i<channels;i++){
                            var channel=new Channel{Bone=input.ReadString(),Index=input.ReadInt32()};
                            int count=input.ReadInt32();
                            for(int k=0;k<count;k++)channel.Keys.Add(new Key{Time=input.ReadDouble(),
                                Value=input.ReadDouble(),In=input.ReadDouble(),Out=input.ReadDouble()});
                            data.Channels.Add(channel);
                        }
                    }
                    token.ThrowIfCancellationRequested();
                }catch(Exception)when(token.IsCancellationRequested){
                    ReleaseWorker();
                    throw new OperationCanceledException(token);
                }catch(IOException ex){
                    ReleaseWorker();
                    throw new IOException("Lost contact with the FBX worker while reading "+clip.Name+".",ex);
                }
            }
            data.PrepareCurves(clip,settings,token);
            return data;
        }

        void StopWorker()
        {
            try{if(!worker.HasExited)worker.Kill();}
            catch(InvalidOperationException){ /* Worker already exited. */ }
            catch(System.ComponentModel.Win32Exception)when(worker.HasExited){ /* Exited during Kill. */ }
        }
        void ReleaseWorker()
        {
            if(worker==null)return;
            StopWorker();
            worker.StandardInput.BaseStream.Dispose();
            worker.StandardOutput.BaseStream.Dispose();
            worker.Dispose();
            worker=null;
        }
        public void Dispose()
        {
            lock(gate){
                disposed=true;
                ReleaseWorker();
            }
        }
    }
}
