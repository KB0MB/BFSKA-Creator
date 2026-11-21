using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Core
{
    public sealed class ReferenceBfres
    {
        static readonly object gate=new object();
        static ReferenceBfres cached;
        readonly Dictionary<string,SkeletalAnim> animations;
        readonly string path;
        readonly long length,timestamp;
        readonly string stringTable;
        readonly long stringLength,stringTimestamp;
        public uint Version { get; private set; }
        public int Profile { get { return Version==WiiUAnimation.Version?4:(int)(Version>>16&255); } }
        public int Count { get { return animations.Count; } }
        internal string Identity { get { return path+"|"+length+"|"+timestamp+"|"+stringTable+"|"+stringLength+"|"+stringTimestamp; } }

        ReferenceBfres(string path,long length,long timestamp,byte[] data)
        {
            this.path=path;this.length=length;this.timestamp=timestamp;
            if(data.Length<32||data[0]!='F'||data[1]!='R'||data[2]!='E'||data[3]!='S')
                throw new InvalidDataException("Choose a BFRES (.bfres, .sbfres or .bfres.zs), not a standalone BFSKA.");
            IEnumerable<SkeletalAnim> source;
            if(data[4]==4&&data[5]==5&&data[6]==0&&data[7]==3&&data[8]==0xfe&&data[9]==0xff){
                Version=WiiUAnimation.Version;
                Syroot.NintenTools.Bfres.ResFile file;
                using(var stream=new MemoryStream(data,false))file=new Syroot.NintenTools.Bfres.ResFile(stream);
                source=file.SkeletalAnims.Values.Select(a=>WiiUAnimation.ToGraph(a,true));
            }else{
            // Some Switch writers emit the opposite BOM while keeping the Switch
            // little-endian layout. Wii U stores its version in this padding slot.
            if(data[4]!=0x20||data[5]!=0x20||data[6]!=0x20||data[7]!=0x20||
                !((data[12]==0xff&&data[13]==0xfe)||(data[12]==0xfe&&data[13]==0xff)))
                throw new InvalidDataException("The reference must be a supported Switch BFRES or BOTW Wii U v4.5.0.3 BFRES.");
            Version=BitConverter.ToUInt32(data,8);
            int major=(int)(Version>>16&255);
            if((Version>>24)!=0||(major!=5&&major!=8&&major!=9&&major!=10))
                throw new InvalidDataException("The reference uses an unsupported BFRES version. Supported Switch versions: 5, 8, 9 and 10.");
            if(major>=10&&(data.Length<=0xee||(data[0xee]&4)!=0))
                throw new InvalidDataException("Choose an animation BFRES, not an external string table.");
            ResFile file;
            var previousStrings=StringCache.Strings;
            try{
                // The parser uses a global string cache. Isolate each reference so
                // another dump's strings cannot affect ordinary pointer-based files.
                StringCache.Strings=new Dictionary<long,string>();
                if(major>=10&&(data[0xee]&2)!=0){
                    stringTable=ReferenceAssets.FindStrings(path);
                    var info=new FileInfo(stringTable);stringLength=info.Length;stringTimestamp=info.LastWriteTimeUtc.Ticks;
                    ReferenceAssets.LoadStrings(stringTable);
                }
                using(var stream=new MemoryStream(data,false))file=new ResFile(stream);
            }finally{StringCache.Strings=previousStrings;}
            source=file.SkeletalAnims;
            }
            animations=new Dictionary<string,SkeletalAnim>(StringComparer.Ordinal);
            foreach(var animation in source){
                if(string.IsNullOrEmpty(animation.Name)||animations.ContainsKey(animation.Name))
                    throw new InvalidDataException("The reference contains missing or duplicate skeletal-animation names.");
                // Retain metadata only; a player pack can contain millions of
                // motion keys that this reference feature never needs again.
                var metadata=new SkeletalAnim{Name=animation.Name,Loop=animation.Loop,
                    FlagsScale=animation.FlagsScale,FlagsRotate=animation.FlagsRotate};
                foreach(var bone in animation.BoneAnims)
                    metadata.BoneAnims.Add(new BoneAnim{Name=bone.Name,FlagsTransform=bone.FlagsTransform});
                PlayerUserData.CopyFrom(metadata,animation);
                animations.Add(animation.Name,metadata);
            }
            if(animations.Count==0)throw new InvalidDataException("This BFRES contains no skeletal animations.");
        }

        public static ReferenceBfres Load(string path)
        {
            path=Path.GetFullPath(path);
            lock(gate){
                var info=new FileInfo(path);
                if(!info.Exists)throw new FileNotFoundException("Reference BFRES not found. Select a new reference or clear it in Settings.",path);
                if(cached!=null&&StringComparer.OrdinalIgnoreCase.Equals(cached.path,path)&&cached.length==info.Length&&cached.timestamp==info.LastWriteTimeUtc.Ticks&&cached.StringTableUnchanged())return cached;
                if(info.Length>512L*1024*1024)throw new InvalidDataException("Reference BFRES exceeds the 512 MB loading limit.");
                var bytes=ReferenceAssets.Decode(File.ReadAllBytes(path),path);
                if(bytes.Length>=4&&bytes[0]=='Y'&&bytes[1]=='a'&&bytes[2]=='z'&&bytes[3]=='0')bytes=DecodeYaz0(bytes);
                var loaded=new ReferenceBfres(path,info.Length,info.LastWriteTimeUtc.Ticks,bytes);
                cached=loaded;return loaded;
            }
        }
        bool StringTableUnchanged()
        {
            if(stringTable==null)return true;
            var info=new FileInfo(stringTable);return info.Exists&&info.Length==stringLength&&info.LastWriteTimeUtc.Ticks==stringTimestamp;
        }
        internal SkeletalAnim Find(string name)
        {
            SkeletalAnim animation;return animations.TryGetValue(name,out animation)?animation:null;
        }
        public int ApplyLoops(IEnumerable<Clip> clips)
        {
            int matched=0;
            foreach(var clip in clips){var animation=Find(clip.Name);if(animation!=null){clip.Loop=animation.Loop;matched++;}}
            return matched;
        }
        public static int ApplyLoops(IEnumerable<Clip> clips,Settings settings)
        {
            if(!settings.AutoSetLoopFlags)return 0;
            if(!string.IsNullOrWhiteSpace(settings.ReferencePath))return Load(settings.ReferencePath).ApplyLoops(clips);
            return PlayerLoopFlags.Apply(clips,true,settings.LoopFlagGame);
        }
        static byte[] DecodeYaz0(byte[] input)
        {
            if(input.Length<16)throw new InvalidDataException("Truncated Yaz0 reference.");
            uint size=((uint)input[4]<<24)|((uint)input[5]<<16)|((uint)input[6]<<8)|input[7];
            if(size>512u*1024*1024)throw new InvalidDataException("Decompressed reference exceeds the 512 MB loading limit.");
            var output=new byte[(int)size];int source=16,destination=0,bits=0,code=0;
            while(destination<output.Length){
                if(bits==0){if(source>=input.Length)throw new InvalidDataException("Truncated Yaz0 control data.");code=input[source++];bits=8;}
                if((code&128)!=0){
                    if(source>=input.Length)throw new InvalidDataException("Truncated Yaz0 literal.");
                    output[destination++]=input[source++];
                }else{
                    if(source+1>=input.Length)throw new InvalidDataException("Truncated Yaz0 match.");
                    int a=input[source++],b=input[source++],count=a>>4,distance=((a&15)<<8)+b+1;
                    if(count==0){if(source>=input.Length)throw new InvalidDataException("Truncated Yaz0 length.");count=input[source++]+18;}else count+=2;
                    if(distance>destination||count>output.Length-destination)throw new InvalidDataException("Invalid Yaz0 reference range.");
                    for(int i=0;i<count;i++){output[destination]=output[destination-distance];destination++;}
                }
                code<<=1;bits--;
            }
            return output;
        }
    }
}
