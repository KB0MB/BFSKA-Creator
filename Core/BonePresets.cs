using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BfskaCreator.Core
{
    public static class BonePresets
    {
        public static Dictionary<string,List<string>> Read(string path,bool translations)
        {
            if(new FileInfo(path).Length>5*1024*1024)throw new InvalidDataException("Preset settings file is too large.");
            var root=JObject.Parse(File.ReadAllText(path));
            var source=(root[translations?"TranslationPresets":"BonePresets"] ??
                root[translations?"location_ignored_bones_presets":"ignored_bones_presets"]) as JObject;
            if(source==null)throw new InvalidDataException("This JSON file has no "+(translations?"translation":"bone")+" presets.");
            var result=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach(var preset in source.Properties()){
                if(string.IsNullOrWhiteSpace(preset.Name)||!(preset.Value is JArray values)||values.Any(v=>v.Type!=JTokenType.String))
                    throw new InvalidDataException("Invalid preset: "+preset.Name);
                result[preset.Name]=values.Values<string>().Where(n=>!string.IsNullOrWhiteSpace(n))
                    .Select(n=>n.Substring(n.LastIndexOf('|')+1)).Distinct(StringComparer.Ordinal).ToList();
            }
            return result;
        }
    }
}
