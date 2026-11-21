using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Toolbox.Library;
using FirstPlugin;
using N = Syroot.NintenTools.NSW.Bfres;

// Standalone extraction/verification utility; no Toolbox dependency in Creator.
class ExtractBotwUserData
{
    static string toolbox;
    [STAThread] static int Main(string[] args)
    {
        if(args.Length<3)throw new ArgumentException("toolboxDirectory TitleBG.pack outputDirectory [creatorExeToVerify]");
        toolbox=Path.GetFullPath(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve+=(s,e)=>{
            string name=new AssemblyName(e.Name).Name+".dll";
            foreach(string dir in new[]{toolbox,Path.Combine(toolbox,"Lib")})
                if(File.Exists(Path.Combine(dir,name)))return Assembly.LoadFrom(Path.Combine(dir,name));
            return null;
        };
        try{Run(args);return 0;}catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
    static JArray Fields(N.SkeletalAnim animation)
    {
        var fields=new JArray();
        foreach(var value in animation.UserDatas){
            object data;
            switch(value.Type.ToString()){
                case "Int32": data=value.GetValueInt32Array();break;
                case "Single": data=value.GetValueSingleArray();break;
                case "String":case "WString": data=value.GetValueStringArray();break;
                case "Byte": data=value.GetValueByteArray().Select(b=>(int)b).ToArray();break;
                default:throw new InvalidDataException("Unknown user data type "+value.Type);
            }
            fields.Add(new JObject{{"Name",value.Name},{"Type",value.Type.ToString()},{"Values",JArray.FromObject(data)}});
        }
        return fields;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run(string[] args)
    {
        Runtime.ExecutableDir=toolbox;
        var sarc=new SARC{IFileInfo=new IFileInfo(),FileName=Path.GetFileName(args[1])};
        using(var stream=File.OpenRead(args[1]))sarc.Load(stream);
        foreach(var entry in sarc.Files.Where(f=>f.FileName.IndexOf("Player",StringComparison.OrdinalIgnoreCase)>=0))
            Console.WriteLine("Player entry: "+entry.FileName);
        var candidates=sarc.Files.Where(f=>Path.GetFileName(f.FileName)=="Player_Animation.sbfres").ToList();
        if(candidates.Count!=1)throw new InvalidDataException("Expected one Player_Animation.sbfres entry.");
        var selected=candidates[0];
        N.ResFile file;
        using(var stream=new MemoryStream(selected.FileData))
        using(var raw=new Yaz0().Decompress(stream))file=new N.ResFile(raw);
        var loopNames=file.SkeletalAnims.Where(a=>a.Loop).Select(a=>a.Name).OrderBy(n=>n,StringComparer.Ordinal).ToArray();
        if(file.SkeletalAnims.Select(a=>a.Name).Distinct(StringComparer.Ordinal).Count()!=file.SkeletalAnims.Count)
            throw new InvalidDataException("Duplicate animation names in BOTW pack.");
        Directory.CreateDirectory(args[2]);
        byte[] loopText=Encoding.UTF8.GetBytes(string.Join("\n",loopNames)+"\n");
        string loopPath=Path.Combine(args[2],"BotwPlayerLoops.txt.gz");
        using(var stream=File.Create(loopPath))
        using(var gzip=new GZipStream(stream,CompressionLevel.Optimal))gzip.Write(loopText,0,loopText.Length);
        using(var stream=File.OpenRead(loopPath))
        using(var gzip=new GZipStream(stream,CompressionMode.Decompress))
        using(var reader=new StreamReader(gzip))
            if(reader.ReadToEnd()!=Encoding.UTF8.GetString(loopText))throw new InvalidDataException("Loop catalogue round trip failed.");
        var catalogue=new JObject();
        foreach(var animation in file.SkeletalAnims.OrderBy(a=>a.Name,StringComparer.Ordinal))
            if(animation.UserDatas.Count>0)catalogue.Add(animation.Name,Fields(animation));
        Directory.CreateDirectory(args[2]);
        var json=Encoding.UTF8.GetBytes(catalogue.ToString(Formatting.None));
        string path=Path.Combine(args[2],"BotwPlayerUserData.json.gz");
        using(var stream=File.Create(path))
        using(var gzip=new GZipStream(stream,CompressionLevel.Optimal))gzip.Write(json,0,json.Length);
        using(var stream=File.OpenRead(path))
        using(var gzip=new GZipStream(stream,CompressionMode.Decompress))
        using(var reader=new StreamReader(gzip))
            if(!JToken.DeepEquals(JObject.Parse(reader.ReadToEnd()),catalogue))throw new InvalidDataException("Catalogue round trip failed.");
        string sha;
        using(var hash=SHA256.Create())
        using(var stream=File.OpenRead(args[1]))sha=BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        File.WriteAllText(Path.Combine(args[2],"BotwPlayerLoops.source.json"),JsonConvert.SerializeObject(new{
            Source="BOTW Switch Pack/TitleBG.pack",Entry=selected.FileName,Sha256=sha,
            TotalAnimations=file.SkeletalAnims.Count,LoopingAnimations=loopNames.Length,
            Format="UTF-8 animation names, one per LF-delimited line, ordinal sorted, gzip compressed"
        },Formatting.Indented));
        Console.WriteLine(loopNames.Length+" looping animations; "+new FileInfo(loopPath).Length+" bytes.");
        File.WriteAllText(Path.Combine(args[2],"BotwPlayerUserData.source.json"),JsonConvert.SerializeObject(new{
            Source="BOTW Switch Pack/TitleBG.pack",Entry=selected.FileName,Sha256=sha,
            TotalAnimations=file.SkeletalAnims.Count,AnimationsWithUserData=catalogue.Count,
            Format="gzip compressed JSON: animation name -> ordered typed User Data fields"
        },Formatting.Indented));
        Console.WriteLine(file.SkeletalAnims.Count+" animations; "+catalogue.Count+" with User Data; "+new FileInfo(path).Length+" bytes.");
        Console.WriteLine("User Data kinds: "+string.Join(", ",file.SkeletalAnims.SelectMany(a=>a.UserDatas).Select(v=>v.Type.ToString()).Distinct()));
        Console.WriteLine(catalogue.Properties().First().ToString());
        if(args.Length>3){
            var loops=Assembly.LoadFrom(Path.GetFullPath(args[3])).GetType("BfskaCreator.Core.PlayerLoopFlags",true);
            var contains=loops.GetMethod("Contains",new[]{typeof(string),typeof(string)});
            foreach(var original in file.SkeletalAnims)
                if((bool)contains.Invoke(null,new object[]{original.Name,"BOTW"})!=original.Loop)
                    throw new InvalidDataException("Loop flag mismatch: "+original.Name);
            if((int)loops.GetMethod("CountFor").Invoke(null,new object[]{"BOTW"})!=loopNames.Length)
                throw new InvalidDataException("Unexpected BOTW loop names.");
            Console.WriteLine("PASS: all "+file.SkeletalAnims.Count+" BOTW loop flags match the bundled catalogue.");
            var type=Assembly.LoadFrom(Path.GetFullPath(args[3])).GetType("BfskaCreator.Core.PlayerUserData",true);
            var create=type.GetMethod("Apply");
            foreach(var original in file.SkeletalAnims){
                var fresh=new N.SkeletalAnim{Name=original.Name};
                create.Invoke(null,new object[]{fresh,true});
                if(!JToken.DeepEquals(Fields(original),Fields(fresh)))throw new InvalidDataException("User Data mismatch: "+original.Name);
            }
            Console.WriteLine("PASS: every typed User Data field matches all "+file.SkeletalAnims.Count+" vanilla animations.");
        }
    }
}
