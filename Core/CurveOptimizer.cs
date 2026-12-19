using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Syroot.NintenTools.NSW.Bfres;

namespace BfskaCreator.Core
{
    internal static class CurveOptimizer
    {
        static List<Key> FitLinear(List<Key> source,double tolerance,CancellationToken token)
        {
            var keep=new SortedSet<int>{0,source.Count-1};
            var pending=new Stack<Tuple<int,int>>();
            pending.Push(Tuple.Create(0,source.Count-1));
            while(pending.Count>0){
                token.ThrowIfCancellationRequested();
                var range=pending.Pop();int a=range.Item1,b=range.Item2;
                if(b<=a+1)continue;
                double slope=(source[b].Value-source[a].Value)/(source[b].Time-source[a].Time);
                double worst=0,when=source[a].Time;
                for(int i=a;i<b;i++){
                    token.ThrowIfCancellationRequested();
                    var p=CurveFitter.Polynomial(source[i],source[i+1]);
                    p[0]-=source[a].Value+slope*(source[i].Time-source[a].Time);
                    p[1]-=slope*(source[i+1].Time-source[i].Time);
                    double t,e=CurveFitter.Maximum(p,out t);
                    if(e>worst){worst=e;when=source[i].Time+t*(source[i+1].Time-source[i].Time);}
                }
                if(worst<=tolerance)continue;
                int split=a+1;
                for(int i=a+2;i<b;i++)
                    if(Math.Abs(source[i].Time-when)<Math.Abs(source[split].Time-when))split=i;
                keep.Add(split);
                pending.Push(Tuple.Create(split,b));pending.Push(Tuple.Create(a,split));
            }
            return keep.Select(i=>source[i]).ToList();
        }

        static AnimCurve Encode(List<Key> keys,AnimCurve template,bool linear)
        {
            if(keys.Count<2)return null;
            var curve=template.Copy();
            curve.CurveType=linear?AnimCurveType.Linear:AnimCurveType.Cubic;
            curve.KeyType=AnimCurveKeyType.Single;curve.Scale=1;curve.Offset=0;
            curve.Frames=keys.Select(k=>(float)k.Time).ToArray();
            curve.StartFrame=curve.Frames[0];curve.EndFrame=curve.Frames.Last();
            curve.Keys=new float[keys.Count,linear?2:4];
            curve.FrameType=AnimCurveFrameType.Single;
            if(curve.Frames.All(f=>f>=0&&f<=255&&f==Math.Truncate(f)))curve.FrameType=AnimCurveFrameType.Byte;
            else if(curve.Frames.All(f=>f>=0&&f<=1023&&f*32==Math.Truncate(f*32)))curve.FrameType=AnimCurveFrameType.Decimal10x5;
            for(int i=0;i<keys.Count;i++){
                if(i>0&&curve.Frames[i]<=curve.Frames[i-1])return null;
                var p=i+1==keys.Count?new[]{keys[i].Value,0d,0d,0d}:
                    linear?new[]{keys[i].Value,keys[i+1].Value-keys[i].Value,0d,0d}:
                    CurveFitter.Polynomial(keys[i],keys[i+1]);
                for(int j=0;j<curve.Keys.GetLength(1);j++){
                    curve.Keys[i,j]=(float)p[j];
                    if(float.IsNaN(curve.Keys[i,j])||float.IsInfinity(curve.Keys[i,j]))return null;
                }
            }
            return curve;
        }

        static AnimCurve Consider(AnimCurve raw,AnimCurve best,List<Key> source,double budget,CancellationToken token)
        {
            if(raw==null)return best;
            foreach(int limit in new[]{126,32760,0}){
                token.ThrowIfCancellationRequested();
                var candidate=CurveEncoding.Quantize(raw,limit);
                if(candidate!=null&&CurveEncoding.PayloadSize(candidate)<CurveEncoding.PayloadSize(best)&&
                    CurveEncoding.MaximumError(source,candidate)<=budget)best=candidate;
            }
            return best;
        }

        internal static List<Key> FitFractional(List<Key> source,double tolerance,int divisions,CancellationToken token)
        {
            var dense=new List<Key>();
            for(int i=0;i<source.Count;i++){
                token.ThrowIfCancellationRequested();
                dense.Add(source[i].Copy());
                if(i+1==source.Count)break;
                var p=CurveFitter.Polynomial(source[i],source[i+1]);
                double h=source[i+1].Time-source[i].Time;
                // Exact subdivisions preserve the source polynomial. Snap only the
                // candidate times to the native 1/32-frame grid, then refit.
                for(int j=1;j<divisions;j++){
                    double time=Math.Round((source[i].Time+h*j/divisions)*32)/32;
                    if(time<=dense.Last().Time||time>=source[i+1].Time)continue;
                    double u=(time-source[i].Time)/h,slope=(p[1]+2*p[2]*u+3*p[3]*u*u)/h;
                    dense.Add(new Key{Time=time,Value=CurveFitter.At(p,u),In=slope,Out=slope});
                }
            }
            return CurveFitter.Fit(dense,tolerance,token);
        }

        // Refit from the original graph, never from an already approximated curve.
        internal static AnimCurve RefitRotation(List<Key> source,AnimCurve baseline,double tolerance,double packing,CancellationToken token)
        {
            var keys=CurveFitter.Fit(source,tolerance,token);
            if(keys.Count==1)return null; // The original first value is already in the bone's base pose.
            if(CurveEncoding.PayloadSize(baseline)<=16)return baseline;
            var best=Consider(Encode(keys,baseline,false),baseline,source,tolerance+packing,token);
            return Consider(Encode(FitLinear(source,tolerance,token),baseline,true),best,source,tolerance+packing,token);
        }

        internal static AnimCurve Choose(List<Key> source,AnimCurve baseline,double fitTolerance,double packingTolerance,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(source.Count<2||CurveEncoding.PayloadSize(baseline)<=16)return baseline;
            double budget=fitTolerance+packingTolerance;
            var raw=baseline.Copy();raw.Scale=1;raw.Offset=0;raw.KeyType=AnimCurveKeyType.Single;
            for(int i=0;i<raw.Keys.GetLength(0);i++)for(int j=0;j<raw.Keys.GetLength(1);j++)
                raw.Keys[i,j]=(float)((double)baseline.Scale*baseline.Keys[i,j]+(j==0?(double)baseline.Offset:0));
            var best=Consider(raw,baseline,source,budget,token);
            // A single end-to-end error budget lets unused fitting precision be
            // spent on storage, without accumulating error across approximations.
            foreach(double tolerance in new[]{.5,.75,.9,1.0}.Select(f=>f*fitTolerance).Distinct()){
                raw=Encode(FitLinear(source,tolerance,token),baseline,true);
                best=Consider(raw,best,source,budget,token);
            }
            if(fitTolerance>0)foreach(int divisions in new[]{2,4}){
                raw=Encode(FitFractional(source,fitTolerance,divisions,token),baseline,false);
                best=Consider(raw,best,source,budget,token);
            }
            return best;
        }
    }
}
