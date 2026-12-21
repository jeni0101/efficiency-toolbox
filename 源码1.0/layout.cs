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

static partial class Pdf {
 [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetBounds(IntPtr obj,out float l,out float bottom,out float r,out float top);
 [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetLineCap(IntPtr obj);
 [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetLineJoin(IntPtr obj);
 sealed class Mark {
  public Matrix6 Parent; public bool Neutral; public IntPtr Obj; public int Index;
  public float X,Y,W,H,Pen,Tone;
  public bool Fill,White,ColorLine; public uint Ink;
  public int Rule;
  public string Key;
 }
 static GraphicsPath Outline(Mark mark,float height){
  var o=mark.Obj;Matrix6 m;
  if(FPDFPageObj_GetMatrix(o,out m)==0)throw new Exception("缺少矢量矩阵");
  m=Chain(mark.Parent,m);
  int n=FPDFPath_CountSegments(o);
  if(n<2 || n>200000)return null;
  var pts=new V[n];var types=new byte[n];
  for(int j=0;j<n;j++){
   var s=FPDFPath_GetPathSegment(o,j);float x,y;
   if(FPDFPathSegment_GetPoint(s,out x,out y)==0)throw new Exception("矢量路径不完整");
   pts[j]=new V(x*m.a+y*m.c+m.e,height-(x*m.b+y*m.d+m.f));
   int t=FPDFPathSegment_GetType(s);
   types[j]=(byte)(t==2?0:t==1?3:1);
   if(FPDFPathSegment_GetClose(s)!=0)types[j]|=128;
  }
  var g=new GraphicsPath(pts,types,mark.Rule==1?FillMode.Alternate:FillMode.Winding);
  if(!mark.Fill){
   // Expand strokes at high precision before reducing to page units.
   float width=mark.Pen*(float)Math.Sqrt(Math.Abs(m.a*m.d-m.b*m.c));
   if(width<=.02 || width>4){g.Dispose();return null;}
   using(var up=new Matrix(64,0,0,64,0,0))
   using(var down=new Matrix(1f/64,0,0,1f/64,0,0))
   using(var p=new Pen(Color.Black,width*64)){
    int cap=FPDFPageObj_GetLineCap(o),join=FPDFPageObj_GetLineJoin(o);
    p.StartCap=p.EndCap=cap==1?LineCap.Round:cap==2?LineCap.Square:LineCap.Flat;
    p.LineJoin=join==1?LineJoin.Round:join==2?LineJoin.Bevel:LineJoin.Miter;
    g.Transform(up);g.Widen(p,null,.25f);g.Transform(down);
   }
  }
  if(g.PointCount<3 || g.GetBounds().Width<.005 || g.GetBounds().Height<.005){g.Dispose();return null;}
  return g;
 }
 static float Median(IEnumerable<float> vals){var a=vals.OrderBy(x=>x).ToArray();return a[a.Length/2];}
 // Secondary pass: a dimension arrow between rows must not merge two key bands.
 static List<List<Mark>> Adaptive(List<Mark> points,out float pitch){
  var best=new List<List<Mark>>();pitch=54;double score=0;
  foreach(var source in new[]{points.Where(z=>z.Neutral).ToList(),points}){
   if(source.Count<65 || source.Count>12000)continue;
   foreach(float d in new float[]{54,48,60,42,36,31,27,23,20,17,14,12,68,77,88}){
    var rows=new List<List<Mark>>();
    foreach(var z in source){
     if(z.W>d*.81 || z.H>d*.59)continue;
     if(rows.Count==0 || z.Y-rows.Last()[0].Y>d*.58 || z.Y-rows.Last().Last().Y>d*.28)rows.Add(new List<Mark>());
     rows.Last().Add(z);
    }
    var wide=rows.Where(v=>v.Count>=7 && v.Select(z=>(int)(z.X/d)).Distinct().Count()>=6 && v.Max(z=>z.X)-v.Min(z=>z.X)>d*7).ToList();
    var ys=wide.Select(v=>Median(v.Select(z=>z.Y))).ToArray();
    for(int i=0;i<wide.Count;i++){
     var run=new List<List<Mark>>{wide[i]};float prev=ys[i]; double penalty=0;
     for(int j=i+1;j<wide.Count && run.Count<7;j++){
      float gap=(ys[j]-prev)/d;
      if(gap>1.58)break;
      if(gap<.64)continue;
      penalty+=Math.Abs(gap-1);run.Add(wide[j]);prev=ys[j];
     }
     if(run.Count<5 || run.Sum(v=>v.Count)<65)continue;
     float span=Median(run.Select(v=>v.Max(z=>z.X)-v.Min(z=>z.X)))/d;
     if(span<9 || span>27)continue;
     double s=run.Count*100-penalty*18+Math.Min(30,run.Sum(v=>v.Count)/15.0);
     if(s>score){score=s;best=run;pitch=d;}
    }
   }
  }
  return best;
 }
 static Art FindLayout(IntPtr page,float height,Selection selection){
  var list=new List<Mark>();
  var counts=new Dictionary<string,int>();
  var rules=new List<RectangleF>();var edges=new HashSet<string>();
  var plates=new Dictionary<int,RectangleF>();
  var strokes=new List<Mark>();
  var proofs=new List<Mark>();
  var axes=new List<Mark>();
  int i=-1;
  foreach(var entry in Objects(page,PageMatrix(page))){
   i++;var o=entry.Key;var m=entry.Value;
   int mode,stroke;uint r,g,b,a;float pen=0,l,t,ri,bo;
   if(FPDFPath_GetDrawMode(o,out mode,out stroke)==0)continue;
   int n=FPDFPath_CountSegments(o);
   bool fill=mode!=0 && n>=3;
   if(!fill && (stroke==0 || FPDFPageObj_GetStrokeWidth(o,out pen)==0 || pen<.15 || pen>2.0))continue;
   if((fill?FPDFPageObj_GetFillColor(o,out r,out g,out b,out a):FPDFPageObj_GetStrokeColor(o,out r,out g,out b,out a))==0 || a<128)continue;
   if(FPDFPageObj_GetBounds(o,out l,out bo,out ri,out t)==0)continue;
   float x=m.a*(l+ri)/2+m.c*(bo+t)/2+m.e,y=height-(m.b*(l+ri)/2+m.d*(bo+t)/2+m.f);
   float w=Math.Abs(m.a)*(ri-l)+Math.Abs(m.c)*(t-bo),h=Math.Abs(m.b)*(ri-l)+Math.Abs(m.d)*(t-bo);
   string key=fill?"f":r+"-"+g+"-"+b+"-"+Math.Round(pen,3);
   if(!counts.ContainsKey(key))counts[key]=0;
   counts[key]++;
   if(!fill && (w>270 || h>160)){
    rules.Add(new RectangleF(x-w/2,y-h/2,w,h));
    if(w>470 || h>220)edges.Add(key);
   }
   bool colored=!fill && Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))>90 && mode==0;

   if(fill && w>110 && h>18 && h<90 && w>h*2 && r<60 && g<60 && b<60)plates.Add(i,new RectangleF(x-w/2,y-h/2,w,h));
   if(w>225 || h>66 || w<=0 || h<=0)continue;
   var mark=new Mark{Ink=(r<<16)+(g<<8)+b,ColorLine=colored,Tone=(r+g+b)/3f,Parent=m,Neutral=Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b))<55,Index=i,Obj=o,X=x,Y=y,W=w,H=h,Fill=fill,White=r>245 && g>245 && b>245,Key=key,Pen=pen,Rule=mode};
   if(!fill && pen>=.3f)strokes.Add(mark);
   if(colored && (n<6 || pen<.35 || w>28 || h>23))continue;
   if(!fill && n==2 && Math.Min(w,h)<=4)axes.Add(mark);
   if(fill && n>=3)proofs.Add(mark);
   if(w<=85 && (h<=38 || (fill && h<=43 && n>=70)))list.Add(mark);
  }
  if(ProfileSheet(strokes,proofs)){sheetNote="键帽高度与增补键参考页，已排除重复行号";return null;}
  var special=Reconstruct(strokes,proofs,height,Region(selection.Keys,page),Region(selection.Logo,page));
  if(special!=null)return special;
  // Detect rows from the positions of small vector marks, independently of language or ink.
  bool framed=StripFrame(list,rules,FPDF_GetPageWidthF(page),height);
  var anchors=list.Where(z=>z.Fill && z.W>.15 && z.H>.15).OrderBy(z=>z.Y).ToList();
  var roi=Region(selection.Keys,page);bool manual=!roi.IsEmpty;
  if(anchors.Count< (manual?40:65))return null;
  if(i>8000 && anchors.Count>1200 && anchors.Count(z=>z.W>1.2f && z.H>2)<40)return null;
  var bands=new List<List<Mark>>();
  foreach(var z in anchors){
   if(bands.Count==0 || z.Y-bands.Last().Last().Y>14)bands.Add(new List<Mark>());
   bands.Last().Add(z);
  }
  var rows=bands.Where(v=>v.Count>=10 && v.Last().Y-v.First().Y<37 && v.Select(z=>(int)(z.X/50)).Distinct().Count()>=7 && v.Max(z=>z.X)-v.Min(z=>z.X)>380).ToList();
  var best=new List<List<Mark>>();
  foreach(var start in rows){
   var run=new List<List<Mark>>{start};
   foreach(var next in rows){
    float gap=Median(next.Select(z=>z.Y))-Median(run.Last().Select(z=>z.Y));
    if(gap>=30 && gap<=79)run.Add(next);
   }
   if(run.Count>best.Count || (run.Count==best.Count && run.Sum(v=>v.Count)>best.Sum(v=>v.Count)))best=run;
  }
  bool adaptive=best.Count<5;float pitch=54;
  if(adaptive && !manual)best=Adaptive(anchors,out pitch);
  bool connected=false;
  float left=roi.Left,right=roi.Right,top=roi.Top,bottom=roi.Bottom;
  if(!manual && best.Count>=5){
   left=Median(best.Select(v=>v.Min(z=>z.X)))-(adaptive?.65f*pitch:68);
   right=Median(best.Select(v=>v.Max(z=>z.X)))+(adaptive?.68f*pitch:80);
   top=best.First().First().Y-(adaptive?.36f*pitch:36);bottom=best.Last().Last().Y+(adaptive?.30f*pitch:15);
  }
  if(!manual && (adaptive || best.Count<6)){
   connected=FollowKeys(anchors,ref left,ref top,ref right,ref bottom,ref pitch);
   if(!connected && best.Count<5)return null;
  }
  if(!manual)TrimSideNotes(list,top,bottom,pitch,ref left,ref right);
  StripDimensions(list,counts,axes);
  var ink=list.Where(z=>z.Fill && z.X>=left && z.X<=right && z.Y>=top && z.Y<=bottom).ToArray();
  if(ink.Length<40)return null;
  float firstX=ink.Min(z=>z.X-z.W/2),lastX=ink.Max(z=>z.X+z.W/2);
  float firstY=ink.Min(z=>z.Y-z.H/2),lastY=ink.Max(z=>z.Y+z.H/2);
  // CAD frames often contain a few segments in a slightly different black.
  var framePens=list.Where(z=>!z.Fill && z.Neutral && counts[z.Key]>800)
   .GroupBy(z=>z.Key).Select(g=>g.First()).ToList();
  bool cad=framePens.Count>0 || counts.Any(k=>k.Key!="f" && k.Value>1200);
  var paths=new List<GraphicsPath>();var marks=new List<Mark>();
  foreach(var z in list){
   if(z.X<left || z.X>right || z.Y<top || z.Y>bottom)continue;
   // Open, hairline cap edges that run above or alongside a legend.
   if(cad && !z.Fill && z.Pen<.41f && Math.Max(z.W,z.H)>19 &&
      Math.Min(z.W,z.H)<6 && (z.Tone>195 || z.Y<firstY+4 || z.X<firstX-2) &&
      FPDFPathSegment_GetClose(FPDFPath_GetPathSegment(z.Obj,FPDFPath_CountSegments(z.Obj)-1))==0)continue;
   if(cad && z.Ink!=0 && !z.Neutral && z.H<2 && z.Y<firstY+2 &&
      !ink.Any(u=>u.H>2 && Math.Abs(u.Y-z.Y)<15 && Math.Abs(u.X-z.X)<40))continue;
   if(!z.Fill && counts[z.Key]>115)continue;
   if(!z.Fill && edges.Contains(z.Key) && (z.X<firstX-3 || z.X>lastX+3 || z.Y<firstY-3 || z.Y>lastY+3))continue;
   if(z.ColorLine && !(framed && ink.Any(q=>q.Ink==z.Ink && Math.Abs(q.X-z.X)<z.W/2 && Math.Abs(q.Y-z.Y)<z.H/2)))continue;
   if(Slider(z,list,plates))continue;
   if(!z.Fill && z.Neutral && FPDFPath_CountSegments(z.Obj)<=4 &&
    framePens.Any(u=>Math.Abs(u.Pen-z.Pen)<.002 && Math.Abs(u.Tone-z.Tone)<2))continue;
   if(!z.Fill && (adaptive || manual) && (z.W>.65f*pitch || z.H>.61f*pitch))continue;
   if(plates.Any(p=>z.Index<p.Key && p.Value.Contains(z.X,z.Y)))continue;
   var path=Outline(z,height);if(path!=null){paths.Add(path);marks.Add(z);}
  }
  Knockouts(paths,marks);
  if(paths.Count<(manual?40:65)){foreach(var p in paths)p.Dispose();return null;}
  var match=Brand.Find(marks,list,top,bottom,left,right);
  string resultName=manual?"框选键位":connected?"自适应识别 · 连续键区":(adaptive?"自适应识别":"通用矢量")+" · "+best.Count+" 行";
  var logoRegion=Region(selection.Logo,page);
  if(!logoRegion.IsEmpty)match=new HashSet<int>(Enumerable.Range(0,marks.Count).Where(j=>logoRegion.Contains(marks[j].X,marks[j].Y)));
  if(match.Count>0 && match.Count>=marks.Count-30){foreach(var p in paths)p.Dispose();throw new Exception("Logo 选区过大，请恢复自动后重新框选");}
  if(logoRegion.IsEmpty)Brand.MergeOverprints(marks,paths,match);
  if(framed)AddKeyText(page,height,paths,marks);
  var art=new Art(paths,resultName,true,false,match);
  if(match.Count==0){
   var extra=new List<GraphicsPath>();
   if(!logoRegion.IsEmpty){
    foreach(var z in proofs.Where(z=>logoRegion.Contains(new RectangleF(z.X-z.W/2,z.Y-z.H/2,z.W,z.H)))){
     var q=Outline(z,height);if(q!=null)extra.Add(q);
    }
   }else{
    // Compare the standalone proof with a second impression on a side elevation.
    var large=proofs.Where(z=>z.W>38 && z.H>=6 && z.W>z.H*2 && z.Neutral && FPDFPath_CountSegments(z.Obj)>=28).ToList();
    foreach(var z in large.Where(z=>z.X-z.W/2>right || z.X+z.W/2<left)){
     var replica=large.FirstOrDefault(b=>b.Y>bottom+12 && b.X>left && b.X<right && Math.Abs(z.W-b.W)<.22 && Math.Abs(z.H-b.H)<.22 && FPDFPath_CountSegments(b.Obj)==FPDFPath_CountSegments(z.Obj));
     if(replica==null)continue;
     var q=Outline(z,height);if(q!=null){extra.Add(q);break;}
    }
   }
   if(extra.Count>0)art.Proof=new Art(extra,"独立标样",true,true);
   else if(!logoRegion.IsEmpty)art.Mode+=" · Logo 框内无完整填充轮廓";
  }
  return art;
 }
}
