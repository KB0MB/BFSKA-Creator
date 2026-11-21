using System;
using System.Collections.Generic;
using System.Linq;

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
        public override string ToString() { return Name; }
    }
    public sealed class Clip
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public double Frames { get; set; }
        public string Source { get; set; }
        public bool Loop { get; set; }
    }
    public sealed class AnimationData
    {
        public string Name;
        public double Start, End;
        public List<Channel> Channels = new List<Channel>();
        public List<Bone> Bones;
        public int SourceKeys;
        public int KeyCount { get { return Channels.Sum(c => c.Keys.Count); } }
    }
}
