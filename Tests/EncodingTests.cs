using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using BfskaCreator.Core;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Tests
{
    internal static class EncodingTests
    {
        static void FrameSharing(string directory,Action<bool,string> check)
        {
            check(Newtonsoft.Json.JsonConvert.DeserializeObject<Settings>("{}").DeduplicateTotkFrames,
                "existing settings inherit frame sharing");
            var data=new AnimationData{Name="SharedTimes",Start=0,End=10,
                Bones=new List<Core.Bone>{new Core.Bone{Name="Root",Parent=-1}},
                Channels=Enumerable.Range(6,3).Select(axis=>new Channel{Bone="Root",Index=axis,
                    Keys=new List<Key>{new Key{Time=0,Value=axis},new Key{Time=10,Value=axis*2}}}).ToList()};
            foreach(int target in new[]{10,5,4,8,9,10}) {
                foreach(bool reference in new[]{false,true}) {
                    if(reference&&target!=5&&target!=10)continue;
                    var settings=new Settings{Version=reference?(target==10?5:10):target,Clean=false};
                    if(reference)settings.ReferencePath=ReferenceTests.Create(directory,target);
                    var result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);
                    var bytes=File.ReadAllBytes(result.Path);
                    settings.DeduplicateTotkFrames=false;
                    var separate=BfskaWriter.Export(data,settings.Copy(),directory,CancellationToken.None);
                    check(target==10?result.Bytes==separate.Bytes-16:bytes.SequenceEqual(File.ReadAllBytes(separate.Path)),
                        "only TOTK shares two redundant aligned tables, target "+target+" reference "+reference);
                    check(!Syroot.NintenTools.NSW.Bfres.Core.ResFileSaver.ShareSkeletalFrameTables,"writer flag restored");
                    if(target!=10)continue;
                    var loaded=new SkeletalAnim();
                    using(var stream=new MemoryStream(bytes))loaded.Import(stream);
                    var curves=loaded.BoneAnims.Single().Curves;
                    curves[0].Frames[1]=7;
                    check(curves[1].Frames[1]==10&&curves[2].Frames[1]==10,"shared tables remain independently editable");
                }
            }
        }

        internal static void Run(string directory,Action<bool,string> check)
        {
            FrameSharing(directory,check);
            double peak;
            check(Math.Abs(CurveFitter.Maximum(new[]{0d,2d,-2d,1e-16},out peak)-.5)<1e-12&&Math.Abs(peak-.5)<1e-12,
                "near-quadratic error peak is not lost to root cancellation");
            check(Math.Abs(CurveFitter.Maximum(new[]{0d,-2d,2d,-1e-16},out peak)-.5)<1e-12,
                "near-quadratic negative error peak");
            var random=new Random(971);
            for(int trial=0;trial<100;trial++){
                var polynomial=new[]{random.NextDouble()-.5,random.NextDouble()*4-2,random.NextDouble()*4-2,(random.NextDouble()-.5)*1e-16};
                double bound=CurveFitter.Maximum(polynomial,out peak);
                for(int sample=0;sample<=256;sample++)
                    check(Math.Abs(CurveFitter.At(polynomial,sample/256d))<=bound+1e-12,"analytic bound covers densely sampled near-quadratic curve");
            }
            var line=Enumerable.Range(0,20).Select(i=>new Key{Time=i,Value=i,In=1,Out=1}).ToList();
            var curve=Enumerable.Range(0,20).Select(i=>new Key{Time=i,Value=i*i,In=2*i,Out=2*i}).ToList();
            var data=new AnimationData{Name="MixedEncoding",Start=0,End=19,
                Bones=new List<Core.Bone>{new Core.Bone{Name="Root",Parent=-1}},
                Channels=new List<Channel>{
                    new Channel{Bone="Root",Index=6,Keys=line},
                    new Channel{Bone="Root",Index=7,Keys=curve},
                    new Channel{Bone="Root",Index=8,Keys=new List<Key>{new Key{Time=0,Value=4}}},
                    new Channel{Bone="Root",Index=0,Keys=line.Select(k=>new Key{Time=k.Time,Value=1+k.Value*.01,In=.01,Out=.01}).ToList()},
                    new Channel{Bone="Root",Index=3,Keys=line.Select(k=>new Key{Time=k.Time,Value=k.Value*90,In=90,Out=90}).ToList()}
                }};
            foreach(int version in new[]{5,8,9,10})foreach(bool loop in new[]{false,true}){
                var result=BfskaWriter.Export(data,new Settings{Version=version,Loop=loop},directory,CancellationToken.None);
                var read=new SkeletalAnim();read.Import(result.Path);
                var bone=read.BoneAnims.Single();
                check(bone.Curves.Single(c=>c.AnimDataOffset==16).CurveType==AnimCurveType.Linear,"linear axis selects smaller native storage");
                check(bone.Curves.Single(c=>c.AnimDataOffset==20).CurveType==AnimCurveType.Cubic,"curved axis keeps cubic tangents");
                check(!bone.Curves.Any(c=>c.AnimDataOffset==24)&&bone.BaseData.Translate.Z==4,"constant axis remains base data");
                check(read.Loop==loop,"mixed encoding retains loop flag");
                foreach(var channel in data.Channels)for(int i=0;i<=190;i++){
                    double time=i*.1;
                    double expected=channel.Index==6?time:channel.Index==7?time*time:channel.Index==8?4:channel.Index==0?1+time*.01:time*90*Math.PI/180;
                    check(Math.Abs(BfskaWriter.Evaluate(bone,channel.Index,time)-expected)<(channel.Index==3?2e-5:channel.Index==0?2e-6:2e-5),
                        "mixed encoding subframe evaluation");
                }
                check(Math.Abs(BfskaWriter.Evaluate(bone,6,-5))<1e-5&&Math.Abs(BfskaWriter.Evaluate(bone,6,24)-19)<1e-5,"linear endpoint hold");
            }
            foreach(double start in new[]{.25,300.25,1500.123456789}){
                data=new AnimationData{Name="FractionalEncoding",Start=0,End=start+10,
                    Bones=new List<Core.Bone>{new Core.Bone{Name="Root",Parent=-1}},
                    Channels=new List<Channel>{new Channel{Bone="Root",Index=6,
                        Keys=Enumerable.Range(0,20).Select(i=>new Key{Time=start+i*.5,Value=i*.0001,In=.0002,Out=.0002}).ToList()}}};
                var result=BfskaWriter.Export(data,new Settings(),directory,CancellationToken.None);
                var read=new SkeletalAnim();read.Import(result.Path);
                var encoded=read.BoneAnims.Single().Curves.Single();
                check(encoded.FrameType==(start<1023?AnimCurveFrameType.Decimal10x5:AnimCurveFrameType.Single),"fractional frame storage preserved");
                check(CurveEncoding.MaximumError(data.Channels[0].Keys,encoded)<=1.2e-5,"continuous fractional-time error bound");
            }
            var arch=new List<Key>{new Key{Time=0,Value=0,Out=1},new Key{Time=1,Value=0,In=-1}};
            var flat=new AnimCurve{CurveType=AnimCurveType.Linear,Scale=1,Frames=new[]{0f,1f},Keys=new float[2,2]};
            check(Math.Abs(CurveEncoding.MaximumError(arch,flat)-.25)<1e-12,"interior error catches equal-endpoint curved motion");
            data.Channels[0].Keys=arch;data.Start=0;data.End=1;data.Name="InteriorCurve";
            check(BfskaWriter.Build(data,new Settings()).BoneAnims.Single().Curves.Single().CurveType==AnimCurveType.Cubic,"do not flatten a curved span");
            var wide=new AnimCurve{FrameType=AnimCurveFrameType.Byte,KeyType=AnimCurveKeyType.Single,CurveType=AnimCurveType.Linear,Frames=new float[20],Keys=new float[20,2]};
            var packed=new AnimCurve{FrameType=AnimCurveFrameType.Byte,KeyType=AnimCurveKeyType.SByte,CurveType=AnimCurveType.Cubic,Frames=new float[20],Keys=new float[20,4]};
            check(CurveEncoding.PayloadSize(packed)<CurveEncoding.PayloadSize(wide),"packed cubic may cost less than float linear");
            var changed=flat.Copy();changed.KeyType=AnimCurveKeyType.SByte;
            check(!CurveEncoding.SameStorage(flat,changed),"validation checks representation, not only values");
            var zigzag=Enumerable.Range(0,40).Select(i=>new Key{Time=i,Value=i*.04+(i%2)*.003}).ToList();
            for(int i=0;i<zigzag.Count;i++){
                zigzag[i].In=i>0?zigzag[i].Value-zigzag[i-1].Value:0;
                zigzag[i].Out=i+1<zigzag.Count?zigzag[i+1].Value-zigzag[i].Value:0;
            }
            var legacy=new AnimCurve{AnimDataOffset=32,CurveType=AnimCurveType.Cubic,KeyType=AnimCurveKeyType.Single,
                FrameType=AnimCurveFrameType.Byte,Scale=1,Frames=zigzag.Select(k=>(float)k.Time).ToArray(),Keys=new float[zigzag.Count,4],EndFrame=39};
            for(int i=0;i<zigzag.Count;i++){
                var p=i+1<zigzag.Count?CurveFitter.Polynomial(zigzag[i],zigzag[i+1]):new[]{zigzag[i].Value,0d,0d,0d};
                for(int j=0;j<4;j++)legacy.Keys[i,j]=(float)p[j];
            }
            var optimized=CurveOptimizer.Choose(zigzag,legacy,.00005,.00002,CancellationToken.None);
            check(CurveEncoding.PayloadSize(optimized)<CurveEncoding.PayloadSize(legacy),"independent candidate fitting reduces encoded bytes");
            check(CurveEncoding.MaximumError(zigzag,optimized)<=.00007,"selection respects original continuous motion");
            var cancellation=new CancellationTokenSource();cancellation.Cancel();
            bool canceled=false;
            try{CurveOptimizer.Choose(zigzag,legacy,.001,.001,cancellation.Token);}catch(OperationCanceledException){canceled=true;}
            check(canceled,"candidate search respects cancellation");
            cancellation.Dispose();
            foreach(double start in new[]{0d,300.25,1500.125}){
                var source=Enumerable.Range(0,40).Select(i=>new Key{Time=start+i,Value=Math.Sin(i*.17),In=.17*Math.Cos(i*.17),Out=.17*Math.Cos(i*.17)}).ToList();
                var fit=CurveOptimizer.FitFractional(source,.00005,4,CancellationToken.None);
                var encoded=new AnimCurve{CurveType=AnimCurveType.Cubic,Scale=1,Frames=fit.Select(k=>(float)k.Time).ToArray(),Keys=new float[fit.Count,4]};
                for(int i=0;i<fit.Count;i++){
                    var p=i+1<fit.Count?CurveFitter.Polynomial(fit[i],fit[i+1]):new[]{fit[i].Value,0d,0d,0d};
                    for(int j=0;j<4;j++)encoded.Keys[i,j]=(float)p[j];
                }
                check(fit[0].Time==source[0].Time&&fit.Last().Time==source.Last().Time,"fractional fitting preserves the source interval");
                check(fit.All(k=>k.Time*32==Math.Truncate(k.Time*32)),"fractional candidates fit the native frame grid");
                check(CurveEncoding.MaximumError(source,encoded)<.000051,"fractional candidate error is checked between source keys");
            }
            foreach(int version in new[]{5,8,9,10}){
                var source=zigzag.Select(k=>k.Copy()).ToList();
                var channel=new Channel{Bone="Root",Index=3,SourceKeys=source,ReductionTolerance=.003,
                    Keys=CurveFitter.Fit(source,.003,CancellationToken.None)};
                data=new AnimationData{Name="OriginalGraphValidation",Start=0,End=39,
                    Bones=new List<Core.Bone>{new Core.Bone{Name="Root",Parent=-1}},Channels=new List<Channel>{channel}};
                var result=BfskaWriter.Export(data,new Settings{Version=version,Loop=true},directory,CancellationToken.None);
                var saved=new SkeletalAnim();saved.Import(result.Path);
                var normalized=source.Select(k=>new Key{Time=k.Time,Value=k.Value*Math.PI/180,In=k.In*Math.PI/180,Out=k.Out*Math.PI/180}).ToList();
                check(CurveEncoding.MaximumError(normalized,saved.BoneAnims.Single().Curves.Single())<=.004*Math.PI/180,"source-aware save verification for every version");
                check(saved.Loop&&saved.FrameCount==39,"optimized export preserves loop and duration");
                check(result.ExportKeys==saved.BoneAnims.Single().Curves.Sum(c=>c.Frames.Length),"reported keys reflect stored representation");
            }
            TestSkeletonCompression(directory,check);
        }

        static void TestSkeletonCompression(string directory,Action<bool,string> check)
        {
            var data=new AnimationData{Name="Chain",End=1,Bones=new List<Core.Bone>()};
            // Three individually small bends add up to a large fingertip error
            // halfway between frames. The leaf's rotation can still be simplified.
            for(int i=0;i<5;i++){
                var bone=new Core.Bone{Name="Joint"+i,Parent=i-1};
                data.Bones.Add(bone);
                if(i==4)bone.RestTransform[3]=1;
                var source=new List<Key>{new Key{Time=0,Out=.0232},new Key{Time=1,In=-.0232}};
                data.Channels.Add(new Channel{Bone=bone.Name,Index=5,SourceKeys=source,
                    Keys=CurveFitter.Fit(source,.003,CancellationToken.None),ReductionTolerance=.003});
            }
            var settings=new Settings();
            check(settings.SkeletonAware,"new settings enable skeleton-aware compression");
            check(Newtonsoft.Json.JsonConvert.DeserializeObject<Settings>("{}").SkeletonAware,"older settings inherit the new default");
            var disabled=new Settings{SkeletonAware=false}.Copy();
            check(!disabled.SkeletonAware,"explicit opt-out survives settings round trip");
            check(BfskaWriter.Build(data,disabled).BoneAnims.All(b=>b.Curves.Count==1),"explicit opt-out uses normal cleanup");
            var compact=BfskaWriter.Build(data,settings);
            check(compact.BoneAnims.Take(4).All(b=>b.Curves.Count==1),"rollback protects a distant joint between frames");
            check(compact.BoneAnims.Last().Curves.Count==0,"leaf can use its base rotation");
            foreach(int version in new[]{4,5,8,9,10}){
                settings.Version=version;
                var result=BfskaWriter.Export(data,settings,directory,CancellationToken.None);
                check(result.ExportKeys==8,"adaptive round trip "+version);
            }
            settings.Clean=false;
            check(BfskaWriter.Build(data,settings).BoneAnims.All(b=>b.Curves.Count==1),"disabled cleaning bypasses adaptive fitting");
            settings.Clean=true;
            data.Channels.Add(new Channel{Bone="Joint1",Index=0,Keys=new List<Key>{new Key{Value=2}}});
            check(BfskaWriter.Build(data,settings).BoneAnims.Last().Curves.Count==1,"preserve standard fitting on scaled rigs");
        }
    }
}
