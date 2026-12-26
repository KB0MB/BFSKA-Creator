using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using BfskaCreator.Core;
using BfskaCreator.Interop;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Tests
{
    public static class OptionTests
    {
        static double Evaluate(List<Key> keys,double time)
        {
            if(keys.Count==1||time<=keys[0].Time)return keys[0].Value;
            if(time>=keys.Last().Time)return keys.Last().Value;
            int i=0;while(keys[i+1].Time<time)i++;
            return CurveFitter.At(CurveFitter.Polynomial(keys[i],keys[i+1]),(time-keys[i].Time)/(keys[i+1].Time-keys[i].Time));
        }
        internal static double SampleTolerance(ExportResult result,string bone,int channel,double expected)
        {
            double tolerance=channel<3?.000011:channel<6?.00401:.000111;
            if(result.AdaptiveLimits.TryGetValue((bone,channel),out double degrees)){
                if(channel<3||channel>=6||!(degrees>0&&degrees<=.03))throw new Exception("Invalid adaptive limit.");
                tolerance=degrees+.00101;
            }
            return tolerance+Math.Abs(expected)*2e-6;
        }
        public static int Run(string fbx,string directory)
        {
            Directory.CreateDirectory(directory);long count=0;var lines=new List<string>();
            using(var reader=new FbxReader(fbx)){
                using(var owner=Process.GetCurrentProcess())
                using(var child=Process.GetProcessById(reader.WorkerId)){
                    if(child.Id==owner.Id||HasSdk(owner)||!HasSdk(child))
                        throw new Exception("The FBX SDK must run only in a dedicated worker.");
                }
                var filtered=new Settings{ExcludedBones=new HashSet<string>(reader.Bones.Select(b=>b.Name))};
                try{
                    reader.Read(reader.Clips[0],filtered,CancellationToken.None);
                    throw new Exception("Expected an empty selection error from the worker.");
                }catch(InvalidDataException ex)when(ex.Message.Contains("filters")){ }
                var clip=reader.Clips[0];var baseline=reader.Read(clip,new Settings{Clean=false,ExportScale=true},CancellationToken.None);
                string excluded=reader.Bones.First(b=>b.Parent>=0).Name;
                var cases=new[]{
                    new Settings{Clean=false,ExportScale=true},
                    new Settings{Reverse=true,ExportScale=true},
                    new Settings{TranslationScale=.01,Loop=true},
                    new Settings{ExcludedBones=new HashSet<string>{excluded}},
                    new Settings{ExcludedTranslations=new HashSet<string>(reader.Bones.Select(b=>b.Name))},
                    new Settings{ExportScale=true},
                    new Settings{ExportScale=true,Reverse=true,Clean=false},
                    new Settings{ExportScale=true}
                };
                for(int test=0;test<cases.Length;test++){
                    if(test>=5)clip.FrameLimit=test==7?0:Math.Max(0,(int)Math.Floor(clip.Frames+1e-6)-1);
                    var settings=cases[test];var graph=reader.Read(clip,settings,CancellationToken.None);graph.Name="Option-"+test;
                    var result=BfskaWriter.Export(graph,settings,directory,CancellationToken.None);
                    var anim=new SkeletalAnim();anim.Import(result.Path);
                    if(clip.FrameLimit.HasValue&&(anim.FrameCount!=clip.FrameLimit.Value||
                        anim.BoneAnims.SelectMany(b=>b.Curves).Any(c=>c.Frames.Any(f=>f<0||f>anim.FrameCount))))
                        throw new Exception("Trimmed animation has incorrect duration or out-of-range keys.");
                    foreach(var c in graph.Channels){
                        var source=baseline.Channels.Single(x=>x.Bone==c.Bone&&x.Index==c.Index);
                        var bone=anim.BoneAnims.Single(b=>b.Name==c.Bone);
                        for(int i=0;i<=256;i++){
                            double time=graph.Start+(graph.End-graph.Start)*i/256;
                            double original=settings.Reverse?graph.Start+graph.End-time:time;
                            if(clip.FrameLimit.HasValue)original+=baseline.Start;
                            double expected=Evaluate(source.Keys,original)*(c.Index>=6?settings.TranslationScale:1);
                            double actual=BfskaWriter.Evaluate(bone,c.Index,time-graph.Start);
                            if(c.Index>=3&&c.Index<6)actual*=180/Math.PI;
                            double tolerance=SampleTolerance(result,c.Bone,c.Index,expected);
                            if(!(Math.Abs(actual-expected)<=tolerance))throw new Exception("Option "+test+" mismatch "+c.Bone+" channel "+c.Index+" at "+time);
                            count++;
                        }
                    }
                    if(test==3&&anim.BoneAnims.Any(b=>b.Name==excluded))throw new Exception("Bone exclusion failed.");
                    if(test==4&&anim.BoneAnims.Any(b=>(b.FlagsBase&BoneAnimFlagsBase.Translate)!=0||b.Curves.Any(c=>c.AnimDataOffset>=16&&c.AnimDataOffset<=24)))
                        throw new Exception("Translation exclusion failed.");
                    lines.Add("PASS option "+test+": "+result.Bytes+" bytes, end frame "+anim.FrameCount);
                }
                if(clip.FrameLimit.HasValue){
                    clip.FrameLimit=null;
                    var restored=reader.Read(clip,new Settings{Clean=false,ExportScale=true},CancellationToken.None);
                    if(restored.End!=baseline.End||restored.KeyCount!=baseline.KeyCount)throw new Exception("Original take was not restored.");
                }
                using(var child=Process.GetProcessById(reader.WorkerId)){
                    reader.Dispose();
                    if(!child.WaitForExit(3000))throw new Exception("The FBX worker survived reader disposal.");
                }
                lines.Add("PASS isolated FBX worker, recovery after a rejected take, and shutdown.");
            }
            lines.Add("PASS "+count+" real-FBX option comparisons.");
            File.WriteAllLines(Path.Combine(directory,"option-tests.log"),lines);return 0;
        }
        static bool HasSdk(Process process)
        {
            return process.Modules.Cast<ProcessModule>().Any(m=>string.Equals(m.ModuleName,"libfbxsdk.dll",StringComparison.OrdinalIgnoreCase));
        }
    }
}
