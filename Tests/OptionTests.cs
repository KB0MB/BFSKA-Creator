using System;
using System.Collections.Generic;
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
        public static int Run(string fbx,string directory)
        {
            Directory.CreateDirectory(directory);long count=0;var lines=new List<string>();
            using(var reader=new FbxReader(fbx)){
                var clip=reader.Clips[0];var baseline=reader.Read(clip,new Settings{Clean=false,ExportScale=true},CancellationToken.None);
                string excluded=reader.Bones.First(b=>b.Parent>=0).Name;
                var cases=new[]{
                    new Settings{Clean=false,ExportScale=true},
                    new Settings{Reverse=true,ExportScale=true},
                    new Settings{TranslationScale=.01,Loop=true},
                    new Settings{ExcludedBones=new HashSet<string>{excluded}},
                    new Settings{ExcludedTranslations=new HashSet<string>(reader.Bones.Select(b=>b.Name))}
                };
                for(int test=0;test<cases.Length;test++){
                    var settings=cases[test];var graph=reader.Read(clip,settings,CancellationToken.None);graph.Name="Option-"+test;
                    var result=BfskaWriter.Export(graph,settings,directory,CancellationToken.None);
                    var anim=new SkeletalAnim();anim.Import(result.Path);
                    foreach(var c in graph.Channels){
                        var source=baseline.Channels.Single(x=>x.Bone==c.Bone&&x.Index==c.Index);
                        var bone=anim.BoneAnims.Single(b=>b.Name==c.Bone);
                        for(int i=0;i<=256;i++){
                            double time=graph.Start+(graph.End-graph.Start)*i/256;
                            double original=settings.Reverse?graph.Start+graph.End-time:time;
                            double expected=Evaluate(source.Keys,original)*(c.Index>=6?settings.TranslationScale:1);
                            double actual=BfskaWriter.Evaluate(bone,c.Index,time-graph.Start);
                            if(c.Index>=3&&c.Index<6)actual*=180/Math.PI;
                            double tolerance=(c.Index<3?.000011:c.Index<6?.00401:.000111)+Math.Abs(expected)*2e-6;
                            if(Math.Abs(actual-expected)>tolerance)throw new Exception("Option "+test+" mismatch "+c.Bone+" channel "+c.Index+" at "+time);
                            count++;
                        }
                    }
                    if(test==3&&anim.BoneAnims.Any(b=>b.Name==excluded))throw new Exception("Bone exclusion failed.");
                    if(test==4&&anim.BoneAnims.Any(b=>(b.FlagsBase&BoneAnimFlagsBase.Translate)!=0||b.Curves.Any(c=>c.AnimDataOffset>=16&&c.AnimDataOffset<=24)))
                        throw new Exception("Translation exclusion failed.");
                    lines.Add("PASS option "+test+": "+result.Bytes+" bytes");
                }
            }
            lines.Add("PASS "+count+" real-FBX option comparisons.");
            File.WriteAllLines(Path.Combine(directory,"option-tests.log"),lines);return 0;
        }
    }
}
