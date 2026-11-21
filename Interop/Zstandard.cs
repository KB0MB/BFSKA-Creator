using System;
using System.IO;
using System.Runtime.InteropServices;

namespace BfskaCreator.Interop
{
    internal static class Zstandard
    {
        const string Library="libzstd.dll";
        [StructLayout(LayoutKind.Sequential)]
        struct Buffer { public IntPtr Data; public UIntPtr Size,Position; }
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr ZSTD_createDCtx();
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZSTD_freeDCtx(IntPtr context);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZSTD_DCtx_loadDictionary(IntPtr context,byte[] dictionary,UIntPtr size);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZSTD_DCtx_setParameter(IntPtr context,int parameter,int value);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern UIntPtr ZSTD_decompressStream(IntPtr context,ref Buffer output,ref Buffer input);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern uint ZSTD_isError(UIntPtr code);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr ZSTD_getErrorName(UIntPtr code);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern uint ZSTD_getDictID_fromFrame(byte[] input,UIntPtr size);
        [DllImport(Library,CallingConvention=CallingConvention.Cdecl)] static extern uint ZSTD_getDictID_fromDict(byte[] input,UIntPtr size);

        internal static bool IsFrame(byte[] data)
        {
            return data.Length>=4&&data[0]==0x28&&data[1]==0xb5&&data[2]==0x2f&&data[3]==0xfd;
        }
        internal static uint FrameDictionary(byte[] data) { return ZSTD_getDictID_fromFrame(data,(UIntPtr)data.Length); }
        internal static uint DictionaryId(byte[] data) { return ZSTD_getDictID_fromDict(data,(UIntPtr)data.Length); }
        static void Check(UIntPtr code)
        {
            if(ZSTD_isError(code)!=0)throw new InvalidDataException("Zstandard: "+Marshal.PtrToStringAnsi(ZSTD_getErrorName(code)));
        }
        internal static byte[] Decompress(byte[] data,byte[] dictionary=null,int limit=512*1024*1024)
        {
            var context=ZSTD_createDCtx();
            if(context==IntPtr.Zero)throw new OutOfMemoryException("Could not create a Zstandard decoder.");
            GCHandle inputPin=default(GCHandle),outputPin=default(GCHandle);
            try{
                // Cap the decoder's window as well as the accumulated output.
                Check(ZSTD_DCtx_setParameter(context,100,29)); // ZSTD_d_windowLogMax: 512 MiB
                if(dictionary!=null)Check(ZSTD_DCtx_loadDictionary(context,dictionary,(UIntPtr)dictionary.Length));
                var chunk=new byte[65536];
                inputPin=GCHandle.Alloc(data,GCHandleType.Pinned);outputPin=GCHandle.Alloc(chunk,GCHandleType.Pinned);
                var input=new Buffer{Data=inputPin.AddrOfPinnedObject(),Size=(UIntPtr)data.Length};
                using(var result=new MemoryStream()){
                    while(true){
                        var output=new Buffer{Data=outputPin.AddrOfPinnedObject(),Size=(UIntPtr)chunk.Length};
                        ulong before=input.Position.ToUInt64();
                        var remaining=ZSTD_decompressStream(context,ref output,ref input);Check(remaining);
                        int count=checked((int)output.Position.ToUInt64());
                        if(result.Length+count>limit)throw new InvalidDataException("Decompressed reference exceeds the loading limit.");
                        result.Write(chunk,0,count);
                        if(remaining==UIntPtr.Zero&&input.Position==input.Size)return result.ToArray();
                        if(before==input.Position.ToUInt64()&&count==0)throw new InvalidDataException("Truncated Zstandard reference.");
                    }
                }
            }finally{
                if(inputPin.IsAllocated)inputPin.Free();if(outputPin.IsAllocated)outputPin.Free();ZSTD_freeDCtx(context);
            }
        }
    }
}
