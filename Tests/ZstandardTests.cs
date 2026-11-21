using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using BfskaCreator.Core;
using BfskaCreator.Interop;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Tests
{
    internal static class ZstandardTests
    {
        [DllImport("libzstd.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr ZSTD_createCCtx();
        [DllImport("libzstd.dll",CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZSTD_freeCCtx(IntPtr context);
        [DllImport("libzstd.dll",CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZSTD_CCtx_setParameter(IntPtr context,int parameter,int value);
        [DllImport("libzstd.dll",CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZSTD_CCtx_loadDictionary(IntPtr context,byte[] dictionary,UIntPtr size);
        [DllImport("libzstd.dll",CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZSTD_compress2(IntPtr context,byte[] output,UIntPtr capacity,byte[] input,UIntPtr size);
        [DllImport("libzstd.dll",CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZDICT_trainFromBuffer(byte[] output,UIntPtr capacity,byte[] samples,UIntPtr[] sizes,uint count);
        [DllImport("libzstd.dll",CallingConvention=CallingConvention.Cdecl)] static extern uint ZSTD_isError(UIntPtr result);
        static void Verify(UIntPtr result) { if(ZSTD_isError(result)!=0)throw new Exception("Zstandard fixture generation failed."); }
        internal static byte[] Compress(byte[] input,bool size=true,byte[] dictionary=null)
        {
            var context=ZSTD_createCCtx();if(context==IntPtr.Zero)throw new OutOfMemoryException();
            try{
                Verify(ZSTD_CCtx_setParameter(context,200,size?1:0));
                Verify(ZSTD_CCtx_setParameter(context,201,1)); // Include a checksum in test frames.
                if(dictionary!=null)Verify(ZSTD_CCtx_loadDictionary(context,dictionary,(UIntPtr)dictionary.Length));
                var result=new byte[input.Length+input.Length/100+1024];
                var length=ZSTD_compress2(context,result,(UIntPtr)result.Length,input,(UIntPtr)input.Length);Verify(length);
                Array.Resize(ref result,checked((int)length.ToUInt64()));return result;
            }finally{ZSTD_freeCCtx(context);}
        }
        static byte[] Dictionary()
        {
            var random=new Random(719);var samples=new byte[128*2048];random.NextBytes(samples);
            for(int i=0;i<samples.Length;i++)if(i%32<24)samples[i]=(byte)(32+i%96);
            var output=new byte[4096];var sizes=Enumerable.Repeat((UIntPtr)2048,128).ToArray();
            var length=ZDICT_trainFromBuffer(output,(UIntPtr)output.Length,samples,sizes,(uint)sizes.Length);Verify(length);
            Array.Resize(ref output,(int)length.ToUInt64());return output;
        }
        static byte[] Sarc(byte[] dictionary,bool little)
        {
            var result=new byte[64+dictionary.Length];
            Action<int,uint,int> write=(offset,value,size)=>{for(int i=0;i<size;i++)result[offset+(little?i:size-i-1)]=(byte)(value>>(8*i));};
            Array.Copy(System.Text.Encoding.ASCII.GetBytes("SARC"),result,4);
            write(4,20,2);write(6,0xfeff,2);write(8,(uint)result.Length,4);write(12,64,4);
            Array.Copy(System.Text.Encoding.ASCII.GetBytes("SFAT"),0,result,20,4);write(24,12,2);write(26,1,2);write(44,(uint)dictionary.Length,4);
            Array.Copy(dictionary,0,result,64,dictionary.Length);return result;
        }
        internal static void Run(string directory,Action<bool,string> check)
        {
            var data=new byte[200000];new Random(19).NextBytes(data);
            foreach(bool size in new[]{true,false}){
                var frame=Compress(data,size);
                check(Zstandard.IsFrame(frame)&&Zstandard.Decompress(frame).SequenceEqual(data),"Zstandard streaming roundtrip, content size="+size);
                check(Zstandard.Decompress(frame.Concat(frame).ToArray()).SequenceEqual(data.Concat(data)),"concatenated Zstandard frames");
                bool rejected=false;try{Zstandard.Decompress(frame,null,data.Length-1);}catch(InvalidDataException){rejected=true;}
                check(rejected,"Zstandard output cap enforced");
                rejected=false;try{Zstandard.Decompress(frame.Take(frame.Length-1).ToArray());}catch(InvalidDataException){rejected=true;}
                check(rejected,"truncated Zstandard frame rejected");
                frame[frame.Length-1]^=1;rejected=false;try{Zstandard.Decompress(frame);}catch(InvalidDataException){rejected=true;}
                check(rejected,"Zstandard checksum corruption rejected");
            }
            check(Zstandard.Decompress(Compress(new byte[0])).Length==0,"empty Zstandard frame");
            var dictionary=Dictionary();uint id=Zstandard.DictionaryId(dictionary);
            var dictFrame=Compress(data,true,dictionary);
            check(id!=0&&Zstandard.FrameDictionary(dictFrame)==id&&Zstandard.Decompress(dictFrame,dictionary).SequenceEqual(data),"dictionary-compressed Zstandard frame");
            bool failed=false;try{Zstandard.Decompress(dictFrame);}catch(InvalidDataException){failed=true;}
            check(failed,"missing Zstandard dictionary rejected");
            foreach(bool little in new[]{true,false}){
                var sarc=Sarc(dictionary,little);
                check(ReferenceAssets.DictionaryFromSarc(sarc,id).SequenceEqual(dictionary),"ZsDic archive byte order "+little);
                sarc[8]^=1;failed=false;try{ReferenceAssets.DictionaryFromSarc(sarc,id);}catch(InvalidDataException){failed=true;}
                check(failed,"invalid ZsDic archive size rejected");
            }
            string root=Path.Combine(directory,"zstd-reference");Directory.CreateDirectory(root);
            string raw=ReferenceTests.Create(root,10);var bytes=File.ReadAllBytes(raw);
            string path=raw+".zs";File.WriteAllBytes(path,Compress(bytes));
            var loaded=ReferenceBfres.Load(path);
            check(loaded.Count==2&&loaded.Find("Loop").Loop&&PlayerUserData.Matches(ReferenceBfres.Load(raw).Find("Loop"),loaded.Find("Loop")),"compressed reference preserves loops and all User Data types");
            File.WriteAllBytes(Path.Combine(root,"zs.zsdic"),dictionary);File.WriteAllBytes(path,Compress(bytes,true,dictionary));
            File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddSeconds(2));
            check(ReferenceBfres.Load(path).Count==2,"adjacent dictionary loads compressed BFRES");
            string dump=Path.Combine(root,"dump"),model=Path.Combine(dump,"Model"),pack=Path.Combine(dump,"Pack");Directory.CreateDirectory(model);Directory.CreateDirectory(pack);
            File.WriteAllBytes(Path.Combine(pack,"ZsDic.pack.zs"),Compress(Sarc(dictionary,true)));
            string packed=Path.Combine(model,"test.bfres.zs");File.WriteAllBytes(packed,Compress(bytes,true,dictionary));
            check(ReferenceBfres.Load(packed).Count==2,"dictionary extracted directly from dump archive");
            // A stale global table must not replace genuine inline names or survive a load.
            var previous=StringCache.Strings;StringCache.Strings=new System.Collections.Generic.Dictionary<long,string>{{42,"sentinel"}};
            var isolated=StringCache.Strings;
            try{
                check(ReferenceBfres.Load(raw).Find("Loop")!=null&&object.ReferenceEquals(StringCache.Strings,isolated)&&StringCache.Strings[42]=="sentinel","reference string-cache isolation and restoration");
                string brokenFolder=Path.Combine(root,"missing-strings");Directory.CreateDirectory(brokenFolder);
                string broken=Path.Combine(brokenFolder,"external.bfres");var external=(byte[])bytes.Clone();external[0xee]|=2;File.WriteAllBytes(broken,external);
                failed=false;try{ReferenceBfres.Load(broken);}catch(InvalidDataException){failed=true;}
                check(failed&&object.ReferenceEquals(StringCache.Strings,isolated),"missing external strings report an error and restore the parser cache");
                File.WriteAllBytes(Path.Combine(brokenFolder,"ExternalBinaryString.bfres.mc"),new byte[]{1,2,3});
                failed=false;try{ReferenceBfres.Load(broken);}catch(InvalidDataException){failed=true;}
                check(failed&&object.ReferenceEquals(StringCache.Strings,isolated),"invalid external strings cannot pollute the parser cache");
            }finally{StringCache.Strings=previous;}
        }
    }
}
