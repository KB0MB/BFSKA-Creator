using System;
using System.Diagnostics;
using System.IO;
using BfskaCreator.Core;

namespace BfskaCreator.Interop
{
    internal static class FbxWorker
    {
        // A private stdin/stdout pair carries the scene header once, then one take per request.
        // The worker never receives an output path or opens an export for writing.
        internal static int Run()
        {
            if(!Console.IsInputRedirected||!Console.IsOutputRedirected)return 1;
            try{
                var input=new BinaryReader(new BufferedStream(Console.OpenStandardInput()));
                var output=new BinaryWriter(new BufferedStream(Console.OpenStandardOutput(),65536));
                using(var owner=Process.GetProcessById(input.ReadInt32())){
                    // EOF handles normal disconnects. Also stop if the owner exits during an SDK call.
                    owner.Exited+=(s,e)=>Environment.Exit(0);
                    owner.EnableRaisingEvents=true;
                    if(owner.HasExited)return 0;
                    NativeFbxScene scene;
                    try{scene=new NativeFbxScene(input.ReadString());}
                    catch(Exception ex){output.Write(ex.Message);output.Flush();return 1;}
                    output.Write("");
                    output.Write(scene.Fps);
                    output.Write(scene.Bones.Count);
                    foreach(var bone in scene.Bones){
                        output.Write(bone.Name);output.Write(bone.Parent);
                        foreach(double value in bone.RestTransform)output.Write(value);
                    }
                    output.Write(scene.Clips.Count);
                    foreach(var clip in scene.Clips){output.Write(clip.Source);output.Write(clip.Frames);}
                    output.Flush();
                    while(true){
                        int index=input.ReadInt32();
                        var settings=new Settings{ExportScale=input.ReadBoolean(),TranslationScale=input.ReadDouble()};
                        foreach(var bone in scene.Bones){
                            if(input.ReadBoolean())settings.ExcludedBones.Add(bone.Name);
                            if(input.ReadBoolean())settings.ExcludedTranslations.Add(bone.Name);
                        }
                        AnimationData data;
                        try{data=scene.Read(scene.Clips[index],settings);}
                        catch(Exception ex){output.Write(ex.Message);output.Flush();continue;}
                        output.Write("");
                        output.Write(data.Start);output.Write(data.End);
                        output.Write(data.Channels.Count);
                        foreach(var c in data.Channels){
                            output.Write(c.Bone);output.Write(c.Index);output.Write(c.Keys.Count);
                            foreach(var key in c.Keys){
                                output.Write(key.Time);output.Write(key.Value);
                                output.Write(key.In);output.Write(key.Out);
                            }
                        }
                        output.Flush();
                    }
                }
            }catch(EndOfStreamException){return 0;}
            catch(Exception){return 1;} // No GUI error dialogs in a background worker.
        }
    }
}
