using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using BfskaCreator.Core;
using BfskaCreator.Interop;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Tests
{
    public static class SelfTests
    {
        static int assertions;
        static void Assert(bool condition,string message){assertions++;if(!condition)throw new Exception(message);}
        public static int Run(string logPath)
        {
            string temp=Path.Combine(Path.GetTempPath(),"BfskaCreatorTests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
            var token=CancellationToken.None;
            EncodingTests.Run(temp,Assert);
            AnimTests.Run(temp,Assert);
            ReferenceTests.Run(temp,Assert);
            WiiUTests.Run(temp,Assert);
            var constant=Enumerable.Range(0,21).Select(i=>new Key{Time=i,Value=3}).ToList();
            Assert(CurveFitter.Fit(constant,.001,token).Count==1,"constant collapse");
            var line=Enumerable.Range(0,21).Select(i=>new Key{Time=i*.5,Value=i*2,In=4,Out=4}).ToList();
            Assert(CurveFitter.Fit(line,.00001,token).Count==2,"linear collapse");
            var cubic=Enumerable.Range(0,21).Select(i=>{double t=i*.5;return new Key{Time=t,Value=t*t*t-2*t*t+4*t,In=3*t*t-4*t+4,Out=3*t*t-4*t+4};}).ToList();
            Assert(CurveFitter.Fit(cubic,.00001,token).Count==2,"cubic collapse");
            var turns=Enumerable.Range(0,21).Select(i=>new Key{Time=i,Value=i*72,In=72,Out=72}).ToList();
            var reduced=CurveFitter.Fit(turns,.003,token);
            Assert(reduced.Count==2&&reduced.Last().Value==1440,"Euler turns preserved");
            var random=new Random(38);
            for(int test=0;test<24;test++){
                var source=Enumerable.Range(0,30).Select(i=>new Key{Time=i*.25,Value=Math.Sin(i*.08)+random.NextDouble()*.00002,In=.32*Math.Cos(i*.08),Out=.32*Math.Cos(i*.08)}).ToList();
                var fit=CurveFitter.Fit(source,.0001,token);
                foreach(var range in Enumerable.Range(0,source.Count-1)){
                    for(int step=0;step<=16;step++){
                        double t=source[range].Time+step/16d*.25;
                        int j=0;while(j+1<fit.Count-1&&fit[j+1].Time<t)j++;
                        double a=CurveFitter.At(CurveFitter.Polynomial(source[range],source[range+1]),step/16d);
                        double b=fit.Count==1?fit[0].Value:CurveFitter.At(CurveFitter.Polynomial(fit[j],fit[j+1]),(t-fit[j].Time)/(fit[j+1].Time-fit[j].Time));
                        Assert(Math.Abs(a-b)<=.0001000001,"bounded reduction");
                    }
                }
            }
            var data=new AnimationData{Name="FractionalTurns",Start=0,End=20,SourceKeys=turns.Count,
                Bones=new List<Core.Bone>{new Core.Bone{Name="Root",Parent=-1},new Core.Bone{Name="Child",Parent=0}},
                Channels=new List<Channel>{
                    new Channel{Bone="Root",Index=3,Keys=reduced},
                    new Channel{Bone="Child",Index=6,Keys=new List<Key>{new Key{Time=.25,Value=2,Out=.2},new Key{Time=19.75,Value=4,In=-.1}}},
                    new Channel{Bone="Child",Index=0,Keys=new List<Key>{new Key{Time=0,Value=1}}}}};
            foreach(int version in new[]{5,8,9,10}){
                var settings=new Settings{Version=version,Loop=true};
                var result=BfskaWriter.Export(data,settings,temp,token);
                var read=new SkeletalAnim();read.Import(result.Path);
                Assert(read.Loop&&read.BoneAnims.Count==2,"metadata round trip");
                Assert(Math.Abs(BfskaWriter.Evaluate(read.BoneAnims[0],3,20)-8*Math.PI)<.0001,"full turns round trip");
                Assert(BfskaWriter.ReferenceVersion(result.Path)==settings.FullVersion,"version round trip");
                Assert(read.BoneAnims[1].Curves[0].Frames[0]==.25,"fractional frames");
            }
            bool rejected=false;try{BfskaWriter.ValidateName("../escape");}catch(InvalidDataException){rejected=true;}Assert(rejected,"path traversal rejected");
            rejected=false;try{BfskaWriter.ValidateName("CON");}catch(InvalidDataException){rejected=true;}Assert(rejected,"device filename rejected");
            using(var cancel=new CancellationTokenSource()){cancel.Cancel();rejected=false;try{CurveFitter.Fit(cubic,.001,cancel.Token);}catch(OperationCanceledException){rejected=true;}Assert(rejected,"cancellation");}
            var presetFile=Path.Combine(temp,"anim-creator-settings.json");
            File.WriteAllText(presetFile,"{\"ignored_bones_presets\":{\"Face\":[\"Root|Head\",\"Root|Head|Hair\"]},\"location_ignored_bones_presets\":{\"Root motion\":[\"Root|Spine\"]}}");
            Assert(BonePresets.Read(presetFile,false)["Face"].SequenceEqual(new[]{"Head","Hair"}),"Anim Creator bone preset compatibility");
            Assert(BonePresets.Read(presetFile,true)["Root motion"].Single()=="Spine","Anim Creator translation presets");
            var stored=new Settings();stored.BonePresets["Face"]=new List<string>{"Head","Hair"};stored.TranslationPresets["Root"]=new List<string>{"Root"};
            var restored=stored.Copy();restored.Validate();
            Assert(restored.BonePresets["face"].Count==2&&restored.TranslationPresets["root"].Single()=="Root","preset settings round trip");
            data.Name="LoopOff";var noLoop=BfskaWriter.Export(data,new Settings{Loop=false},temp,token);
            var noLoopRead=new SkeletalAnim();noLoopRead.Import(noLoop.Path);Assert(!noLoopRead.Loop,"independent loop-off export");
            Assert(PlayerLoopFlags.Count==556,"vanilla TOTK player and demo looping animation count");
            Assert(PlayerLoopFlags.CountFor("BOTW")==384,"vanilla BOTW looping animation count");
            Assert(new Settings{Version=5}.LoopFlagGame=="BOTW"&&new Settings{Version=10}.LoopFlagGame=="TOTK","loop catalogue follows output version");
            Assert(new Settings{Version=8}.LoopFlagGame==null&&new Settings{Version=9}.LoopFlagGame==null,"unidentified versions do not guess a game");
            Assert(PlayerLoopFlags.Contains("MagneCatch_Wait","BOTW")&&!PlayerLoopFlags.Contains("MagneCatch_Wait","TOTK"),"BOTW-only animation remains in BOTW catalogue");
            Assert(!PlayerLoopFlags.Contains("magnecatch_wait","BOTW")&&!PlayerLoopFlags.Contains(null,"BOTW"),"BOTW exact-name matching");
            var botwClips=new[]{new Clip{Name="MagneCatch_Wait"},new Clip{Name="CustomAnimation",Loop=true}};
            Assert(PlayerLoopFlags.Apply(botwClips,true,null)==0&&!botwClips[0].Loop,"no automatic flags for unknown game");
            Assert(PlayerLoopFlags.Apply(botwClips,true,"BOTW")==1&&botwClips.All(c=>c.Loop),"BOTW matching preserves custom manual flags");
            data.Name="MagneCatch_Wait";
            var botwSaved=BfskaWriter.Export(data,new Settings{Version=5,Loop=botwClips[0].Loop},temp,token);
            var botwRead=new SkeletalAnim();botwRead.Import(botwSaved.Path);
            Assert(botwRead.Loop&&BfskaWriter.ReferenceVersion(botwSaved.Path)==0x00050003u,"BOTW loop flag round trip");
            Assert(PlayerLoopFlags.Contains("Assassin_DotonHoming"),"native loop-enabled name");
            Assert(!PlayerLoopFlags.Contains("Assassin_DotonCharge"),"native non-looping name");
            Assert(!PlayerLoopFlags.Contains("assassin_dotonhoming")&&!PlayerLoopFlags.Contains(null),"exact ordinal matching");
            var clips=new[]{new Clip{Name="Assassin_DotonHoming"},new Clip{Name="Assassin_DotonCharge"},new Clip{Name="CustomAnimation",Loop=true}};
            Assert(PlayerLoopFlags.Apply(clips,false)==0&&!clips[0].Loop,"disabled option leaves clips alone");
            Assert(PlayerLoopFlags.Apply(clips,true)==1&&clips[0].Loop&&!clips[1].Loop&&clips[2].Loop,"only matched looping names are enabled");
            clips[0].Loop=false;
            PlayerLoopFlags.Apply(clips,false);
            Assert(!clips[0].Loop&&clips[2].Loop,"disabled option preserves manual overrides");
            Assert(new Settings{AutoSetLoopFlags=true}.Copy().AutoSetLoopFlags,"auto-loop preference round trip");
            Assert(!new Settings().AutoSetLoopFlags,"auto-loop is opt-in");
            PlayerLoopFlags.Apply(clips,true);data.Name=clips[0].Name;
            var autoLoop=BfskaWriter.Export(data,new Settings{Loop=clips[0].Loop},temp,token);
            var autoRead=new SkeletalAnim();autoRead.Import(autoLoop.Path);
            Assert(autoRead.Loop,"auto-set loop flag survives BFSKA round trip");
            Assert(PlayerUserData.Count==861,"BOTW User Data animation count");
            Assert(!new Settings().AutoAssignUserData&&new Settings{AutoAssignUserData=true}.Copy().AutoAssignUserData,"User Data preference is opt-in and persists");
            data.Name="A_Pose_BowNoArrow_Cold_Wait";
            Assert(BfskaWriter.Build(data,new Settings()).UserDatas.Count==0,"disabled User Data assignment");
            var first=BfskaWriter.Build(data,new Settings{AutoAssignUserData=true});
            Assert(first.UserDatas.Count==4&&first.UserDatas[0].Name=="FloorContact_Ankle_L","BOTW field names preserved");
            first.UserDatas[0].GetValueSingleArray()[0]=123;
            Assert(BfskaWriter.Build(data,new Settings{AutoAssignUserData=true}).UserDatas[0].GetValueSingleArray()[0]==0,"catalogue arrays are not shared");
            data.Name="a_pose_bownoarrow_cold_wait";
            Assert(BfskaWriter.Build(data,new Settings{AutoAssignUserData=true}).UserDatas.Count==0,"User Data exact-name matching");
            foreach(int version in new[]{5,10})
                foreach(string name in PlayerUserData.Names){
                    data.Name=name;
                    var options=new Settings{Version=version,AutoAssignUserData=true};
                    var saved=BfskaWriter.Export(data,options,temp,token);
                    var loaded=new SkeletalAnim();loaded.Import(saved.Path);
                    Assert(PlayerUserData.Matches(BfskaWriter.Build(data,options),loaded),"User Data fields and dictionary round trip: "+name);
                }
            File.WriteAllText(logPath,"PASS: "+assertions+" assertions."+Environment.NewLine+"Round trips: Wii U v4.5.0.3 (BOTW), Switch v5.0.3 (BOTW), v8, v9, v10."+Environment.NewLine+"Artifacts: "+temp);
            return 0;
        }
    }
    public static class CommandLine
    {
        public static IEnumerable<string> Layout(System.Windows.Forms.Control control,string indent="")
        {
            yield return indent+control.GetType().Name+" "+control.Text+" "+control.Bounds+" font="+control.Font.Size+" dpiFont="+control.Font.Height;
            foreach(System.Windows.Forms.Control child in control.Controls)foreach(string line in Layout(child,indent+"  "))yield return line;
        }
        // --export source.fbx|source.anim outputDir [takeName|--all] [reference.bfres] [sdkReferencesDir] [--no-skeleton-aware]
        public static int Export(string[] args)
        {
            var settings=new Settings();
            if(args.Last()=="--no-skeleton-aware"||args.Last()=="--skeleton-aware"){
                settings.SkeletonAware=args.Last()=="--skeleton-aware";
                args=args.Take(args.Length-1).ToArray();
            }
            if(args.Length<3)throw new ArgumentException("--export source.fbx|source.anim outputDir [takeName|--all] [reference.bfres] [sdkReferencesDir] [--no-skeleton-aware]");
            Directory.CreateDirectory(args[2]);
            string report=Path.Combine(args[2],"export-report.txt");
            if(args.Length>4&&args[4]!="-"){settings.ReferencePath=args[4];settings.AutoSetLoopFlags=true;settings.AutoAssignUserData=true;}
            var lines=new List<string>();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            int failures=0;
            using(var reader=AnimReader.Open(new[]{args[1]},CancellationToken.None)){
                lines.Add(reader.Clips.Count+" takes, "+reader.Bones.Count+" bones, "+reader.Fps+" FPS");
                var clips=args.Length<=3||args[3]=="--all"?reader.Clips:reader.Clips.Where(c=>c.Name==args[3]).ToList();
                if(clips.Count==0)throw new InvalidDataException("Take not found.");
                foreach(var clip in clips){
                    try{
                        var graph=reader.Read(clip,settings,CancellationToken.None);
                        var result=BfskaWriter.Export(graph,settings,args[2],CancellationToken.None);
                        string line=clip.Name+": "+result.Bytes+" bytes, "+result.SourceKeys+" -> "+result.ExportKeys+" keys";
                        if(args.Length>5){
                            string reference=Path.Combine(args[5],clip.Name+".reference.tsv");
                            if(File.Exists(reference))line+="; "+CheckSdk(result,reference,settings)+" independent SDK samples verified";
                        }
                        lines.Add(line);
                    }catch(Exception ex){failures++;lines.Add("FAIL "+clip.Name+": "+ex);}
                    File.WriteAllLines(report,lines);
                }
                lines.Add("Export elapsed: "+watch.Elapsed);
                File.WriteAllLines(report,lines);
            }
            lines.Add("Including reader cleanup: "+watch.Elapsed);File.WriteAllLines(report,lines);
            return failures==0?0:1;
        }
        static long CheckSdk(ExportResult result,string tsv,Settings settings)
        {
            var animation=new SkeletalAnim();animation.Import(result.Path);var bones=animation.BoneAnims.ToDictionary(b=>b.Name);
            long count=0;
            foreach(string line in File.ReadLines(tsv).Skip(1)){
                string[] p=line.Split('\t');int channel=int.Parse(p[1],CultureInfo.InvariantCulture);
                if(channel<3&&!settings.ExportScale)continue;
                BoneAnim bone;if(!bones.TryGetValue(p[0],out bone))continue;
                double frame=double.Parse(p[2],CultureInfo.InvariantCulture),expected=double.Parse(p[3],CultureInfo.InvariantCulture);
                double actual=BfskaWriter.Evaluate(bone,channel,frame);
                if(channel>=3&&channel<6)actual*=180/Math.PI;
                if(!(Math.Abs(actual-expected)<=OptionTests.SampleTolerance(result,p[0],channel,expected)))
                    throw new InvalidDataException("SDK mismatch "+p[0]+" channel "+channel+" frame "+frame+": "+actual+" vs "+expected);
                count++;
            }
            return count;
        }
    }
}
