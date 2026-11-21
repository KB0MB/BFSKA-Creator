using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Core
{
    internal static class CurveEncoding
    {
        internal static long PayloadSize(AnimCurve curve)
        {
            int frameBytes=curve.FrameType==AnimCurveFrameType.Byte?1:curve.FrameType==AnimCurveFrameType.Decimal10x5?2:4;
            int keyBytes=curve.KeyType==AnimCurveKeyType.SByte?1:curve.KeyType==AnimCurveKeyType.Int16?2:4;
            // The serializer aligns each frame array and coefficient array to eight bytes.
            return ((curve.Frames.LongLength*frameBytes+7)/8)*8+((curve.Keys.LongLength*keyBytes+7)/8)*8;
        }

        static double[] Polynomial(AnimCurve curve,int index)
        {
            int width=curve.CurveType==AnimCurveType.Cubic?4:curve.CurveType==AnimCurveType.Linear?2:0;
            if(width==0||curve.Keys.GetLength(1)!=width)throw new InvalidDataException("Unsupported skeletal curve encoding.");
            var p=new double[4];
            for(int j=0;j<width;j++)p[j]=(double)curve.Scale*curve.Keys[index,j]+(j==0?(double)curve.Offset:0);
            return p;
        }

        internal static double Evaluate(AnimCurve curve,double time)
        {
            int i=0;
            while(i+1<curve.Frames.Length&&time>=curve.Frames[i+1])i++;
            double t=i+1==curve.Frames.Length?0:Math.Max(0,(time-curve.Frames[i])/(curve.Frames[i+1]-curve.Frames[i]));
            return CurveFitter.At(Polynomial(curve,i),t);
        }

        internal static double MaximumError(List<Key> source,AnimCurve curve)
        {
            if(source.Count==0||curve.Frames.Length==0)throw new InvalidDataException("Empty skeletal curve.");
            var breaks=source.Select(k=>k.Time).Concat(curve.Frames.Select(f=>(double)f)).Distinct().OrderBy(t=>t).ToArray();
            int s=0,c=0;double worst=0;
            // Split at both source and stored key times to include float-time conversion
            // and both sides of every segment boundary in the continuous error bound.
            for(int i=0;i<breaks.Length;i++){
                double a=breaks[i],b=i+1<breaks.Length?breaks[i+1]:a;
                while(s+1<source.Count&&a>=source[s+1].Time)s++;
                while(c+1<curve.Frames.Length&&a>=curve.Frames[c+1])c++;
                double[] p;
                if(a<source[0].Time||s==source.Count-1)p=new[]{source[s].Value,0d,0d,0d};
                else {
                    double h=source[s+1].Time-source[s].Time;
                    p=CurveFitter.Compose(CurveFitter.Polynomial(source[s],source[s+1]),(a-source[s].Time)/h,(b-a)/h);
                }
                var q=Polynomial(curve,c);
                if(a<curve.Frames[0]||c==curve.Frames.Length-1)q=new[]{q[0],0d,0d,0d};
                else {
                    double h=curve.Frames[c+1]-curve.Frames[c];
                    q=CurveFitter.Compose(q,(a-curve.Frames[c])/h,(b-a)/h);
                }
                var difference=p.Select((v,j)=>v-q[j]).ToArray();
                if(difference.Any(v=>double.IsNaN(v)||double.IsInfinity(v)))return double.PositiveInfinity;
                double ignored;
                worst=Math.Max(worst,CurveFitter.Maximum(difference,out ignored));
            }
            return worst;
        }

        internal static double FloatAllowance(List<Key> source)
        {
            double largest=0,ignored;
            for(int i=0;i<source.Count;i++)
                largest=Math.Max(largest,i+1<source.Count?CurveFitter.Maximum(CurveFitter.Polynomial(source[i],source[i+1]),out ignored):Math.Abs(source[i].Value));
            return Math.Max(2e-6,largest*2e-6);
        }

        internal static AnimCurve Quantize(AnimCurve raw,int limit)
        {
            if(limit==0)return raw;
            float min=float.MaxValue,max=float.MinValue;
            for(int i=0;i<raw.Frames.Length;i++){min=Math.Min(min,raw.Keys[i,0]);max=Math.Max(max,raw.Keys[i,0]);}
            float offset=(float)(((double)min+max)*.5);
            double magnitude=0;
            for(int i=0;i<raw.Frames.Length;i++)for(int j=0;j<raw.Keys.GetLength(1);j++)
                magnitude=Math.Max(magnitude,Math.Abs(raw.Keys[i,j]-(j==0?(double)offset:0)));
            float scale=(float)(magnitude/limit);
            if(!(scale>0)||float.IsInfinity(scale))return null;
            var packed=raw.Copy();packed.Scale=scale;packed.Offset=offset;
            packed.KeyType=limit==126?AnimCurveKeyType.SByte:AnimCurveKeyType.Int16;
            for(int i=0;i<raw.Frames.Length;i++)for(int j=0;j<raw.Keys.GetLength(1);j++){
                double value=Math.Round((raw.Keys[i,j]-(j==0?(double)offset:0))/scale);
                if(double.IsNaN(value)||Math.Abs(value)>limit+1)return null;
                packed.Keys[i,j]=(float)value;
            }
            return packed;
        }

        internal static AnimCurve Choose(AnimCurve rawCubic,AnimCurve baseline,List<Key> source,double tolerance)
        {
            var best=baseline;
            foreach(bool linear in new[]{false,true}){
                var raw=rawCubic;
                if(linear){
                    raw=rawCubic.Copy();raw.CurveType=AnimCurveType.Linear;
                    raw.Keys=new float[source.Count,2];
                    for(int i=0;i<source.Count;i++){
                        raw.Keys[i,0]=(float)source[i].Value;
                        raw.Keys[i,1]=i+1<source.Count?(float)(source[i+1].Value-source[i].Value):0;
                    }
                    if(MaximumError(source,raw)>tolerance)continue;
                }
                foreach(int limit in new[]{126,32760,0}){
                    var candidate=Quantize(raw,limit);
                    if(candidate!=null&&PayloadSize(candidate)<PayloadSize(best)&&MaximumError(source,candidate)<=tolerance)
                        best=candidate;
                }
            }
            return best;
        }

        internal static bool SameStorage(AnimCurve a,AnimCurve b)
        {
            return a.AnimDataOffset==b.AnimDataOffset&&a.CurveType==b.CurveType&&a.KeyType==b.KeyType&&a.FrameType==b.FrameType&&
                a.StartFrame==b.StartFrame&&a.EndFrame==b.EndFrame&&a.Scale==b.Scale&&(float)a.Offset==(float)b.Offset&&a.Delta==b.Delta&&
                a.Keys.GetLength(0)==b.Keys.GetLength(0)&&a.Keys.GetLength(1)==b.Keys.GetLength(1)&&
                a.Frames.SequenceEqual(b.Frames)&&a.Keys.Cast<float>().SequenceEqual(b.Keys.Cast<float>());
        }
    }
}
