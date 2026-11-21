using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace BfskaCreator.Core
{
    public static class CurveFitter
    {
        public static double[] Polynomial(Key a, Key b)
        {
            double h = b.Time-a.Time, d = b.Value-a.Value, m0 = a.Out*h, m1 = b.In*h;
            return new[] { a.Value,m0,3*d-2*m0-m1,-2*d+m0+m1 };
        }
        public static double At(double[] p, double t) { return ((p[3]*t+p[2])*t+p[1])*t+p[0]; }
        public static double[] Compose(double[] p, double u, double v)
        {
            return new[] {At(p,u),v*(p[1]+2*p[2]*u+3*p[3]*u*u),
                v*v*(p[2]+3*p[3]*u),p[3]*v*v*v};
        }
        public static double Maximum(double[] p, out double time)
        {
            var candidates = new List<double> {0,1};
            double a=3*p[3], b=2*p[2], c=p[1];
            if (Math.Abs(a)<1e-24) { if (Math.Abs(b)>=1e-24) candidates.Add(-c/b); }
            else {
                double disc=b*b-4*a*c;
                if (disc>=0) {
                    // Avoid cancellation in the small root when the curve is nearly
                    // quadratic. Missing that root underestimates interior error.
                    double r=Math.Sqrt(disc),q=-.5*(b+(b>=0?r:-r));
                    if(q==0)candidates.Add(-b/(2*a));
                    else {candidates.Add(q/a);candidates.Add(c/q);}
                }
            }
            time=0; double error=-1;
            foreach (double t in candidates.Where(t=>t>=0 && t<=1)) {
                double e=Math.Abs(At(p,t));
                if(e>error) { error=e; time=t; }
            }
            return error;
        }
        static double Integral(double[] a, double[] b)
        {
            double sum=0;
            for(int i=0;i<4;i++) for(int j=0;j<4;j++) sum+=a[i]*b[j]/(i+j+1);
            return sum;
        }
        sealed class Span
        {
            public int Left, Right, Split;
            public double Out, In, Error;
        }
        static Span FitSpan(List<Key> keys, double[][] source, int left, int right, CancellationToken token)
        {
            if(right==left+1) return new Span {Left=left,Right=right,Out=keys[left].Out,In=keys[right].In};
            double t0=keys[left].Time, h=keys[right].Time-t0, d=keys[right].Value-keys[left].Value;
            double[] fixedPart={keys[left].Value,0,3*d,-2*d};
            double ay=0, by=0, aa=1.0/105, ab=-1.0/140, bb=1.0/105;
            for(int i=left;i<right;i++) {
                token.ThrowIfCancellationRequested();
                double u=(keys[i].Time-t0)/h, v=(keys[i+1].Time-keys[i].Time)/h;
                var a=Compose(new double[]{0,1,-2,1},u,v);
                var b=Compose(new double[]{0,0,-1,1},u,v);
                var f=Compose(fixedPart,u,v);
                var target=source[i].Select((x,j)=>x-f[j]).ToArray();
                ay+=v*Integral(a,target); by+=v*Integral(b,target);
            }
            double det=aa*bb-ab*ab, m0=(ay*bb-by*ab)/det, m1=(by*aa-ay*ab)/det;
            double[] p={fixedPart[0],m0,3*d-2*m0-m1,-2*d+m0+m1};
            double error=0, worstTime=(t0+keys[right].Time)*.5;
            for(int i=left;i<right;i++) {
                double u=(keys[i].Time-t0)/h, v=(keys[i+1].Time-keys[i].Time)/h;
                var q=Compose(p,u,v);
                double t, e=Maximum(q.Select((x,j)=>x-source[i][j]).ToArray(),out t);
                if(e>error) { error=e; worstTime=keys[i].Time+t*(keys[i+1].Time-keys[i].Time); }
            }
            int split=left+1;
            for(int i=left+2;i<right;i++) if(Math.Abs(keys[i].Time-worstTime)<Math.Abs(keys[split].Time-worstTime)) split=i;
            return new Span {Left=left,Right=right,Out=m0/h,In=m1/h,Error=error,Split=split};
        }
        public static void Validate(List<Key> keys)
        {
            for(int i=0;i<keys.Count;i++) {
                var k=keys[i];
                if(new[]{k.Time,k.Value,k.In,k.Out}.Any(v=>double.IsNaN(v)||double.IsInfinity(v)) || (i>0 && k.Time<=keys[i-1].Time))
                    throw new InvalidDataException("Non-finite curve values or unordered frames.");
            }
        }
        public static List<Key> Fit(List<Key> keys, double tolerance, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(double.IsNaN(tolerance)||double.IsInfinity(tolerance)||tolerance<0) throw new ArgumentOutOfRangeException(nameof(tolerance));
            Validate(keys);
            if(keys.Count<2) return keys.Select(k=>k.Copy()).ToList();
            var source=Enumerable.Range(0,keys.Count-1).Select(i=>Polynomial(keys[i],keys[i+1])).ToArray();
            double ignored;
            if(source.All(p=>Maximum(new[]{p[0]-keys[0].Value,p[1],p[2],p[3]},out ignored)<=tolerance)) {
                var k=keys[0].Copy(); k.In=k.Out=0; return new List<Key>{k};
            }
            var spans=new List<Span>();
            var pending=new Stack<Tuple<int,int>>();
            pending.Push(Tuple.Create(0,keys.Count-1));
            while(pending.Count>0) {
                token.ThrowIfCancellationRequested();
                var range=pending.Pop();
                var s=FitSpan(keys,source,range.Item1,range.Item2,token);
                if(s.Error<=tolerance || s.Right==s.Left+1) spans.Add(s);
                else { pending.Push(Tuple.Create(s.Split,s.Right)); pending.Push(Tuple.Create(s.Left,s.Split)); }
            }
            for(int i=0;i<spans.Count-1;) {
                var s=FitSpan(keys,source,spans[i].Left,spans[i+1].Right,token);
                if(s.Error<=tolerance) { spans[i]=s; spans.RemoveAt(i+1); i=Math.Max(0,i-1); } else i++;
            }
            var result=new List<Key>{keys[0].Copy()};
            foreach(var s in spans) { result.Last().Out=s.Out; var k=keys[s.Right].Copy(); k.In=s.In; result.Add(k); }
            return result;
        }
    }
}
