using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Syroot.Maths;
using Syroot.NintenTools.NSW.Bfres;
using SwitchSaver = Syroot.NintenTools.NSW.Bfres.Core.ResFileSaver;

namespace BfskaCreator.Core
{
    public sealed class ExportResult
    {
        public string Path;
        public long Bytes;
        public int SourceKeys, ExportKeys, Bones;
        internal Dictionary<(string Bone,int Axis),double> AdaptiveLimits;
    }
    public static class BfskaWriter
    {
        internal const uint TotkVersion = 0x000A0000;
        static readonly object SwitchExportLock = new object();
        public static readonly uint[] Offsets = {4,8,12,32,36,40,16,20,24};
        internal static readonly BoneAnimFlagsCurve[] Flags = {
            BoneAnimFlagsCurve.ScaleX,BoneAnimFlagsCurve.ScaleY,BoneAnimFlagsCurve.ScaleZ,
            BoneAnimFlagsCurve.RotateX,BoneAnimFlagsCurve.RotateY,BoneAnimFlagsCurve.RotateZ,
            BoneAnimFlagsCurve.TranslateX,BoneAnimFlagsCurve.TranslateY,BoneAnimFlagsCurve.TranslateZ};
        public static uint ReferenceVersion(string path)
        {
            using(var stream=File.OpenRead(path)) {
                var header=new byte[28];
                if(stream.Read(header,0,28)!=28 || header[0]!=0x7f ||
                    System.Text.Encoding.ASCII.GetString(header,1,7)!="fresSUB" ||
                    System.Text.Encoding.ASCII.GetString(header,12,4)!="FSKA")
                    throw new InvalidDataException("Select a standalone .bfska exported by Toolbox or BFSKA Creator.");
                uint version=(uint)(header[8]<<24|header[9]<<16|header[10]<<8|header[11]);
                uint platform=(uint)(header[24]<<24|header[25]<<16|header[26]<<8|header[27]);
                if(version==WiiUAnimation.Version&&platform==0)return version;
                int major=(int)(version>>16&255);
                if(platform!=1||header[8]!=0 || (major!=5 && (major<8 || major>10))) throw new InvalidDataException("Unsupported BFSKA platform/version.");
                return version;
            }
        }
        internal static double PackingTolerance(int c) { return c<3?.000001:c<6?Math.PI/180*.001:.00001; }
        static void Pack(AnimCurve curve,double tolerance)
        {
            float min=float.MaxValue,max=float.MinValue;
            for(int i=0;i<curve.Frames.Length;i++) {min=Math.Min(min,curve.Keys[i,0]);max=Math.Max(max,curve.Keys[i,0]);}
            float offset=(float)(((double)min+max)*.5);
            double magnitude=0;
            for(int i=0;i<curve.Frames.Length;i++) for(int j=0;j<4;j++)
                magnitude=Math.Max(magnitude,Math.Abs((double)curve.Keys[i,j]-(j==0?offset:0)));
            if(magnitude==0) return;
            foreach(int limit in new[]{126,32760}) {
                float scale=(float)(magnitude/limit);
                if(!(scale>0)||float.IsInfinity(scale)) continue;
                var packed=new float[curve.Frames.Length,4]; bool fits=true;
                for(int i=0;i<curve.Frames.Length && fits;i++) {
                    double error=0;
                    for(int j=0;j<4;j++) {
                        double encoded=Math.Round(((double)curve.Keys[i,j]-(j==0?offset:0))/scale);
                        if(Math.Abs(encoded)>limit+1) {fits=false;break;}
                        packed[i,j]=(float)encoded;
                        error+=Math.Abs((j==0?offset:0)+encoded*scale-curve.Keys[i,j]);
                    }
                    if(error>tolerance) fits=false;
                }
                if(fits) {curve.Keys=packed;curve.Scale=scale;curve.Offset=offset;curve.KeyType=limit==126?AnimCurveKeyType.SByte:AnimCurveKeyType.Int16;return;}
            }
        }
        public static SkeletalAnim Build(AnimationData data,Settings settings,SkeletalAnim reference=null)
        {
            return Build(data,settings,reference,CancellationToken.None);
        }
        static SkeletalAnim Build(AnimationData data,Settings settings,SkeletalAnim reference,CancellationToken token,Dictionary<Channel,double> limits=null)
        {
            settings.Validate();
            if(data.Channels.Count==0 || data.End<data.Start || data.End-data.Start>int.MaxValue)
                throw new InvalidDataException("Invalid or empty animation.");
            var anim=new SkeletalAnim{Name=data.Name,Path="",FrameCount=(int)Math.Ceiling(data.End-data.Start),
                FlagsRotate=SkeletalAnimFlagsRotate.EulerXYZ,FlagsScale=reference?.FlagsScale??SkeletalAnimFlagsScale.Maya,
                Loop=settings.Loop,BakedSize=0};
            var referenceBones=reference?.BoneAnims.ToDictionary(b=>b.Name,StringComparer.Ordinal);
            foreach(var group in data.Channels.GroupBy(c=>c.Bone)) {
                token.ThrowIfCancellationRequested();
                var values=new float[]{1,1,1,0,0,0,0,0,0};
                bool scale=group.Any(c=>c.Index<3),rotate=group.Any(c=>c.Index>=3&&c.Index<6),translate=group.Any(c=>c.Index>=6);
                var bone=new BoneAnim{Name=group.Key,Curves=new List<AnimCurve>(),
                    FlagsBase=(scale?BoneAnimFlagsBase.Scale:0)|(rotate?BoneAnimFlagsBase.Rotate:0)|(translate?BoneAnimFlagsBase.Translate:0),
                    BeginRotate=(byte)(scale?3:0),BeginTranslate=(byte)((scale?3:0)+(rotate?3:0)),
                    BeginBaseTranslate=(byte)((scale?3:0)+(rotate?4:0))};
                foreach(var c in group.OrderBy(c=>c.Index)) {
                    double unit=c.Index>=3&&c.Index<6?Math.PI/180:1;
                    var keys=c.Keys.Select(k=>new Key{Time=k.Time-data.Start,Value=k.Value*unit,In=k.In*unit,Out=k.Out*unit}).ToList();
                    values[c.Index]=(float)keys[0].Value;
                    if(keys.All(k=>k.Value==keys[0].Value && k.In==0 && k.Out==0)) continue;
                    var curve=new AnimCurve{AnimDataOffset=Offsets[c.Index],CurveType=AnimCurveType.Cubic,
                        FrameType=AnimCurveFrameType.Single,KeyType=AnimCurveKeyType.Single,
                        Scale=1,Offset=0,StartFrame=(float)keys[0].Time,EndFrame=(float)keys.Last().Time,
                        Frames=keys.Select(k=>(float)k.Time).ToArray(),Keys=new float[keys.Count,4]};
                    for(int i=0;i<keys.Count;i++) {
                        if(i>0 && curve.Frames[i]<=curve.Frames[i-1]) throw new InvalidDataException("Key times are too close for BFSKA float precision.");
                        var coefficients=i==keys.Count-1?new[]{keys[i].Value,0d,0d,0d}:CurveFitter.Polynomial(keys[i],keys[i+1]);
                        for(int j=0;j<4;j++) {
                            curve.Keys[i,j]=(float)coefficients[j];
                            if(float.IsNaN(curve.Keys[i,j])||float.IsInfinity(curve.Keys[i,j])) throw new InvalidDataException("Curve exceeds BFSKA numeric range.");
                        }
                    }
                    if(curve.Frames.All(f=>f>=0&&f<=255&&f==Math.Truncate(f))) curve.FrameType=AnimCurveFrameType.Byte;
                    else if(curve.Frames.All(f=>f>=0&&f<=1023&&f*32==Math.Truncate(f*32))) curve.FrameType=AnimCurveFrameType.Decimal10x5;
                    var raw=curve.Copy();
                    Pack(curve,PackingTolerance(c.Index));
                    curve=CurveEncoding.Choose(raw,curve,keys,PackingTolerance(c.Index));
                    if(c.SourceKeys!=null) {
                        var source=c.SourceKeys.Select(k=>new Key{Time=k.Time-data.Start,Value=k.Value*unit,In=k.In*unit,Out=k.Out*unit}).ToList();
                        curve=CurveOptimizer.Choose(source,curve,c.ReductionTolerance*unit,PackingTolerance(c.Index),token);
                    }
                    bone.Curves.Add(curve); bone.FlagsCurve|=Flags[c.Index];
                }
                bone.BaseData=new BoneAnimData{Scale=new Vector3F(values[0],values[1],values[2]),
                    Rotate=new Vector4F(values[3],values[4],values[5],1),Translate=new Vector3F(values[6],values[7],values[8])};
                if(values.Take(3).All(v=>v==1)&&!bone.Curves.Any(c=>c.AnimDataOffset<16)) bone.FlagsTransform|=BoneAnimFlagsTransform.ScaleOne|BoneAnimFlagsTransform.ScaleUniform;
                if(values.Skip(3).Take(3).All(v=>v==0)&&!bone.Curves.Any(c=>c.AnimDataOffset>=32)) bone.FlagsTransform|=BoneAnimFlagsTransform.RotateZero;
                if(values.Skip(6).All(v=>v==0)&&!bone.Curves.Any(c=>c.AnimDataOffset>=16&&c.AnimDataOffset<=24)) bone.FlagsTransform|=BoneAnimFlagsTransform.TranslateZero;
                BoneAnim original;
                if(referenceBones!=null && referenceBones.TryGetValue(bone.Name,out original))
                    bone.FlagsTransform|=original.FlagsTransform&BoneAnimFlagsTransform.SegmentScaleCompensate;
                // Without an FBX hierarchy, follow Toolbox's .anim convention for non-root tracks.
                else if(data.HasHierarchy?data.Bones.Any(b=>b.Name==bone.Name&&b.Parent>=0):
                    bone.Name.IndexOf("root",StringComparison.OrdinalIgnoreCase)<0)
                    bone.FlagsTransform|=BoneAnimFlagsTransform.SegmentScaleCompensate;
                anim.BoneAnims.Add(bone);
            }
            if(data.HasHierarchy&&settings.Clean&&settings.SkeletonAware)
                SkeletonCompression.Apply(data,anim,settings,limits,token);
            anim.BindIndices=Enumerable.Repeat(ushort.MaxValue,anim.BoneAnims.Count).ToArray();
            if(string.IsNullOrWhiteSpace(settings.ReferencePath))PlayerUserData.Apply(anim,settings.AutoAssignUserData);
            else if(settings.AutoAssignUserData)PlayerUserData.CopyFrom(anim,reference);
            if(reference!=null&&settings.AutoSetLoopFlags&&!settings.KeepManualLoop)anim.Loop=reference.Loop;
            return anim;
        }
        public static double Evaluate(BoneAnim bone,int channel,double time)
        {
            var curve=bone.Curves.FirstOrDefault(c=>c.AnimDataOffset==Offsets[channel]);
            return curve==null?BaseValue(bone,channel):CurveEncoding.Evaluate(curve,time);
        }
        internal static double BaseValue(BoneAnim bone,int channel)
        {
            var b=bone.BaseData;
            return new double[]{b.Scale.X,b.Scale.Y,b.Scale.Z,b.Rotate.X,b.Rotate.Y,b.Rotate.Z,b.Translate.X,b.Translate.Y,b.Translate.Z}[channel];
        }
        static void Verify(AnimationData data,SkeletalAnim expected,SkeletalAnim actual,CancellationToken token,Dictionary<Channel,double> limits)
        {
            if(actual.Name!=expected.Name||actual.FrameCount!=expected.FrameCount||actual.BoneAnims.Count!=expected.BoneAnims.Count||
                actual.Loop!=expected.Loop||actual.FlagsScale!=expected.FlagsScale||actual.FlagsRotate!=expected.FlagsRotate||
                !actual.BindIndices.SequenceEqual(expected.BindIndices))
                throw new InvalidDataException("BFSKA metadata failed save/reload validation.");
            var bones=actual.BoneAnims.ToDictionary(b=>b.Name);
            if(!PlayerUserData.Matches(expected,actual))
                throw new InvalidDataException("BFSKA User Data failed save/reload validation.");
            foreach(var c in data.Channels) {
                token.ThrowIfCancellationRequested();
                BoneAnim bone;
                if(!bones.TryGetValue(c.Bone,out bone)) throw new InvalidDataException("Missing bone after save.");
                var expectedBone=expected.BoneAnims.First(b=>b.Name==c.Bone);
                if(bone.FlagsBase!=expectedBone.FlagsBase||bone.FlagsTransform!=expectedBone.FlagsTransform||bone.FlagsCurve!=expectedBone.FlagsCurve||
                    bone.BeginRotate!=expectedBone.BeginRotate||bone.BeginTranslate!=expectedBone.BeginTranslate||bone.BeginBaseTranslate!=expectedBone.BeginBaseTranslate||
                    bone.Curves.Count!=expectedBone.Curves.Count)
                    throw new InvalidDataException("Bone flags failed save/reload validation.");
                double unit=c.Index>=3&&c.Index<6?Math.PI/180:1;
                var stored=bone.Curves.FirstOrDefault(curve=>curve.AnimDataOffset==Offsets[c.Index]);
                var intended=expectedBone.Curves.FirstOrDefault(curve=>curve.AnimDataOffset==Offsets[c.Index]);
                if((stored==null)!=(intended==null)||(stored!=null&&!CurveEncoding.SameStorage(intended,stored)))
                    throw new InvalidDataException("Curve encoding failed save/reload validation: "+c.Bone);
                var original=c.SourceKeys??c.Keys;
                double fit=limits.TryGetValue(c,out double adjusted)?adjusted:c.ReductionTolerance;
                double budget=PackingTolerance(c.Index)+(c.SourceKeys!=null?fit*unit:0);
                {
                    var source=original.Select(k=>new Key{Time=k.Time-data.Start,Value=k.Value*unit,In=k.In*unit,Out=k.Out*unit}).ToList();
                    var decodedCurve=stored??new AnimCurve{CurveType=AnimCurveType.Linear,Scale=1,
                        Frames=new[]{(float)source[0].Time},Keys=new float[,]{{(float)Evaluate(bone,c.Index,source[0].Time),0}}};
                    if(CurveEncoding.MaximumError(source,decodedCurve)>budget+CurveEncoding.FloatAllowance(source))
                        throw new InvalidDataException("Continuous curve validation failed: "+c.Bone+" channel "+c.Index);
                }
                for(int i=0;i<original.Count;i++) {
                    int samples=i+1<original.Count?9:1;
                    for(int step=0;step<samples;step++) {
                        double u=step/8d;
                        double frame=original[i].Time+(samples==1?0:u*(original[i+1].Time-original[i].Time));
                        double value=(samples==1?original[i].Value:CurveFitter.At(CurveFitter.Polynomial(original[i],original[i+1]),u))*unit;
                        double decoded=Evaluate(bone,c.Index,frame-data.Start);
                        double tolerance=budget+Math.Max(2e-6,Math.Abs(value)*2e-6);
                        if(double.IsNaN(decoded)||Math.Abs(decoded-value)>tolerance)
                            throw new InvalidDataException("Saved curve validation failed: "+data.Name+", "+c.Bone+" channel "+c.Index+" frame "+(frame-data.Start)+
                                ", expected "+value.ToString("R")+", decoded "+decoded.ToString("R")+", limit "+tolerance.ToString("R"));
                    }
                }
            }
        }
        public static void ValidateName(string name)
        {
            if(string.IsNullOrWhiteSpace(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                name.EndsWith(".")||name.EndsWith(" ")||name.Length>180)
                throw new InvalidDataException("Invalid export name: "+name);
            string stem=name.Split('.')[0].ToUpperInvariant();
            if(new[]{"CON","PRN","AUX","NUL"}.Contains(stem)||
                stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&stem[3]>='1'&&stem[3]<='9')
                throw new InvalidDataException("Reserved Windows filename: "+name);
        }
        // Keep verified files beside their destinations until the whole batch finishes.
        internal sealed class PendingExport : IDisposable
        {
            internal readonly ExportResult Result;
            string temp;
            internal PendingExport(string temp,ExportResult result){this.temp=temp;Result=result;}
            internal void Publish(bool overwrite)
            {
                if(overwrite&&File.Exists(Result.Path))File.Replace(temp,Result.Path,null);
                else File.Move(temp,Result.Path);
                temp=null;
            }
            public void Dispose(){if(temp!=null)File.Delete(temp);}
        }
        public static ExportResult Export(AnimationData data,Settings settings,string directory,CancellationToken token)
        {
            using(var pending=Prepare(data,settings,directory,token)){
                token.ThrowIfCancellationRequested();
                pending.Publish(true);
                return pending.Result;
            }
        }
        internal static PendingExport Prepare(AnimationData data,Settings settings,string directory,CancellationToken token)
        {
            ValidateName(data.Name); settings.Validate(); token.ThrowIfCancellationRequested();
            uint version=settings.FullVersion;
            SkeletalAnim reference=null;
            if(!string.IsNullOrWhiteSpace(settings.ReferencePath)) {
                var container=ReferenceBfres.Load(settings.ReferencePath);
                version=container.Version;reference=container.Find(data.Name);
            }
            var limits=new Dictionary<Channel,double>();
            var anim=Build(data,settings,reference,token,limits);
            Directory.CreateDirectory(directory);
            string path=Path.Combine(directory,data.Name+".bfska");
            string temp=Path.Combine(directory,"."+Guid.NewGuid().ToString("N")+".tmp");
            try {
                SkeletalAnim loaded;
                if(version==WiiUAnimation.Version){
                    var context=WiiUAnimation.Context();WiiUAnimation.FromGraph(anim).Export(temp,context);
                    var native=new Syroot.NintenTools.Bfres.SkeletalAnim();native.Import(temp,context);loaded=WiiUAnimation.ToGraph(native);
                }else{
                    var context=new ResFile{VersionMajor=version>>24,VersionMajor2=version>>16&255,VersionMinor=version>>8&255,VersionMinor2=version&255};
                    // The standalone exporter reads the cached full version.
                    typeof(ResFile).GetProperty("Version",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(context,version);
                    // The Switch writer snapshots a process-wide flag when constructing each saver.
                    lock(SwitchExportLock) {
                        bool previous=SwitchSaver.ShareSkeletalFrameTables;
                        try {
                            SwitchSaver.ShareSkeletalFrameTables=version==TotkVersion&&settings.DeduplicateTotkFrames;
                            anim.Export(temp,context);
                        } finally { SwitchSaver.ShareSkeletalFrameTables=previous; }
                    }
                    loaded=new SkeletalAnim();loaded.Import(temp);
                }
                if(ReferenceVersion(temp)!=version)throw new InvalidDataException("BFSKA version header failed validation.");
                Verify(data,anim,loaded,token,limits);
                token.ThrowIfCancellationRequested();
                return new PendingExport(temp,new ExportResult{Path=path,Bytes=new FileInfo(temp).Length,SourceKeys=data.SourceKeys,
                    AdaptiveLimits=limits.ToDictionary(pair=>(pair.Key.Bone,pair.Key.Index),pair=>pair.Value),
                    ExportKeys=anim.BoneAnims.Sum(b=>b.Curves.Sum(c=>c.Frames.Length)),Bones=anim.BoneAnims.Count});
            } catch { File.Delete(temp); throw; }
        }
    }
}
