using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace BfskaCreator.Core
{
    public sealed class Settings
    {
        public string OutputDirectory = "";
        public string ReferencePath = "";
        public int Version = 10;
        public bool Clean = true;
        public bool SkeletonAware = true;
        public bool DeduplicateTotkFrames = true;
        public bool ExportScale;
        public bool Reverse;
        public bool Loop;
        internal bool KeepManualLoop;
        public bool AutoSetLoopFlags;
        [JsonIgnore]
        public string LoopFlagGame { get { return Version==4||Version==5?"BOTW":Version==10?"TOTK":null; } }
        public bool AutoAssignUserData;
        public double RotationTolerance = .003;
        public double TranslationTolerance = .0001;
        public double ScaleTolerance = .00001;
        public double TranslationScale = 1;
        public HashSet<string> ExcludedBones = new HashSet<string>(StringComparer.Ordinal);
        public HashSet<string> ExcludedTranslations = new HashSet<string>(StringComparer.Ordinal);
        public Dictionary<string,List<string>> BonePresets = new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string,List<string>> TranslationPresets = new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
        public uint FullVersion { get { return Version==4?0x04050003u:Version==5?0x00050003u:(uint)Version<<16; } }
        static string PathName { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BfskaCreator","settings.json"); } }
        public Settings Copy() { return JsonConvert.DeserializeObject<Settings>(JsonConvert.SerializeObject(this)); }
        public static Settings Load()
        {
            try { return File.Exists(PathName) ? JsonConvert.DeserializeObject<Settings>(File.ReadAllText(PathName)) ?? new Settings() : new Settings(); }
            catch { return new Settings(); }
        }
        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            string temp=PathName+".tmp";
            File.WriteAllText(temp,JsonConvert.SerializeObject(this,Formatting.Indented));
            if(File.Exists(PathName)) File.Replace(temp,PathName,null); else File.Move(temp,PathName);
        }
        public void Validate()
        {
            foreach(double value in new[]{RotationTolerance,TranslationTolerance,ScaleTolerance,TranslationScale})
                if(double.IsNaN(value)||double.IsInfinity(value)||value<=0) throw new InvalidDataException("Tolerances and translation scale must be positive finite numbers.");
            if(Version!=4 && Version!=5 && Version!=8 && Version!=9 && Version!=10) throw new InvalidDataException("Unsupported profile. Choose BOTW Wii U, BOTW Switch, Switch v8/v9 or TOTK.");
            if(ExcludedBones==null) ExcludedBones=new HashSet<string>();
            if(ExcludedTranslations==null) ExcludedTranslations=new HashSet<string>();
            BonePresets=new Dictionary<string,List<string>>(BonePresets??new Dictionary<string,List<string>>(),StringComparer.OrdinalIgnoreCase);
            TranslationPresets=new Dictionary<string,List<string>>(TranslationPresets??new Dictionary<string,List<string>>(),StringComparer.OrdinalIgnoreCase);
        }
    }
}
