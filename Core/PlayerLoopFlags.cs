using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BfskaCreator.Core
{
    public static class PlayerLoopFlags
    {
        static readonly Lazy<HashSet<string>> names=new Lazy<HashSet<string>>(()=>ReadNames("TOTK","Totk"));
        static readonly Lazy<HashSet<string>> botwNames=new Lazy<HashSet<string>>(()=>ReadNames("BOTW","Botw"));
        static HashSet<string> ReadNames(string game,string resource)
        {
            var result=new HashSet<string>(StringComparer.Ordinal);
            using(var stream=typeof(PlayerLoopFlags).Assembly.GetManifestResourceStream("BfskaCreator."+resource+"PlayerLoops"))
            {
                if(stream==null)throw new InvalidDataException("The bundled "+game+" loop catalogue is missing.");
                using(var gzip=new GZipStream(stream,CompressionMode.Decompress))
                using(var reader=new StreamReader(gzip,Encoding.UTF8))
                {
                    string name;
                    while((name=reader.ReadLine())!=null)
                        if(name.Length==0||!result.Add(name))throw new InvalidDataException("Invalid "+game+" loop catalogue.");
                }
            }
            if(result.Count==0)throw new InvalidDataException("The "+game+" loop catalogue is empty.");
            return result;
        }
        public static int Count { get { return names.Value.Count; } }
        public static bool Contains(string name) { return name!=null&&names.Value.Contains(name); }
        static HashSet<string> Catalogue(string game)
        {
            if(game=="BOTW")return botwNames.Value;
            if(game=="TOTK")return names.Value;
            throw new ArgumentException("Unknown loop catalogue: "+game);
        }
        public static int CountFor(string game) { return Catalogue(game).Count; }
        public static bool Contains(string name,string game) { return name!=null&&Catalogue(game).Contains(name); }
        public static int Apply(IEnumerable<Clip> clips,bool enabled,string game="TOTK")
        {
            if(!enabled||game==null)return 0;
            int matched=0;
            foreach(var clip in clips)
                if(Contains(clip.Name,game)){clip.Loop=true;matched++;}
            return matched;
        }
    }
}
