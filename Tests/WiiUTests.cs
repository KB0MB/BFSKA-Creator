using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BfskaCreator.Core;
using N=Syroot.NintenTools.NSW.Bfres;
using U=Syroot.NintenTools.Bfres;

namespace BfskaCreator.Tests
{
    internal static class WiiUTests
    {
        internal static string CreateReference(string directory)
        {
            var switchFile=new N.ResFile(ReferenceTests.Create(directory,5));
            var context=WiiUAnimation.Context();context.Name="WiiUReference";
            foreach(var anim in switchFile.SkeletalAnims){
                var wide=anim.UserDatas.FirstOrDefault(u=>u.Type==N.UserDataType.WString);
                if(wide!=null)wide.SetValue(new[]{"wide","first","\u65e5\u672c\u8a9e","\ud83c\udfb5",""},true);
                context.SkeletalAnims.Add(anim.Name,WiiUAnimation.FromGraph(anim));
            }
            string path=Path.Combine(directory,"reference-wiiu.bfres");context.Save(path);return path;
        }
        internal static void Run(string directory,Action<bool,string> check)
        {
            var settings=new Settings{Version=4,AutoAssignUserData=true,AutoSetLoopFlags=true,Loop=true};settings.Validate();
            check(settings.Copy().Version==4&&settings.LoopFlagGame=="BOTW"&&settings.FullVersion==WiiUAnimation.Version,"BOTW Wii U profile/settings");
            var data=new AnimationData{Name="Squat_Move_Walk",Start=0,End=10,Bones=new List<Bone>{new Bone{Name="Root",Parent=-1},new Bone{Name="Child",Parent=0}},
                Channels=new List<Channel>{
                    new Channel{Bone="Root",Index=3,Keys=new List<Key>{new Key{Time=0,Value=1,Out=.1},new Key{Time=10,Value=2,In=.1}}},
                    new Channel{Bone="Child",Index=6,Keys=new List<Key>{new Key{Time=.25,Value=2,Out=.125},new Key{Time=9.75,Value=3,In=-.25}}},
                    new Channel{Bone="Child",Index=0,Keys=new List<Key>{new Key{Time=0,Value=1}}}}};
            var result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);
            var native=new U.SkeletalAnim();native.Import(result.Path,WiiUAnimation.Context());
            var read=WiiUAnimation.ToGraph(native);var expected=BfskaWriter.Build(data,settings);
            check(BfskaWriter.ReferenceVersion(result.Path)==WiiUAnimation.Version,"native Wii U standalone header");
            var bytes=File.ReadAllBytes(result.Path);check(bytes.Skip(24).Take(4).All(b=>b==0),"Toolbox detects native Wii U without conversion");
            check(native.UserData.Count==4&&PlayerUserData.Matches(expected,read),"BOTW metadata retained in native Wii U output");
            check(read.Loop&&read.FlagsRotate==expected.FlagsRotate&&read.FlagsScale==expected.FlagsScale,"Wii U animation flags");
            foreach(var bone in expected.BoneAnims){
                var actual=read.BoneAnims.Single(b=>b.Name==bone.Name);
                check(actual.FlagsBase==bone.FlagsBase&&actual.FlagsCurve==bone.FlagsCurve&&actual.FlagsTransform==bone.FlagsTransform,"Wii U bone flags");
                foreach(var channel in data.Channels.Where(c=>c.Bone==bone.Name))for(int i=0;i<=40;i++)
                    check(Math.Abs(BfskaWriter.Evaluate(actual,channel.Index,i*.25)-BfskaWriter.Evaluate(bone,channel.Index,i*.25))<1e-7,"Wii U evaluated curve samples "+bone.Name+"/"+channel.Index);
            }
            // Exercise every packed storage combination, including signed values
            // and 1/32-frame knots independently of the fitting heuristics.
            foreach(var frame in new[]{N.AnimCurveFrameType.Byte,N.AnimCurveFrameType.Decimal10x5,N.AnimCurveFrameType.Single})
            foreach(var key in new[]{N.AnimCurveKeyType.SByte,N.AnimCurveKeyType.Int16,N.AnimCurveKeyType.Single})
            foreach(var type in new[]{N.AnimCurveType.Linear,N.AnimCurveType.Cubic}){
                var a=BfskaWriter.Build(data,settings);var curve=a.BoneAnims[0].Curves[0];
                curve.FrameType=frame;curve.KeyType=key;curve.CurveType=type;
                curve.Frames=new[]{0f,frame==N.AnimCurveFrameType.Byte?10f:frame==N.AnimCurveFrameType.Decimal10x5?10.03125f:10.1f};
                curve.EndFrame=curve.Frames[1];curve.Scale=.125f;curve.Offset=-3.5f;
                curve.Keys=type==N.AnimCurveType.Linear?new float[,]{{-12,24},{12,0}}:new float[,]{{-12,24,1,-1},{12,0,0,0}};
                string path=Path.Combine(directory,"wiiu-storage.bfska");WiiUAnimation.FromGraph(a).Export(path,WiiUAnimation.Context());native.Import(path,WiiUAnimation.Context());read=WiiUAnimation.ToGraph(native);
                check(CurveEncoding.SameStorage(curve,read.BoneAnims[0].Curves[0]),"Wii U frame/key/curve storage "+frame+"/"+key+"/"+type);
            }
            string reference=CreateReference(directory);var container=ReferenceBfres.Load(reference);
            check(container.Profile==4&&container.Version==WiiUAnimation.Version&&container.Count==2,"Wii U BFRES reference");
            check(container.Find("Loop").UserDatas.Single(u=>u.Type==N.UserDataType.WString).GetValueStringArray().SequenceEqual(new[]{"wide","first","\u65e5\u672c\u8a9e","\ud83c\udfb5",""}),"Wii U UTF-16 endian, shared UTF-8 text, surrogate pair and empty string");
            settings.ReferencePath=reference;data.Name="Loop";
            result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);native.Import(result.Path,WiiUAnimation.Context());read=WiiUAnimation.ToGraph(native);
            check(read.UserDatas.Count==5&&PlayerUserData.Matches(container.Find("Loop"),read),"all five Wii U user data types and dictionary entries survive");
            check(read.Loop&&BfskaWriter.ReferenceVersion(result.Path)==WiiUAnimation.Version,"reference selects Wii U output");
            data.Name="Stop";result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);native.Import(result.Path,WiiUAnimation.Context());
            check(!native.Loop&&native.UserData.Count==0,"Wii U reference false loop and empty user data");
            foreach(string name in PlayerUserData.Names){
                data.Name=name;settings.ReferencePath="";
                result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);native.Import(result.Path,WiiUAnimation.Context());
                check(PlayerUserData.Matches(BfskaWriter.Build(data,settings),WiiUAnimation.ToGraph(native)),"Wii U catalogue metadata "+name);
            }
        }
    }
}
