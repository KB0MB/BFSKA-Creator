using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Toolbox.Library;
using FirstPlugin;
using N = Syroot.NintenTools.NSW.Bfres;

// Standalone developer utility, not compiled into the application.
class ExtractPlayerLoops
{
    static string toolbox;
    [STAThread] static int Main(string[] args)
    {
        if(args.Length!=4&&args.Length!=5)throw new ArgumentException("toolboxDirectory romfsDirectory dictionaryPath outputDirectory [creatorExeToVerify]");
        toolbox=Path.GetFullPath(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            string name=new AssemblyName(e.Name).Name+".dll";
            foreach(string dir in new[]{toolbox,Path.Combine(toolbox,"Lib")})
                if(File.Exists(Path.Combine(dir,name)))return Assembly.LoadFrom(Path.Combine(dir,name));
            return null;
        };
        try{Run(args);return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run(string[] args)
    {
        Runtime.ExecutableDir=toolbox;
        Runtime.TotkGamePath=Path.GetFullPath(args[1]);
        string strings=Path.Combine(Runtime.TotkGamePath,"Shader","ExternalBinaryString.bfres.mc");
        if(!File.Exists(strings))throw new FileNotFoundException("External string table is required.",strings);
        typeof(BFRES).Assembly.GetType("FirstPlugin.MeshCodec").GetMethod("Prepare").Invoke(null,null);
        var flags=new Dictionary<string,bool>(StringComparer.Ordinal);
        var sources=new List<object>();
        int total=0,duplicates=0;
        foreach(string fileName in new[]{"Player_Animation.anim.bfres.zs","Player_Demo_Animation.anim.bfres.zs"}){
            byte[] source=File.ReadAllBytes(Path.Combine(Runtime.TotkGamePath,"Model",fileName));
            byte[] raw=Zstb.SDecompress(source,File.ReadAllBytes(args[2]));
            N.ResFile file;
            using(var stream=new MemoryStream(raw))file=new N.ResFile(stream);
            foreach(var animation in file.SkeletalAnims){
                bool existing;
                if(flags.TryGetValue(animation.Name,out existing)){
                    if(existing!=animation.Loop)throw new InvalidDataException("Conflicting loop flags: "+animation.Name);
                    duplicates++;
                }else flags.Add(animation.Name,animation.Loop);
            }
            total+=file.SkeletalAnims.Count;
            string sha;
            using(var hash=SHA256.Create())sha=BitConverter.ToString(hash.ComputeHash(source)).Replace("-","").ToLowerInvariant();
            sources.Add(new{Source="TOTK romfs/Model/"+fileName,Sha256=sha,TotalAnimations=file.SkeletalAnims.Count,LoopingAnimations=file.SkeletalAnims.Count(a=>a.Loop)});
            Console.WriteLine(fileName+": "+file.SkeletalAnims.Count+" animations, "+file.SkeletalAnims.Count(a=>a.Loop)+" looped.");
        }
        var names=flags.Where(a=>a.Value).Select(a=>a.Key).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
        if(names.Length==0||names.Any(string.IsNullOrWhiteSpace)||names.Distinct(StringComparer.Ordinal).Count()!=names.Length)
            throw new InvalidDataException("Invalid or duplicate loop names.");
        byte[] text=Encoding.UTF8.GetBytes(string.Join("\n",names)+"\n");
        Directory.CreateDirectory(args[3]);
        string output=Path.Combine(args[3],"TotkPlayerLoops.txt.gz");
        using(var stream=File.Create(output))
        using(var gzip=new GZipStream(stream,CompressionLevel.Optimal))gzip.Write(text,0,text.Length);
        using(var stream=File.OpenRead(output))
        using(var gzip=new GZipStream(stream,CompressionMode.Decompress))
        using(var reader=new StreamReader(gzip))
            if(reader.ReadToEnd()!=Encoding.UTF8.GetString(text))throw new InvalidDataException("Catalogue round trip failed.");
        File.WriteAllText(Path.Combine(args[3],"TotkPlayerLoops.source.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new {
            Sources=sources,TotalAnimations=total,UniqueAnimations=flags.Count,DuplicateNames=duplicates,LoopingAnimations=names.Length,
            Format="UTF-8 animation names, one per LF-delimited line, ordinal sorted, gzip compressed"
        },Newtonsoft.Json.Formatting.Indented));
        Console.WriteLine(total+" animations; "+names.Length+" unique looped; "+new FileInfo(output).Length+" bytes.");
        Console.WriteLine("First loop: "+names.First()+"; last loop: "+names.Last());
        if(args.Length==5){
            var type=Assembly.LoadFrom(Path.GetFullPath(args[4])).GetType("BfskaCreator.Core.PlayerLoopFlags",true);
            var contains=type.GetMethod("Contains",new[]{typeof(string)});
            foreach(var animation in flags)
                if((bool)contains.Invoke(null,new object[]{animation.Key})!=animation.Value)
                    throw new InvalidDataException("Bundled flag differs from vanilla: "+animation.Key);
            if((int)type.GetProperty("Count").GetValue(null,null)!=names.Length)throw new InvalidDataException("Unexpected extra names.");
            Console.WriteLine("PASS: every bundled flag matches all "+total+" vanilla animation headers.");
        }
    }
}
