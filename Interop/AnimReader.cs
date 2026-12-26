using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using BfskaCreator.Core;

namespace BfskaCreator.Interop
{
    internal sealed class AnimReader : IAnimationReader
    {
        static readonly string[] Names={"scaleX","scaleY","scaleZ","rotateX","rotateY","rotateZ","translateX","translateY","translateZ"};
        static readonly Dictionary<string,double> Rates=new Dictionary<string,double>{
            {"game",15},{"film",24},{"pal",25},{"ntsc",30},{"show",48},{"palf",50},{"ntscf",60}
        };
        readonly string[] paths;
        public List<Bone> Bones { get; }=new List<Bone>();
        public List<Clip> Clips { get; }=new List<Clip>();
        public double Fps { get; private set; }

        internal static IAnimationReader Open(string[] paths,CancellationToken token)
        {
            if(paths.Length==1&&Path.GetExtension(paths[0]).Equals(".fbx",StringComparison.OrdinalIgnoreCase))
                return new FbxReader(paths[0],token);
            if(paths.Length==0||paths.Any(p=>!Path.GetExtension(p).Equals(".anim",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Choose one FBX or one or more .anim files.");
            return new AnimReader(paths,token);
        }

        // Scan metadata only. A selection can contain hundreds of large baked animations.
        internal AnimReader(string[] files,CancellationToken token)
        {
            paths=files;
            var names=new HashSet<string>(StringComparer.Ordinal);
            foreach(var path in paths){
                var data=Parse(path,null,token,out double rate);
                Fps=Clips.Count==0?rate:Fps==rate?rate:0;
                foreach(var c in data.Channels)
                    if(names.Add(c.Bone))Bones.Add(new Bone{Name=c.Bone,Parent=-1});
                Clips.Add(new Clip{Index=Clips.Count,Name=Path.GetFileNameWithoutExtension(path),
                    Source=Path.GetFileName(path),Frames=data.End-data.Start});
            }
        }

        public AnimationData Read(Clip clip,Settings settings,CancellationToken token)
        {
            settings.Validate();
            var data=Parse(paths[clip.Index],settings,token,out _);
            data.Name=clip.Name;
            data.Bones=Bones;
            data.PrepareCurves(clip,settings,token);
            return data;
        }
        public void Dispose() { }

        static double Number(string s)
        {
            if(!double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double n)||double.IsNaN(n)||double.IsInfinity(n))
                throw new InvalidDataException("Invalid number: "+s);
            return n;
        }

        static double Slope(string kind,string[] fields,ref int i,double angleUnit)
        {
            if(kind=="linear")return double.NaN; // Resolve against the adjacent key.
            if(kind=="flat")return 0;
            if(kind!="fixed")throw new InvalidDataException("Unsupported tangent '"+kind+"'. Bake this curve to linear keys first.");
            if(i+1>=fields.Length)throw new InvalidDataException("Incomplete fixed tangent.");
            double angle=Number(fields[i++])*angleUnit;
            Number(fields[i++]); // weight is inactive on unweighted curves
            if(Math.Abs(angle)>=Math.PI/2)throw new InvalidDataException("Invalid fixed tangent angle.");
            return Math.Tan(angle);
        }

        static void AddKey(Channel channel,string[] fields,double unit,double angleUnit,ref bool legacy)
        {
            if(fields.Length<7)throw new InvalidDataException("Incomplete key.");
            int i=7;
            var k=new Key{Time=Number(fields[0]),Value=Number(fields[1])*unit,
                In=Slope(fields[2],fields,ref i,angleUnit)*unit,Out=Slope(fields[3],fields,ref i,angleUnit)*unit};
            if(channel.Keys.Count==0){
                // Legacy Anim Creator writes a dummy zero fixed pair on the first linear sample.
                legacy=legacy&&fields.Length==11&&fields[4]=="1"&&fields[5]=="0"&&fields[6]=="0"&&
                    k.In==0&&k.Out==0&&Number(fields[8])==1&&Number(fields[10])==1;
                k.In=0;
            }else{
                var prev=channel.Keys.Last();
                if(k.Time<=prev.Time)throw new InvalidDataException("Key times must increase on "+channel.Bone+"."+Names[channel.Index]+".");
                double slope=(k.Value-prev.Value)/(k.Time-prev.Time);
                if(double.IsNaN(prev.Out)||(legacy&&channel.Keys.Count==1&&fields[2]=="linear"&&fields[3]=="linear"))prev.Out=slope;
                if(double.IsNaN(k.In))k.In=slope;
            }
            channel.Keys.Add(k);
        }

        static AnimationData Parse(string path,Settings settings,CancellationToken token,out double fps)
        {
            var data=new AnimationData{HasHierarchy=false};
            var seen=new HashSet<(string,int)>();
            Channel channel=null;
            bool version=false,graph=false,inKeys=false,hasStart=false,hasEnd=false,legacy=false,legacyChannel=false;
            int line=0;
            double rotation=1,angleUnit=Math.PI/180;
            fps=30;
            try{
                foreach(string raw in File.ReadLines(path)){
                    if((line++&255)==0)token.ThrowIfCancellationRequested();
                    string text=raw.Trim();
                    if(text=="// toolboxCurveGraph 1")graph=true;
                    int comment=text.IndexOf("//",StringComparison.Ordinal);
                    if(comment>=0)text=text.Substring(0,comment).TrimEnd();
                    if(text.Length==0)continue;
                    if(inKeys&&text[0]=='}'){
                        if(channel!=null&&settings!=null){
                            if(channel.Keys.Count==0)throw new InvalidDataException("Empty key list.");
                            channel.Keys.Last().Out=0;
                        }
                        inKeys=false;channel=null;continue;
                    }
                    if(inKeys&&(settings==null||channel==null))continue;
                    var f=text.TrimEnd(';','{').Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                    if(inKeys){
                        double unit=channel.Index>=6?settings.TranslationScale:channel.Index>=3?rotation:1;
                        AddKey(channel,f,unit,angleUnit,ref legacyChannel);
                        continue;
                    }
                    if(f.Length==0||f[0]=="}")continue;
                    if(f[0]=="keys"){inKeys=true;legacyChannel=legacy&&!graph;continue;}
                    if(f.Length<2)continue;
                    switch(f[0]){
                        case "animVersion":version=true;break;
                        case "mayaVersion":legacy=f[1]=="2025";break;
                        case "timeUnit":
                            if(!Rates.TryGetValue(f[1],out fps)){
                                if(!f[1].EndsWith("fps"))throw new InvalidDataException("Unsupported frame unit: "+f[1]);
                                fps=Number(f[1].Substring(0,f[1].Length-3));
                                if(fps<=0)throw new InvalidDataException("Invalid frame rate.");
                            }
                            break;
                        case "startTime":data.Start=Number(f[1]);hasStart=true;break;
                        case "endTime":data.End=Number(f[1]);hasEnd=true;break;
                        case "angularUnit":
                            if(f[1]!="deg"&&f[1]!="rad")throw new InvalidDataException("Expected degrees or radians.");
                            rotation=f[1]=="rad"?180/Math.PI:1;
                            angleUnit=rotation*Math.PI/180;
                            break;
                        case "linearUnit":
                            if(f[1]!="cm")throw new InvalidDataException("Expected linearUnit cm.");
                            break;
                        case "anim":
                            channel=null;
                            if(f.Length<7)break; // unanimated hierarchy entry
                            int index=Array.IndexOf(Names,f[2]);
                            if(index<0)break;
                            string bone=string.Join(" ",f,3,f.Length-6).Trim('"');
                            if(settings!=null&&(settings.ExcludedBones.Contains(bone)||index<3&&!settings.ExportScale||
                                index>=6&&settings.ExcludedTranslations.Contains(bone)))break;
                            if(!seen.Add((bone,index)))throw new InvalidDataException("Duplicate track: "+bone+"."+f[2]);
                            channel=new Channel{Bone=bone,Index=index};
                            data.Channels.Add(channel);
                            break;
                        case "input":
                            if(channel!=null&&f[1]!="time")throw new InvalidDataException("Only time-based curves are supported.");
                            break;
                        case "weighted":
                            if(channel!=null&&Number(f[1])!=0)throw new InvalidDataException("Bake weighted .anim tangents to linear keys first.");
                            break;
                        case "preInfinity":case "postInfinity":
                            if(channel!=null&&f[1]!="constant")throw new InvalidDataException("Only constant infinity is supported.");
                            break;
                    }
                }
                if(!version||inKeys||!hasStart||!hasEnd||data.End<data.Start||data.End-data.Start>int.MaxValue)
                    throw new InvalidDataException("Invalid or incomplete Maya .anim file.");
                if(data.Channels.Count==0)throw new InvalidDataException("No usable transform channels. Check the bone and scale filters.");
                if(settings!=null&&data.Channels.Any(c=>c.Keys.Count==0))
                    throw new InvalidDataException("Missing keys for a transform channel.");
                return data;
            }catch(InvalidDataException ex){throw new InvalidDataException(Path.GetFileName(path)+" line "+line+": "+ex.Message,ex);}
        }
    }
}
