using System;
using System.IO;
using System.Linq;
using System.Threading;
using BfskaCreator.Core;
using BfskaCreator.Interop;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Tests
{
    internal static class AnimTests
    {
        internal static string[] Fixtures(string directory)
        {
            var paths=new[]{Path.Combine(directory,"Baked.anim"),Path.Combine(directory,"Graph.anim")};
            string header="animVersion 1.1;\nmayaVersion 2025;\ntimeUnit pal;\nlinearUnit cm;\nangularUnit deg;\nstartTime 1;\nendTime 5;\n";
            string block="animData {\n input time;\n weighted 0;\n keys {\n";
            File.WriteAllText(paths[0],header+"anim translate.translateX translateX Root 0 0 0;\n"+block+
                "1 2 fixed fixed 1 0 0 0 1 0 1;\n3 6 linear linear 1 0 0;\n5 0 linear linear 1 0 0;\n}\n}\n"+
                "anim scale.scaleY scaleY Root 0 0 7;\n"+block+"1 1 linear linear 0 0 0;\n5 2 linear linear 0 0 0;\n}\n}\n");
            File.WriteAllText(paths[1],"// toolboxCurveGraph 1\n"+header+"anim rotate.rotateZ rotateZ Child 0 0 5;\n"+block+
                "1.5 0 fixed fixed 0 0 0 0 1 45 1;\n3.5 0 fixed fixed 0 0 0 -45 1 0 1;\n}\n}\n");
            return paths;
        }
        internal static void Run(string directory,Action<bool,string> check)
        {
            var paths=Fixtures(directory);
            var token=CancellationToken.None;
            using(var reader=AnimReader.Open(paths,token)){
                check(reader.Bones.Count==2&&reader.Clips.Count==2&&reader.Fps==25,"multi-file .anim selection");
                var settings=new Settings{TranslationScale=.5};
                var clip=reader.Clips[0];
                var data=reader.Read(clip,settings,token);
                check(data.Channels.Count==1&&clip.Frames==4&&data.Name=="Baked","legacy .anim range and scale filtering");
                var track=BfskaWriter.Build(data,settings).BoneAnims.Single();
                check(Math.Abs(BfskaWriter.Evaluate(track,6,1)-2)<.0001,"first legacy segment is linear");
                settings.ExportScale=true;settings.Reverse=true;clip.FrameLimit=1;
                var reversed=reader.Read(clip,settings,token);
                check(reversed.End==1&&reversed.Channels.Count==2&&reversed.Channels[0].Keys[0].Value==2,"trim then reverse .anim");
                settings=new Settings();
                var graph=reader.Read(reader.Clips[1],settings,token);
                var result=BfskaWriter.Export(graph,settings,directory,token);
                var reopened=new SkeletalAnim();reopened.Import(result.Path);
                check(reopened.FrameCount==4&&Math.Abs(BfskaWriter.Evaluate(reopened.BoneAnims.Single(),5,1.5)-Math.PI/360)<1e-5,
                    "fractional graph keys and fixed tangent angles survive save/reload");
                var before=File.ReadAllBytes(result.Path);
                using(var existing=BfskaWriter.Prepare(graph,settings,directory,token))
                using(var added=BfskaWriter.Prepare(data,settings,directory,token)){
                    check(!File.Exists(added.Result.Path)&&before.SequenceEqual(File.ReadAllBytes(result.Path)),"staging leaves targets alone");
                }
                check(!File.Exists(Path.Combine(directory,"Baked.bfska"))&&before.SequenceEqual(File.ReadAllBytes(result.Path))&&
                    !Directory.EnumerateFiles(directory,"*.tmp").Any(),"discard leaves no pending exports");
            }
        }
    }
}
