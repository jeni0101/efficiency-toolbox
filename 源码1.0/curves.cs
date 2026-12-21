using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Text.RegularExpressions;
using V=System.Drawing.PointF;
using Poly=System.Collections.Generic.List<System.Drawing.PointF>;

static class Curves {
 static double Dist(V p,V q){double x=p.X-q.X,y=p.Y-q.Y;return Math.Sqrt(x*x+y*y);}
 static V Mix(V a,V b,double f){return new V((float)(a.X+f*(b.X-a.X)),(float)(a.Y+f*(b.Y-a.Y)));}
 public static RectangleF Box(IEnumerable<V> p){return RectangleF.FromLTRB(p.Min(t=>t.X),p.Min(t=>t.Y),p.Max(t=>t.X),p.Max(t=>t.Y));}
 public static List<Poly> Join(List<Poly> lines){
  var closed=new List<Poly>();
  var open=new List<Poly>();
  foreach(var p in lines){
   if(Dist(p[0],p.Last())<.01)closed.Add(p);else open.Add(p);
  }
  if(open.Count>8000)throw new Exception("分段过多，超出支持范围");
  foreach(double tolerance in new[]{.01,.155,.32}){
   var pending=new List<Poly>();
   while(open.Count>0){
    var p=open.Last();open.RemoveAt(open.Count-1);
    while(Dist(p[0],p.Last())>tolerance){
     double best=tolerance;int q=-1;bool reverse=false;V last=p.Last();
     for(int j=0;j<open.Count;j++){
      var other=open[j];
      double a=Dist(last,other[0]),b=Dist(last,other[other.Count-1]);
      if(a<best){q=j;best=a;reverse=false;}
      if(b<best){q=j;best=b;reverse=true;}
     }
     if(q<0)break;
     var part=open[q];open.RemoveAt(q);if(reverse)part.Reverse();
     p.AddRange(part.Skip(1));
    }
    if(Dist(p[0],p.Last())<=tolerance)closed.Add(p);else pending.Add(p);
   }
   open=pending;
  }
  if(open.Count>0)throw new Exception(open.Count+" 段轮廓未闭合，请检查文版");
  return closed;
 }
 static V[] Sample(Poly p){
  int n=p.Count;double[] s=new double[n+1];
  for(int i=1;i<=n;i++)s[i]=s[i-1]+Dist(p[i-1],p[i%n]);
  int len=(int)Math.Ceiling(s[n]/.06);
  if(len>20000 || len<1)throw new Exception("轮廓长度异常");
  V[] a=new V[len];int j=0;
  for(int i=0;i<len;i++){
   double v=s[n]*i/len;
   while(j<n-1 && s[j+1]<=v)j++;
   a[i]=Mix(p[j],p[(j+1)%n],(v-s[j])/(s[j+1]-s[j]));
  }
  return a;
 }
 static V Filter(V[] a,int i,double sigma){
  int span=(int)Math.Ceiling(sigma*3);
  double x=0,y=0,t=0;
  for(int j=-span;j<=span;j++){
   V v=a[((i+j)%a.Length+a.Length)%a.Length];double weight=Math.Exp(-.5*j*j/(sigma*sigma));
   t+=weight;x+=weight*v.X;y+=weight*v.Y;
  }
  return new V((float)(x/t),(float)(y/t));
 }
 static V Handle(V q,V a,V b){return new V(q.X+(b.X-a.X)/6,q.Y+(b.Y-a.Y)/6);}
 public static GraphicsPath Build(Poly p,bool smooth){
  var g=new GraphicsPath();
  if(!smooth || p.Count<8){g.AddPolygon(p.ToArray());return g;}
  var b=Box(p);
  float x=b.X,y=b.Y,w=b.Width,h=b.Height,r=w/2,s=h/2,c=x+r,d=y+s;
  var a=Sample(p);int n=a.Length;
  var rho=a.Select(v=>Math.Sqrt(Math.Pow((v.X-c)/r,2)+Math.Pow((v.Y-d)/s,2))).ToArray();
  if(rho.Max(t=>Math.Abs(t-1))<.105 && rho.Average(t=>Math.Abs(t-1))<.048){
   float f=(float)Math.Max(.51,Math.Min(.62,.552285+(rho.Average()-1)*3.45));
   g.AddBeziers(new V[]{new V(c,y),new V(c+f*r,y),new V(x+w,d-f*s),new V(x+w,d),
    new V(x+w,d+f*s),new V(c+f*r,y+h),new V(c,y+h),new V(c-f*r,y+h),new V(x,d+f*s),new V(x,d),
    new V(x,d-f*s),new V(c-f*r,y),new V(c,y)});
  }else{
   // Resample by arc length, attenuating the smoothing radius near corners.
   V[] result=new V[n];
   for(int i=0;i<n;i++){
    V broad=Filter(a,i,6.9);
    double t=Math.Min(1,Math.Max(0,(Dist(broad,a[i])-.062)/.134));
    double sigma=6.9-4.95*t*t*(3-2*t);
    result[i]=Mix(t==0?broad:Filter(a,i,sigma),Filter(a,i,sigma*1.65),-.38);
   }
   var u=Box(result);
   if(u.Width<=.001 || u.Height<=.001){g.AddPolygon(p.ToArray());return g;}
   int m=Math.Min(n,Math.Max(8,(int)Math.Round(n/3.0)));V[] z=new V[m];
   for(int i=0;i<m;i++){
    V q=result[(int)Math.Round((double)i*n/m)];
    z[i]=new V(x+(q.X-u.X)*w/u.Width,y+(q.Y-u.Y)*h/u.Height);
   }
   var controls=new Poly{z[0]};
   for(int i=0;i<m;i++){
    V cur=z[i],next=z[(i+1)%m];
    controls.Add(Handle(cur,z[(i+m-1)%m],next));
    controls.Add(Handle(next,z[(i+2)%m],cur));
    controls.Add(next);
   }
   g.AddBeziers(controls.ToArray());
  }
  g.CloseFigure();return g;
 }
}

