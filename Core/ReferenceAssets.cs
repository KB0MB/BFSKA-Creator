using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BfskaCreator.Interop;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Core
{
    internal static class ReferenceAssets
    {
        internal static IEnumerable<string> Directories(string reference)
        {
            for(var directory=new DirectoryInfo(Path.GetDirectoryName(reference));directory!=null;directory=directory.Parent)
                yield return directory.FullName;
        }
        internal static byte[] Read(string path,int limit=512*1024*1024)
        {
            if(new FileInfo(path).Length>limit)throw new InvalidDataException("Reference resource exceeds the loading limit: "+path);
            return File.ReadAllBytes(path);
        }
        internal static byte[] Decode(byte[] data,string path)
        {
            if(!Zstandard.IsFrame(data))return data;
            uint id=Zstandard.FrameDictionary(data);
            return Zstandard.Decompress(data,id==0?null:FindDictionary(path,id));
        }
        internal static string FindStrings(string reference)
        {
            foreach(string directory in Directories(reference))
                foreach(string relative in new[]{"ExternalBinaryString.bfres","ExternalBinaryString.bfres.mc",Path.Combine("Shader","ExternalBinaryString.bfres.mc")}){
                    string path=Path.Combine(directory,relative);if(File.Exists(path))return path;
                }
            throw new InvalidDataException("This reference uses TOTK's external string table. Select it from the game dump (with Shader/ExternalBinaryString.bfres.mc), or place ExternalBinaryString.bfres.mc beside the reference.");
        }
        internal static void LoadStrings(string path)
        {
            var bytes=Read(path);
            if(bytes.Length>=12&&Encoding.ASCII.GetString(bytes,0,4)=="MCPK"){
                if(BitConverter.ToUInt32(bytes,4)!=0x101)throw new InvalidDataException("Unsupported external string-table compression version.");
                uint flags=BitConverter.ToUInt32(bytes,8);
                long size=(long)(flags>>5)<<(int)(flags&15);
                if(size<=0||size>512*1024*1024)throw new InvalidDataException("Invalid external string-table size.");
                // The string-table MCPK contains one magicless Zstandard frame,
                // not mesh buffers. Restore its frame signature for the decoder.
                var frame=new byte[bytes.Length-8];frame[0]=0x28;frame[1]=0xb5;frame[2]=0x2f;frame[3]=0xfd;
                Array.Copy(bytes,12,frame,4,bytes.Length-12);
                bytes=Zstandard.Decompress(frame,null,(int)size);
                if(bytes.Length!=size)throw new InvalidDataException("External string-table size mismatch.");
            }
            if(bytes.Length<=0xee||Encoding.ASCII.GetString(bytes,0,4)!="FRES"||bytes[10]!=10||(bytes[0xee]&4)==0)
                throw new InvalidDataException("Invalid external BFRES string table.");
            using(var stream=new MemoryStream(bytes,false))new ResFile(stream);
            if(StringCache.Strings.Count==0)throw new InvalidDataException("The external BFRES string table is empty.");
        }
        static byte[] FindDictionary(string reference,uint id)
        {
            foreach(string directory in Directories(reference)){
                foreach(string relative in new[]{"zs.zsdic",Path.Combine("ZstdDictionaries","zs.zsdic")}){
                    string path=Path.Combine(directory,relative);
                    if(File.Exists(path)){var data=Read(path,16*1024*1024);if(Zstandard.DictionaryId(data)==id)return data;}
                }
                string pack=Path.Combine(directory,"Pack","ZsDic.pack.zs");
                if(File.Exists(pack)){
                    var compressed=Read(pack,64*1024*1024);
                    if(Zstandard.IsFrame(compressed)&&Zstandard.FrameDictionary(compressed)==0){
                        var data=DictionaryFromSarc(Zstandard.Decompress(compressed,null,64*1024*1024),id);
                        if(data!=null)return data;
                    }
                }
            }
            // Optional compatibility with existing Toolbox dictionaries; no Toolbox runtime is required.
            string cached=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SwitchToolbox","TOTK","ZstdDictionaries","zs.zsdic");
            if(File.Exists(cached)){var data=Read(cached,16*1024*1024);if(Zstandard.DictionaryId(data)==id)return data;}
            throw new InvalidDataException("This .zs file requires Zstandard dictionary "+id+". Select it from the game dump (with Pack/ZsDic.pack.zs), or place the matching zs.zsdic beside the reference BFRES.");
        }
        internal static byte[] DictionaryFromSarc(byte[] data,uint id)
        {
            if(data.Length<0x20||Encoding.ASCII.GetString(data,0,4)!="SARC")throw new InvalidDataException("Invalid ZsDic SARC archive.");
            bool little=data[6]==0xff&&data[7]==0xfe;
            if(!little&&!(data[6]==0xfe&&data[7]==0xff))throw new InvalidDataException("Invalid SARC byte order.");
            Func<int,int,uint> number=(offset,size)=>{
                if(offset<0||offset>data.Length-size)throw new InvalidDataException("Truncated ZsDic archive.");
                uint value=0;for(int i=0;i<size;i++)value=(value<<8)|data[offset+(little?size-1-i:i)];return value;
            };
            int header=checked((int)number(4,2));uint dataStart=number(12,4),fileSize=number(8,4);
            if(fileSize!=data.Length||dataStart>fileSize||header<0x14||header>data.Length-12||Encoding.ASCII.GetString(data,header,4)!="SFAT")
                throw new InvalidDataException("Invalid ZsDic archive layout.");
            int fatSize=(int)number(header+4,2),count=(int)number(header+6,2);
            long entries=(long)header+fatSize;
            if(fatSize<12||entries+count*16L>dataStart)throw new InvalidDataException("Invalid ZsDic file table.");
            for(int i=0;i<count;i++){
                int entry=checked((int)(entries+i*16L));uint start=number(entry+8,4),end=number(entry+12,4);
                if(end<start||(long)dataStart+end>data.Length)throw new InvalidDataException("Invalid ZsDic file range.");
                if(end-start>16*1024*1024)continue;
                var dictionary=new byte[end-start];Array.Copy(data,(long)dataStart+start,dictionary,0,dictionary.Length);
                if(Zstandard.DictionaryId(dictionary)==id)return dictionary;
            }
            return null;
        }
    }
}
