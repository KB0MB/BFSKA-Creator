using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using BfskaCreator.Core;

namespace BfskaCreator.Interop
{
    public sealed class FbxReader : IDisposable
    {
        const string Dll="Bfska.FbxBridge.dll";
        [StructLayout(LayoutKind.Sequential)] struct NativeKey { public double Time,Value,In,Out; }
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr bc_open(byte[] path);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr bc_open_error();
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern void bc_close(IntPtr c);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern double bc_fps(IntPtr c);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int bc_bone_count(IntPtr c);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr bc_bone_name(IntPtr c,int b);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int bc_bone_parent(IntPtr c,int b);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern double bc_base_value(IntPtr c,int b,int channel);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int bc_stack_count(IntPtr c);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr bc_stack_name(IntPtr c,int s);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern double bc_stack_frames(IntPtr c,int s);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int bc_key_count(IntPtr c,int s,int b,int channel);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern int bc_read_keys(IntPtr c,int s,int b,int channel,[Out] NativeKey[] keys,int capacity);
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr bc_error(IntPtr c);
        IntPtr context;
        public List<Bone> Bones { get; } = new List<Bone>();
        public List<Clip> Clips { get; } = new List<Clip>();
        public double Fps { get; }
        public string FileName { get; }
        static string Utf8(IntPtr p)
        {
            if(p==IntPtr.Zero) return "";
            int length=0; while(Marshal.ReadByte(p,length)!=0) length++;
            byte[] data=new byte[length]; Marshal.Copy(p,data,0,length); return Encoding.UTF8.GetString(data);
        }
        public FbxReader(string path)
        {
            FileName=path;
            try{context=bc_open(Encoding.UTF8.GetBytes(path+"\0"));}
            catch(DllNotFoundException ex){
                throw new InvalidOperationException("The FBX reader could not load. Keep Bfska.FbxBridge.dll and libfbxsdk.dll beside the application, and install the Microsoft Visual C++ 2015-2022 x64 runtime.",ex);
            }
            if(context==IntPtr.Zero) throw new InvalidDataException(Utf8(bc_open_error()));
            try {
                Fps=bc_fps(context);
                for(int i=0;i<bc_bone_count(context);i++){
                    var bone=new Bone{Name=Utf8(bc_bone_name(context,i)),Parent=bc_bone_parent(context,i)};
                    // Excluded or unkeyed joints still transmit motion to their children.
                    for(int j=0;j<6;j++)bone.RestTransform[j]=bc_base_value(context,i,j+3);
                    Bones.Add(bone);
                }
                if(Bones.Select(b=>b.Name).Distinct(StringComparer.Ordinal).Count()!=Bones.Count)
                    throw new InvalidDataException("Duplicate bone names in FBX; rename them before exporting.");
                for(int i=0;i<bc_stack_count(context);i++) {
                    string source=Utf8(bc_stack_name(context,i));
                    Clips.Add(new Clip{Index=i,Source=source,Name=source.Contains("|")?source.Substring(source.IndexOf('|')+1):source,Frames=bc_stack_frames(context,i)});
                }
                if(Clips.Count==0) throw new InvalidDataException("This FBX contains no animation takes.");
            } catch { Dispose(); throw; }
        }
        public AnimationData Read(Clip clip, Settings settings, CancellationToken token)
        {
            settings.Validate();
            if(context==IntPtr.Zero) throw new ObjectDisposedException(nameof(FbxReader));
            var result=new AnimationData{Name=clip.Name,Bones=Bones};
            for(int b=0;b<Bones.Count;b++) {
                token.ThrowIfCancellationRequested();
                if(settings.ExcludedBones.Contains(Bones[b].Name)) continue;
                for(int channel=0;channel<9;channel++) {
                    if(channel<3 && !settings.ExportScale || channel>=6 && settings.ExcludedTranslations.Contains(Bones[b].Name)) continue;
                    int count=bc_key_count(context,clip.Index,b,channel);
                    if(count<0) throw new InvalidDataException(Bones[b].Name+": "+Utf8(bc_error(context)));
                    if(count==0) continue;
                    var data=new NativeKey[count];
                    if(bc_read_keys(context,clip.Index,b,channel,data,count)<0)
                        throw new InvalidDataException(Bones[b].Name+": "+Utf8(bc_error(context)));
                    double scale=channel>=6?settings.TranslationScale:1;
                    result.Channels.Add(new Channel{Bone=Bones[b].Name,Index=channel,Keys=data.Select(k=>new Key{Time=k.Time,Value=k.Value*scale,In=k.In*scale,Out=k.Out*scale}).ToList()});
                }
            }
            if(result.Channels.Count==0) throw new InvalidDataException("No animation channels remain after applying the bone filters.");
            result.Start=result.Channels.Min(c=>c.Keys[0].Time);
            result.End=result.Channels.Max(c=>c.Keys.Last().Time);
            // Base data stores complete XYZ groups. Preserve the FBX property value
            // when only some axes in that group have animation curves.
            foreach(var group in result.Channels.GroupBy(c=>new{c.Bone,Group=c.Index/3}).ToList()){
                int bone=Bones.FindIndex(b=>b.Name==group.Key.Bone);
                for(int axis=0;axis<3;axis++){
                    int channel=group.Key.Group*3+axis;
                    if(group.Any(c=>c.Index==channel))continue;
                    double value=bc_base_value(context,bone,channel)*(channel>=6?settings.TranslationScale:1);
                    result.Channels.Add(new Channel{Bone=group.Key.Bone,Index=channel,Keys=new List<Key>{new Key{Time=result.Start,Value=value}}});
                }
            }
            if(clip.FrameLimit.HasValue)result.TrimEnd(clip.FrameLimit.Value);
            result.SourceKeys=result.KeyCount;
            foreach(var channel in result.Channels) {
                if(settings.Reverse) channel.Keys=channel.Keys.AsEnumerable().Reverse().Select(k=>new Key{Time=result.Start+result.End-k.Time,Value=k.Value,In=-k.Out,Out=-k.In}).ToList();
                double tolerance=channel.Index<3?settings.ScaleTolerance:channel.Index<6?settings.RotationTolerance:settings.TranslationTolerance;
                // Even with reduction disabled, validate the source graph.
                if(settings.Clean) {
                    channel.SourceKeys=channel.Keys;
                    channel.ReductionTolerance=tolerance;
                    channel.Keys=CurveFitter.Fit(channel.Keys,tolerance,token);
                }
                else CurveFitter.Validate(channel.Keys);
            }
            return result;
        }
        public void Dispose() { if(context!=IntPtr.Zero) { bc_close(context); context=IntPtr.Zero; } }
    }
}
