using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Core
{
    internal static class SkeletonCompression
    {
        const double Radians=Math.PI/180;
        const double MaxDriftFraction=.00025;

        sealed class Joint
        {
            internal int Parent,Root;
            internal BoneAnim Track;
            internal double Reach;
            internal readonly double[] Base=new double[6];
            internal readonly AnimCurve[] Original=new AnimCurve[6];
            internal readonly AnimCurve[] Candidate=new AnimCurve[3];
            internal readonly Channel[] Changed=new Channel[3];
            internal double Tolerance;
            internal bool Reject;

            internal Vector3 Position(double time)
            {
                return new Vector3(Value(Original,3,time),Value(Original,4,time),Value(Original,5,time));
            }
            float Value(AnimCurve[] curves,int axis,double time)
            {
                return (float)(curves[axis]==null?Base[axis]:CurveEncoding.Evaluate(curves[axis],time));
            }
            internal Quaternion Rotation(AnimCurve[] curves,double time)
            {
                var x=Quaternion.CreateFromAxisAngle(Vector3.UnitX,Value(curves,0,time));
                var y=Quaternion.CreateFromAxisAngle(Vector3.UnitY,Value(curves,1,time));
                var z=Quaternion.CreateFromAxisAngle(Vector3.UnitZ,Value(curves,2,time));
                return z*y*x;
            }
        }

        internal static void Apply(AnimationData data,SkeletalAnim anim,Settings settings,
            Dictionary<Channel,double> limits,CancellationToken token)
        {
            // The position test models rigid joint transforms, not scale inheritance.
            if(settings.RotationTolerance>=.03||anim.FrameCount>65535||
                anim.BoneAnims.Any(b=>b.Curves.Any(c=>c.AnimDataOffset<16)||
                    (b.FlagsBase.HasFlag(BoneAnimFlagsBase.Scale)&&
                    (b.BaseData.Scale.X!=1||b.BaseData.Scale.Y!=1||b.BaseData.Scale.Z!=1))))return;
            var tracks=anim.BoneAnims.ToDictionary(b=>b.Name,StringComparer.Ordinal);
            var joints=new Joint[data.Bones.Count];
            for(int i=0;i<joints.Length;i++){
                var bone=data.Bones[i];
                if(bone.Parent>=i||bone.Parent< -1)return;
                var joint=joints[i]=new Joint{Parent=bone.Parent,Root=bone.Parent<0?i:joints[bone.Parent].Root};
                tracks.TryGetValue(bone.Name,out joint.Track);
                for(int j=0;j<6;j++){
                    var flag=j<3?BoneAnimFlagsBase.Rotate:BoneAnimFlagsBase.Translate;
                    bool present=joint.Track!=null&&(joint.Track.FlagsBase&flag)!=0;
                    joint.Base[j]=present?BfskaWriter.BaseValue(joint.Track,j+3):
                        bone.RestTransform[j]*(j<3?Radians:settings.TranslationScale);
                    if(present)joint.Original[j]=joint.Track.Curves.FirstOrDefault(c=>c.AnimDataOffset==BfskaWriter.Offsets[j+3]);
                    if(j<3)joint.Candidate[j]=joint.Original[j];
                }
            }
            // Use the longest path of local offsets, independent of model units or root travel.
            for(int i=joints.Length-1;i>=0;i--){
                var j=joints[i];
                if(j.Parent<0)continue;
                var parent=joints[j.Parent];
                parent.Reach=Math.Max(parent.Reach,j.Position(0).Length()+j.Reach);
            }
            var channels=data.Channels.ToLookup(c=>c.Bone);
            bool changed=false;
            for(int i=0;i<joints.Length;i++){
                var j=joints[i];
                double reach=joints[j.Root].Reach;
                if(j.Parent<0||j.Track==null||!(reach>0)||double.IsInfinity(reach))continue;
                // A rotation near the root moves distant joints farther than a fingertip does.
                j.Tolerance=Math.Min(.03,settings.RotationTolerance*Math.Min(10,reach/Math.Max(j.Reach,reach*.1)*2));
                foreach(var c in channels[data.Bones[i].Name]){
                    if(c.Index<3||c.Index>5||c.SourceKeys==null||j.Tolerance<=c.ReductionTolerance)continue;
                    int axis=c.Index-3;
                    var original=j.Original[axis];
                    if(original==null)continue;
                    var source=c.SourceKeys.Select(k=>new Key{Time=k.Time-data.Start,Value=k.Value*Radians,
                        In=k.In*Radians,Out=k.Out*Radians}).ToList();
                    var replacement=CurveOptimizer.RefitRotation(source,original,j.Tolerance*Radians,
                        BfskaWriter.PackingTolerance(c.Index),token);
                    if(replacement==original)continue;
                    j.Candidate[axis]=replacement;
                    j.Changed[axis]=c;
                    changed=true;
                }
            }
            if(!changed||!CheckPositions(joints,anim.FrameCount,token))return;
            foreach(var j in joints){
                if(j.Reject)continue;
                for(int axis=0;axis<3;axis++){
                    var channel=j.Changed[axis];
                    if(channel==null)continue;
                    if(limits!=null)limits[channel]=j.Tolerance;
                    var curves=j.Track.Curves;
                    int index=curves.IndexOf(j.Original[axis]);
                    if(j.Candidate[axis]!=null)curves[index]=j.Candidate[axis];
                    else{
                        curves.RemoveAt(index);
                        j.Track.FlagsCurve&=~BfskaWriter.Flags[axis+3];
                        var r=j.Track.BaseData.Rotate;
                        if(r.X==0&&r.Y==0&&r.Z==0&&!curves.Any(c=>c.AnimDataOffset>=32))
                            j.Track.FlagsTransform|=BoneAnimFlagsTransform.RotateZero;
                    }
                }
            }
        }

        struct Pose
        {
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal Pose Child(Vector3 offset,Quaternion local)
            {
                return new Pose{Position=Position+Vector3.Transform(offset,Rotation),Rotation=Rotation*local};
            }
        }

        static bool CheckPositions(Joint[] joints,int end,CancellationToken token)
        {
            var normal=new Pose[joints.Length];
            var compact=new Pose[joints.Length];
            // Removing an ancestor's change can affect siblings. Recheck the whole
            // pose after each rollback; keep the normal export if it won't converge.
            for(int pass=0;pass<4;pass++){
                bool retry=false;
                for(int sample=0;sample<=end*4;sample++){
                    token.ThrowIfCancellationRequested();
                    double time=sample*.25;
                    for(int i=0;i<joints.Length;i++){
                        var j=joints[i];
                        var rotation=j.Rotation(j.Original,time);
                        if(j.Parent<0){
                            normal[i]=compact[i]=new Pose{Rotation=rotation};
                            continue;
                        }
                        var offset=j.Position(time);
                        normal[i]=normal[j.Parent].Child(offset,rotation);
                        compact[i]=compact[j.Parent].Child(offset,j.Reject?rotation:j.Rotation(j.Candidate,time));
                        double limit=joints[j.Root].Reach*MaxDriftFraction;
                        if(Vector3.DistanceSquared(normal[i].Position,compact[i].Position)<=limit*limit)continue;
                        for(int p=j.Parent;p>=0;p=joints[p].Parent)joints[p].Reject=true;
                        retry=true;
                    }
                }
                if(!retry)return true;
            }
            return false;
        }
    }
}
