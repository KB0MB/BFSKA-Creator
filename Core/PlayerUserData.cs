using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Core
{
    public static class PlayerUserData
    {
        static readonly Lazy<Dictionary<string,List<UserData>>> catalogue=
            new Lazy<Dictionary<string,List<UserData>>>(Read);
        static Dictionary<string,List<UserData>> Read()
        {
            JObject json;
            using(var stream=typeof(PlayerUserData).Assembly.GetManifestResourceStream("BfskaCreator.BotwPlayerUserData"))
            {
                if(stream==null)throw new InvalidDataException("The bundled BOTW User Data catalogue is missing.");
                using(var gzip=new GZipStream(stream,CompressionMode.Decompress))
                using(var reader=new StreamReader(gzip))json=JObject.Parse(reader.ReadToEnd());
            }
            var result=new Dictionary<string,List<UserData>>(StringComparer.Ordinal);
            foreach(var animation in json.Properties())
            {
                var fields=new List<UserData>();
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in (JArray)animation.Value)
                {
                    var value=new UserData{Name=(string)field["Name"]};
                    if(string.IsNullOrEmpty(value.Name)||!seen.Add(value.Name))throw new InvalidDataException("Invalid User Data field.");
                    var values=(JArray)field["Values"];
                    switch((string)field["Type"])
                    {
                        case "Int32": value.SetValue(values.ToObject<int[]>());break;
                        case "Single": value.SetValue(values.ToObject<float[]>());break;
                        case "String": value.SetValue(values.ToObject<string[]>(),false);break;
                        case "WString": value.SetValue(values.ToObject<string[]>(),true);break;
                        case "Byte": value.SetValue(values.ToObject<byte[]>());break;
                        default:throw new InvalidDataException("Unknown BOTW User Data type.");
                    }
                    fields.Add(value);
                }
                result.Add(animation.Name,fields);
            }
            return result;
        }
        public static int Count { get { return catalogue.Value.Count; } }
        public static IEnumerable<string> Names { get { return catalogue.Value.Keys; } }
        public static void Apply(SkeletalAnim animation,bool enabled)
        {
            if(!enabled)return;
            List<UserData> fields;
            if(!catalogue.Value.TryGetValue(animation.Name,out fields))return;
            CopyFields(animation,fields);
        }
        internal static void CopyFrom(SkeletalAnim animation,SkeletalAnim reference)
        {
            animation.UserDatas.Clear();animation.UserDataDict.Clear();
            if(reference!=null)CopyFields(animation,reference.UserDatas);
        }
        static void CopyFields(SkeletalAnim animation,IEnumerable<UserData> fields)
        {
            // Build fresh arrays for each export; never share mutable values with the catalogue.
            foreach(var field in fields)
            {
                var copy=new UserData{Name=field.Name};
                switch(field.Type)
                {
                    case UserDataType.Int32:copy.SetValue((int[])field.GetValueInt32Array().Clone());break;
                    case UserDataType.Single:copy.SetValue((float[])field.GetValueSingleArray().Clone());break;
                    case UserDataType.String:case UserDataType.WString:
                        copy.SetValue((string[])field.GetValueStringArray().Clone(),field.Type==UserDataType.WString);break;
                    case UserDataType.Byte:copy.SetValue((byte[])field.GetValueByteArray().Clone());break;
                    default:throw new InvalidDataException("Unknown User Data type.");
                }
                int index=-1;
                for(int i=0;i<animation.UserDatas.Count;i++)
                    if(animation.UserDatas[i].Name==copy.Name){index=i;break;}
                if(index<0)animation.UserDatas.Add(copy);else animation.UserDatas[index]=copy;
            }
            animation.UserDataDict.Clear();
            foreach(var field in animation.UserDatas)animation.UserDataDict.Add(field.Name);
        }
        public static bool Matches(SkeletalAnim expected,SkeletalAnim actual)
        {
            if(expected.UserDatas.Count!=actual.UserDatas.Count||actual.UserDataDict.Count!=actual.UserDatas.Count)return false;
            for(int i=0;i<expected.UserDatas.Count;i++)
            {
                var a=expected.UserDatas[i];var b=actual.UserDatas[i];
                if(a.Name!=b.Name||a.Type!=b.Type||actual.UserDataDict.GetKey(i)!=b.Name)return false;
                switch(a.Type)
                {
                    case UserDataType.Int32:if(!a.GetValueInt32Array().SequenceEqual(b.GetValueInt32Array()))return false;break;
                    case UserDataType.Single:if(!a.GetValueSingleArray().SequenceEqual(b.GetValueSingleArray()))return false;break;
                    case UserDataType.String:case UserDataType.WString:if(!a.GetValueStringArray().SequenceEqual(b.GetValueStringArray()))return false;break;
                    case UserDataType.Byte:if(!a.GetValueByteArray().SequenceEqual(b.GetValueByteArray()))return false;break;
                    default:return false;
                }
            }
            return true;
        }
    }
}
