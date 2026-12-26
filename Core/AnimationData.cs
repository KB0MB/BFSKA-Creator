using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace BfskaCreator.Core
{
    public sealed class Key
    {
        public double Time, Value, In, Out;
        public Key Copy() { return (Key)MemberwiseClone(); }
    }
    public sealed class Channel
    {
        public string Bone;
        public int Index;
        public List<Key> Keys = new List<Key>();
        internal List<Key> SourceKeys;
        internal double ReductionTolerance;
    }
    public sealed class Bone
    {
        public string Name { get; set; }
        public int Parent { get; set; }
        internal readonly double[] RestTransform=new double[6];
        public override string ToString() { return Name; }
    }
    public sealed class Clip
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public double Frames { get; set; }
        public int? FrameLimit { get; set; }
        public string Source { get; set; }
        public bool Loop { get; set; }
    }
    public sealed class AnimationData
    {
        public string Name;
        public double Start, End;
        public List<Channel> Channels = new List<Channel>();
        public List<Bone> Bones;
        internal bool HasHierarchy=true;
        public int SourceKeys;
        public int KeyCount { get { return Channels.Sum(c => c.Keys.Count); } }

        internal void PrepareCurves(Clip clip,Settings settings,CancellationToken token)
        {
            if(clip.FrameLimit.HasValue)TrimEnd(clip.FrameLimit.Value);
            SourceKeys=KeyCount;
            foreach(var channel in Channels){
                token.ThrowIfCancellationRequested();
                if(settings.Reverse)channel.Keys=channel.Keys.AsEnumerable().Reverse().Select(k=>new Key{Time=Start+End-k.Time,Value=k.Value,In=-k.Out,Out=-k.In}).ToList();
                if(settings.Clean){
                    channel.SourceKeys=channel.Keys;
                    channel.ReductionTolerance=channel.Index<3?settings.ScaleTolerance:channel.Index<6?settings.RotationTolerance:settings.TranslationTolerance;
                    channel.Keys=CurveFitter.Fit(channel.Keys,channel.ReductionTolerance,token);
                }else CurveFitter.Validate(channel.Keys);
            }
        }

        // Work in export-relative time so even a fractional FBX start gives
        // the requested integer end frame. Trim before reversing or fitting.
        internal void TrimEnd(int frame)
        {
            if(frame<0)throw new ArgumentOutOfRangeException(nameof(frame));
            foreach(var channel in Channels){
                var keys=channel.Keys;
                foreach(var key in keys)key.Time-=Start;
                int i=keys.FindIndex(k=>(float)k.Time>=frame);
                if(i<0)continue;
                var end=keys[i];
                if(i==0){
                    // The first key is held before the channel starts.
                    end.In=0;
                }else if((float)end.Time!=frame){
                    var left=keys[i-1];
                    double h=end.Time-left.Time,u=(frame-left.Time)/h;
                    var p=CurveFitter.Polynomial(left,end);
                    end.Value=CurveFitter.At(p,u);
                    end.In=(p[1]+2*p[2]*u+3*p[3]*u*u)/h;
                }
                end.Time=frame;
                end.Out=0;
                keys.RemoveRange(i+1,keys.Count-i-1);
            }
            Start=0;
            End=frame;
        }
    }
}
