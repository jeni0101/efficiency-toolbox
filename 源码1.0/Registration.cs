using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;

// Map the newer page to the older page in PDF points. Only one similarity
// transform per page is allowed. No independent block alignment or warping.
sealed class Registration {
 public double K=1,X,Y,Left,Top,W,H;
 public bool Applied {get{return X!=0||Y!=0||K!=1;}}
 public string Info;
 public void Canvas(Pdf.ProofPage a,Pdf.ProofPage b){
  Left=Math.Min(0,X);Top=Math.Min(0,Y);
  W=Math.Max(a.W,b.W*K+X)-Left;H=Math.Max(a.H,b.H*K+Y)-Top;
 }
 public Bitmap Render(Pdf.ProofPage page,bool newer,int w,int h,double scale,bool preview=false){
  return page.Render(w,h,scale*(newer?K:1),scale*((newer?X:0)-Left),scale*((newer?Y:0)-Top),Applied||preview);
 }
 // Vote by corresponding outlines independent of color and page margins.
 static IEnumerable<Registration> Candidates(Pdf.ProofPage a,Pdf.ProofPage b){
  var target=b.Shapes.ToLookup(s=>s.Contour.Length);
  foreach(var s in a.Shapes){
   var list=target[s.Contour.Length];
   if(list.Count()>48)continue;
   int far=0;double max=0;
   for(int i=1;i<s.Contour.Length;i++){
    double d=Math.Abs(s.Contour[i].X-s.X)+Math.Abs(s.Contour[i].Y-s.Y);
    if(d>max){max=d;far=i;}
   }
   foreach(var t in list){
    double span=Math.Abs(t.Contour[far].X-t.X)+Math.Abs(t.Contour[far].Y-t.Y);
    if(span<10)continue;
    double k=max/span;
    if(k<.25||k>4)continue;
    if(Math.Abs(1-k)<.00002)k=1;
    double x=s.X-t.X*k,y=s.Y-t.Y*k;
    bool ok=true;
    for(int j=0;j<s.Contour.Length;j++){
     if(s.Types[j]!=t.Types[j]||Math.Abs(s.Contour[j].X-t.Contour[j].X*k-x)>.06||
        Math.Abs(s.Contour[j].Y-t.Contour[j].Y*k-y)>.06){ok=false;break;}
    }
    if(ok)yield return new Registration{X=x,Y=y,K=k};
   }
  }
  var p=a.ArtBounds();var q=b.ArtBounds();
  if(p.Width>8 && p.Height>8 && q.Width>8 && q.Height>8){
   yield return new Registration{X=p.X-q.X,Y=p.Y-q.Y};
   double kx=(double)p.Width/q.Width,ky=(double)p.Height/q.Height;
   if(Math.Abs(kx-ky)<.005){
    double k=p.Width>p.Height?kx:ky;
    yield return new Registration{X=p.X-k*q.X,Y=p.Y-k*q.Y,K=k};
   }
  }
  yield return new Registration{X=(a.W-b.W)/2,Y=(a.H-b.H)/2};
  yield return new Registration{X=0,Y=a.H-b.H};
  yield return new Registration{K=a.W/b.W};
 }
 // Validate with the whole rendered page including marks outside the overlap.
 // A changed graphic by itself is not allowed to relocate the entire page.
 unsafe double Error(Pdf.ProofPage a,Pdf.ProofPage b,double scale){
  int w=(int)Math.Ceiling(W*scale),h=(int)Math.Ceiling(H*scale);
  if(w<1||h<1||(long)w*h>5000000)return 1;
  using(var old=Render(a,false,w,h,scale,true))
  using(var now=Render(b,true,w,h,scale,true)){
   var area=new Rectangle(0,0,w,h);
   var p=old.LockBits(area,ImageLockMode.ReadOnly,old.PixelFormat);
   var q=now.LockBits(area,ImageLockMode.ReadOnly,now.PixelFormat);
   try{
    long diff=0,ink=0;
    for(int y=0;y<h;y++){
     byte* u=(byte*)p.Scan0+y*p.Stride,v=(byte*)q.Scan0+y*q.Stride;
     for(int x=0;x<w;x++,u+=4,v+=4){
      int d=0,m=0;
      for(int j=0;j<3;j++){
       d=Math.Max(d,Math.Abs(u[j]-v[j]));
       m=Math.Max(m,255-Math.Min(u[j],v[j]));
      }
      diff+=d;ink+=m;
     }
    }
    return ink<10000?1:(double)diff/ink;
   }finally{old.UnlockBits(p);now.UnlockBits(q);}
  }
 }
 public static Registration Match(Pdf.ProofPage a,Pdf.ProofPage b,bool enable,CancellationToken stop){
  var initial=new Registration();initial.Canvas(a,b);
  if(!enable || !a.Exists || !b.Exists)return initial;
  double extent=Math.Max(initial.W,initial.H);
  var groups=Candidates(a,b).Where(t=>t.K>=.25&&t.K<=4&&Math.Abs(t.X)<extent*2&&Math.Abs(t.Y)<extent*2)
   .GroupBy(t=>new{K=Math.Round(t.K,4),X=Math.Round(t.X,1),Y=Math.Round(t.Y,1)})
   .OrderByDescending(g=>g.Count()).ToList();
  var options=groups.Where(g=>Math.Max(Math.Abs(g.Key.X),Math.Abs(g.Key.Y))>.15||Math.Abs(g.Key.K-1)*extent>.2).Take(7).ToArray();
  if(options.Length==0)return initial;
  if(groups[0].Count()>=4&&groups[0].Key.X==0&&groups[0].Key.Y==0&&groups[0].Key.K==1 &&
      groups[0].Count()>2*options[0].Count())return initial;
  double scale=Math.Min(3,960/extent);
  double start=initial.Error(a,b,scale),best=start;
  var match=initial;
  foreach(var candidate in options){
   stop.ThrowIfCancellationRequested();
   var t=candidate.First();t.Canvas(a,b);
   double score=t.Error(a,b,scale);
   if(score<best && score<.25 && score<start*.5 && start-score>.0008){best=score;match=t;}
  }
  if(match.Applied){
   double dx=-match.X/match.K*25.4/72,dy=-match.Y/match.K*25.4/72;
   match.Info="已对齐 · 新版相对旧版  "+(100/match.K).ToString("0.###")+"%   水平 "+dx.ToString("+0.##;-0.##;0")+" mm   垂直 "+dy.ToString("+0.##;-0.##;0")+" mm（右、下为正）";
  }else if(start>.20)initial.Info="未能可靠对齐，已按画板原位比较。请复核画板顺序或内容范围。";
  return match;
 }
}
