using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BfskaCreator.Core;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Tests
{
    internal static class ReferenceTests
    {
        internal static string Create(string directory,int version)
        {
            var file=new ResFile{Name="Reference",VersionMajor=0,VersionMajor2=(uint)version,VersionMinor=0,VersionMinor2=(uint)(version==5?3:0)};
            typeof(ResFile).GetProperty("ByteOrder").SetValue(file,Syroot.BinaryData.ByteOrder.LittleEndian);
            var source=new AnimationData{Name="Loop",Start=0,End=10,Bones=new List<Core.Bone>{new Core.Bone{Name="Root",Parent=-1}},
                Channels=new List<Channel>{new Channel{Bone="Root",Index=3,Keys=new List<Key>{new Key{Time=0,Value=0,Out=.1},new Key{Time=10,Value=1,In=.1}}}}};
            var loop=BfskaWriter.Build(source,new Settings{Version=version,Loop=true});
            loop.BoneAnims[0].FlagsTransform|=BoneAnimFlagsTransform.SegmentScaleCompensate;
            var stop=new SkeletalAnim{Name="Stop",Path="",FrameCount=10,Loop=false};
            var integers=new UserData{Name="Integers"};integers.SetValue(new[]{3,-7});loop.UserDatas.Add(integers);
            var singles=new UserData{Name="Singles"};singles.SetValue(new[]{.25f,-1.5f});loop.UserDatas.Add(singles);
            var strings=new UserData{Name="Strings"};strings.SetValue(new[]{"first","second"},false);loop.UserDatas.Add(strings);
            var wide=new UserData{Name="Wide"};wide.SetValue(new[]{"wide"},true);loop.UserDatas.Add(wide);
            var bytes=new UserData{Name="Bytes"};bytes.SetValue(new byte[]{0,128,255});loop.UserDatas.Add(bytes);
            foreach(var field in loop.UserDatas)loop.UserDataDict.Add(field.Name);
            file.SkeletalAnims.Add(loop);file.SkeletalAnims.Add(stop);
            string path=Path.Combine(directory,"reference-v"+version+".bfres");file.Save(path);return path;
        }
        internal static void Run(string directory,Action<bool,string> check)
        {
            foreach(int version in new[]{5,8,9,10}){
                string path=Create(directory,version);
                var reference=ReferenceBfres.Load(path);
                check(reference.Count==2&&reference.Version==(version==5?0x00050003u:(uint)version<<16),"BFRES reference version and animation count");
                check(object.ReferenceEquals(reference,ReferenceBfres.Load(path)),"unchanged reference is parsed once");
                check(reference.Find("Loop").BoneAnims.All(b=>b.Curves.Count==0),"reference cache retains metadata rather than motion curves");
                var clips=new List<Clip>{new Clip{Name="Loop"},new Clip{Name="Stop",Loop=true},new Clip{Name="Unknown",Loop=true},new Clip{Name="loop"}};
                check(reference.ApplyLoops(clips)==2&&clips[0].Loop&&!clips[1].Loop&&clips[2].Loop&&!clips[3].Loop,"reference copies true and false loop flags by exact name");
                var data=new AnimationData{Name="Loop",Start=0,End=10,Bones=new List<Core.Bone>{new Core.Bone{Name="Root",Parent=-1}},
                    Channels=new List<Channel>{new Channel{Bone="Root",Index=3,Keys=new List<Key>{new Key{Time=0,Value=0},new Key{Time=10,Value=1}}}}};
                var settings=new Settings{ReferencePath=path,AutoSetLoopFlags=true,AutoAssignUserData=true};
                var result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);
                var saved=new SkeletalAnim();saved.Import(result.Path);
                check(saved.Loop&&BfskaWriter.ReferenceVersion(result.Path)==reference.Version,"reference determines output version and loop");
                check((saved.BoneAnims[0].FlagsTransform&BoneAnimFlagsTransform.SegmentScaleCompensate)!=0,"matching reference bone compensation is preserved");
                check(PlayerUserData.Matches(reference.Find("Loop"),saved),"all five User Data types survive reference export");
                saved.UserDatas.First(f=>f.Type==UserDataType.Int32).GetValueInt32Array()[0]=999;
                check(reference.Find("Loop").UserDatas.First(f=>f.Type==UserDataType.Int32).GetValueInt32Array()[0]==3,"metadata arrays are not shared with cached reference");
                settings.KeepManualLoop=true;settings.Loop=false;
                result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);saved.Import(result.Path);
                check(!saved.Loop,"manual per-animation loop overrides reference default");
                settings.KeepManualLoop=false;settings.Loop=true;data.Name="Stop";
                result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);saved.Import(result.Path);
                check(!saved.Loop&&saved.UserDatas.Count==0,"non-looping match and absent User Data remain empty");
                data.Name="Walk";
                result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);saved.Import(result.Path);
                check(saved.Loop&&saved.UserDatas.Count==0,"unmatched reference does not borrow bundled BOTW metadata");
                data.Name="Loop";settings.AutoSetLoopFlags=false;settings.AutoAssignUserData=false;settings.Loop=false;
                result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);saved.Import(result.Path);
                check(!saved.Loop&&saved.UserDatas.Count==0,"reference metadata options can be disabled");
                var replacement=new ResFile(path);replacement.SkeletalAnims[0].Loop=false;replacement.Save(path);
                File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddSeconds(2));
                check(!ReferenceBfres.Load(path).Find("Loop").Loop,"changed reference file invalidates cache");
            }
            string raw=Create(directory,10),yaz=Path.Combine(directory,"reference.sbfres");
            var bytes=File.ReadAllBytes(raw);
            using(var stream=File.Create(yaz)){
                stream.Write(new byte[]{89,97,122,48,(byte)(bytes.Length>>24),(byte)(bytes.Length>>16),(byte)(bytes.Length>>8),(byte)bytes.Length,0,0,0,0,0,0,0,0},0,16);
                for(int i=0;i<bytes.Length;i+=8){stream.WriteByte(255);stream.Write(bytes,i,Math.Min(8,bytes.Length-i));}
            }
            check(ReferenceBfres.Load(yaz).Count==2,"Yaz0-compressed Switch reference loads");
            string invalid=Path.Combine(directory,"invalid-reference.bfres");File.WriteAllBytes(invalid,new byte[]{1,2,3});
            bool rejected=false;try{ReferenceBfres.Load(invalid);}catch(InvalidDataException){rejected=true;}
            check(rejected,"invalid reference is rejected without reusing cached metadata");
            File.WriteAllBytes(invalid,new byte[]{89,97,122,48,0,0,0,3,0,0,0,0,0,0,0,0,0,16,0});
            rejected=false;try{ReferenceBfres.Load(invalid);}catch(InvalidDataException){rejected=true;}
            check(rejected,"invalid Yaz0 back-reference is rejected");
            ZstandardTests.Run(directory,check);
        }
    }
}
