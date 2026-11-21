using System;
using System.Reflection;
using System.Text;
using N=Syroot.NintenTools.NSW.Bfres;
using U=Syroot.NintenTools.Bfres;

namespace BfskaCreator.Core
{
    // The fitted graph uses the shared GX2/NVN animation fields. This adapter
    // feeds the native big-endian writer without Toolbox's platform converter.
    internal static class WiiUAnimation
    {
        internal const uint Version=0x04050003;
        internal static U.ResFile Context()
        {
            var file=new U.ResFile{VersionMajor=4,VersionMajor2=5,VersionMinor=0,VersionMinor2=3};
            typeof(U.ResFile).GetProperty("Version",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(file,Version);
            return file;
        }
        internal static U.SkeletalAnim FromGraph(N.SkeletalAnim source)
        {
            var result=new U.SkeletalAnim{Name=source.Name,Path=source.Path,FrameCount=source.FrameCount,
                FlagsScale=ScaleToWiiU(source.FlagsScale),FlagsRotate=source.FlagsRotate==N.SkeletalAnimFlagsRotate.EulerXYZ?U.SkeletalAnimFlagsRotate.EulerXYZ:U.SkeletalAnimFlagsRotate.Quaternion,
                Loop=source.Loop,Baked=source.Baked,BakedSize=source.BakedSize,BindIndices=source.BindIndices==null?new ushort[0]:(ushort[])source.BindIndices.Clone()};
            foreach(var bone in source.BoneAnims){
                var output=new U.BoneAnim{Name=bone.Name,FlagsBase=(U.BoneAnimFlagsBase)bone.FlagsBase,
                    FlagsCurve=(U.BoneAnimFlagsCurve)bone.FlagsCurve,FlagsTransform=(U.BoneAnimFlagsTransform)bone.FlagsTransform,
                    BeginRotate=bone.BeginRotate,BeginTranslate=bone.BeginTranslate,BeginBaseTranslate=bone.BeginBaseTranslate,
                    BaseData=new U.BoneAnimData{Scale=bone.BaseData.Scale,Rotate=bone.BaseData.Rotate,Translate=bone.BaseData.Translate,Flags=bone.BaseData.Flags}};
                foreach(var curve in bone.Curves)output.Curves.Add(new U.AnimCurve{
                    AnimDataOffset=curve.AnimDataOffset,CurveType=(U.AnimCurveType)curve.CurveType,
                    FrameType=(U.AnimCurveFrameType)curve.FrameType,KeyType=(U.AnimCurveKeyType)curve.KeyType,
                    StartFrame=curve.StartFrame,EndFrame=curve.EndFrame,Scale=curve.Scale,Offset=(float)curve.Offset,Delta=curve.Delta,
                    Frames=(float[])curve.Frames.Clone(),Keys=(float[,])curve.Keys.Clone(),KeyStepBoolData=curve.KeyStepBoolData==null?null:(bool[])curve.KeyStepBoolData.Clone()});
                result.BoneAnims.Add(output);
            }
            foreach(var field in source.UserDatas){
                var output=field.Type==N.UserDataType.WString?new WideUserData():new U.UserData();output.Name=field.Name;
                switch(field.Type){
                    case N.UserDataType.Int32:output.SetValue((int[])field.GetValueInt32Array().Clone());break;
                    case N.UserDataType.Single:output.SetValue((float[])field.GetValueSingleArray().Clone());break;
                    case N.UserDataType.Byte:output.SetValue((byte[])field.GetValueByteArray().Clone());break;
                    case N.UserDataType.String:case N.UserDataType.WString:output.SetValue((string[])field.GetValueStringArray().Clone(),field.Type==N.UserDataType.WString);break;
                    default:throw new NotSupportedException("Unsupported Wii U User Data type: "+field.Type);
                }
                result.UserData.Add(output.Name,output);
            }
            return result;
        }
        internal static N.SkeletalAnim ToGraph(U.SkeletalAnim source,bool metadataOnly=false)
        {
            var result=new N.SkeletalAnim{Name=source.Name,Path=source.Path,FrameCount=source.FrameCount,
                FlagsScale=ScaleFromWiiU(source.FlagsScale),FlagsRotate=source.FlagsRotate==U.SkeletalAnimFlagsRotate.EulerXYZ?N.SkeletalAnimFlagsRotate.EulerXYZ:N.SkeletalAnimFlagsRotate.Quaternion,
                Loop=source.Loop,Baked=source.Baked,BakedSize=source.BakedSize,BindIndices=source.BindIndices==null?new ushort[0]:(ushort[])source.BindIndices.Clone()};
            foreach(var bone in source.BoneAnims){
                var output=new N.BoneAnim{Name=bone.Name,FlagsBase=(N.BoneAnimFlagsBase)bone.FlagsBase,
                    FlagsCurve=(N.BoneAnimFlagsCurve)bone.FlagsCurve,FlagsTransform=(N.BoneAnimFlagsTransform)bone.FlagsTransform,
                    BeginRotate=bone.BeginRotate,BeginTranslate=bone.BeginTranslate,BeginBaseTranslate=bone.BeginBaseTranslate,
                    BaseData=new N.BoneAnimData{Scale=bone.BaseData.Scale,Rotate=bone.BaseData.Rotate,Translate=bone.BaseData.Translate,Flags=bone.BaseData.Flags}};
                if(!metadataOnly)foreach(var curve in bone.Curves)output.Curves.Add(new N.AnimCurve{
                    AnimDataOffset=curve.AnimDataOffset,CurveType=(N.AnimCurveType)curve.CurveType,
                    FrameType=(N.AnimCurveFrameType)curve.FrameType,KeyType=(N.AnimCurveKeyType)curve.KeyType,
                    StartFrame=curve.StartFrame,EndFrame=curve.EndFrame,Scale=curve.Scale,Offset=(float)curve.Offset,Delta=curve.Delta,
                    Frames=(float[])curve.Frames.Clone(),Keys=(float[,])curve.Keys.Clone(),KeyStepBoolData=curve.KeyStepBoolData==null?null:(bool[])curve.KeyStepBoolData.Clone()});
                result.BoneAnims.Add(output);
            }
            foreach(var pair in source.UserData){
                var field=pair.Value;var output=new N.UserData{Name=field.Name};
                switch(field.Type){
                    case U.UserDataType.Int32:output.SetValue((int[])field.GetValueInt32Array().Clone());break;
                    case U.UserDataType.Single:output.SetValue((float[])field.GetValueSingleArray().Clone());break;
                    case U.UserDataType.Byte:output.SetValue((byte[])field.GetValueByteArray().Clone());break;
                    case U.UserDataType.String:case U.UserDataType.WString:output.SetValue((string[])field.GetValueStringArray().Clone(),field.Type==U.UserDataType.WString);break;
                    default:throw new NotSupportedException("Unsupported Wii U User Data type: "+field.Type);
                }
                result.UserDatas.Add(output);result.UserDataDict.Add(output.Name);
            }
            return result;
        }
        static U.SkeletalAnimFlagsScale ScaleToWiiU(N.SkeletalAnimFlagsScale scale)
        {
            switch(scale){case N.SkeletalAnimFlagsScale.Maya:return U.SkeletalAnimFlagsScale.Maya;case N.SkeletalAnimFlagsScale.Standard:return U.SkeletalAnimFlagsScale.Standard;
                case N.SkeletalAnimFlagsScale.Softimage:return U.SkeletalAnimFlagsScale.Softimage;default:return U.SkeletalAnimFlagsScale.None;}
        }
        static N.SkeletalAnimFlagsScale ScaleFromWiiU(U.SkeletalAnimFlagsScale scale)
        {
            switch(scale){case U.SkeletalAnimFlagsScale.Maya:return N.SkeletalAnimFlagsScale.Maya;case U.SkeletalAnimFlagsScale.Standard:return N.SkeletalAnimFlagsScale.Standard;
                case U.SkeletalAnimFlagsScale.Softimage:return N.SkeletalAnimFlagsScale.Softimage;default:return N.SkeletalAnimFlagsScale.None;}
        }

        // The legacy writer emits UTF-16LE and pools strings by text alone,
        // even when the same text is also used by a UTF-8 field. Keep wide
        // strings with their typed record and write native big-endian offsets.
        sealed class WideUserData:U.UserData,U.Core.IResData
        {
            static readonly MethodInfo saveName=typeof(U.Core.ResFileSaver).GetMethod("SaveString",BindingFlags.Instance|BindingFlags.NonPublic);
            void U.Core.IResData.Save(U.Core.ResFileSaver saver)
            {
                var values=GetValueStringArray();
                if(values.Length>ushort.MaxValue)throw new InvalidOperationException("Too many Wii U User Data strings.");
                saveName.Invoke(saver,new object[]{Name,null});
                saver.Write((ushort)values.Length);saver.Write((byte)U.UserDataType.WString);saver.Write((byte)0);
                long offsets=saver.Position;
                foreach(var value in values)saver.Write(0);
                for(int i=0;i<values.Length;i++){
                    if(values[i]==null)continue;
                    saver.Align(4);saver.Write(values[i].Length);long target=saver.Position;
                    saver.Write(Encoding.BigEndianUnicode.GetBytes(values[i]));saver.Write((ushort)0);saver.Align(4);
                    long end=saver.Position,slot=offsets+4*i;
                    saver.Position=slot;saver.Write(checked((int)(target-slot)));saver.Position=end;
                }
            }
            void U.Core.IResData.Load(U.Core.ResFileLoader loader)
            {
                var value=new U.UserData();((U.Core.IResData)value).Load(loader);
                Name=value.Name;SetValue(value.GetValueStringArray(),true);
            }
        }
    }
}
