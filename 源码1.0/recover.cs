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
 // Recover glyph contours even when the same CAD layer also draws the caps.
 sealed class Part {
  public Poly P=new Poly();
  public List<byte> T=new List<byte>();
  public V A {get{return P[0];}}
  public V B {get{return P[P.Count-1];}}
  public void Reverse(){
   P.Reverse();T.RemoveAt(0);T.Reverse();T.Insert(0,0);
  }
  public void Append(Part b){
   P.AddRange(b.P.Skip(1));T.AddRange(b.T.Skip(1));
  }
  public Part Link;
  public Part Root(){var r=this;while(r.Link!=null)r=r.Link;if(r!=this)Link=r;return r;}
 }
 static double Gap(V a,V b){double x=a.X-b.X,y=a.Y-b.Y;return x*x+y*y;}
 static IEnumerable<Part> Fragments(Mark z,float height){
  Matrix6 m;if(FPDFPageObj_GetMatrix(z.Obj,out m)==0)yield break;
  m=Chain(z.Parent,m);
  Part part=null;
  int n=FPDFPath_CountSegments(z.Obj);
  for(int i=0;i<n;i++){
   var s=FPDFPath_GetPathSegment(z.Obj,i);float x,y;
   if(FPDFPathSegment_GetPoint(s,out x,out y)==0)yield break;
   int t=FPDFPathSegment_GetType(s);
   if(t==2 || part==null){
    if(part!=null && part.P.Count>1)yield return part;
    part=new Part();
   }
   part.P.Add(new V(x*m.a+y*m.c+m.e,height-(x*m.b+y*m.d+m.f)));
   part.T.Add((byte)(t==2?0:t==1?3:1));
   if(FPDFPathSegment_GetClose(s)!=0 && Gap(part.A,part.B)>.000001){part.P.Add(part.A);part.T.Add(1);}
  }
  if(part!=null && part.P.Count>1)yield return part;
 }
 static List<Part> WithoutCaps(List<Part> parts){
  // Connected shells measure a full key or more. Remove them before
  // bridging gaps so that a corner cannot turn into a filled triangle.
  var sorted=parts.SelectMany(p=>new[]{Tuple.Create(p.A,p),Tuple.Create(p.B,p)}).OrderBy(u=>u.Item1.X).ToArray();
  for(int i=0;i<sorted.Length;i++){
   var a=sorted[i];
   for(int j=i-1;j>=0 && a.Item1.X-sorted[j].Item1.X<.026;j--){
    var b=sorted[j];if(Gap(a.Item1,b.Item1)>.00065)continue;
    var x=a.Item2.Root();var y=b.Item2.Root();
    if(x!=y)x.Link=y;
   }
  }
  var kept=new List<Part>();
  foreach(var g in parts.GroupBy(t=>t.Root())){
   var box=Curves.Box(g.SelectMany(t=>t.P));
   if(box.Height>21 || box.Width>44 || box.Width<.05 || box.Height<.05)continue;
   if(g.Count()==1 && Gap(g.First().A,g.First().B)>.09)continue;
   kept.AddRange(g);
  }
  return kept;
 }
 static List<GraphicsPath> Loops(IEnumerable<Mark> group,float height,bool cad){
  var parts=group.SelectMany(m=>Fragments(m,height)).ToList();
  if(parts.Count>12000)return new List<GraphicsPath>();
  if(cad)parts=WithoutCaps(parts);
  var paths=new List<GraphicsPath>();
  foreach(double tolerance in new[]{.004,.015,.052,.13,.27,.48,.65}){
   var next=new List<Part>();
   parts=parts.OrderBy(p=>p.P.Count).ToList();
   double tol=tolerance*tolerance;
   while(parts.Count>0){
    var a=parts.Last();parts.RemoveAt(parts.Count-1);
    while(Gap(a.A,a.B)>tol){
     int pick=-1;bool rev=false;double best=tol;
     for(int j=parts.Count-1;j>=0;j--){
      var b=parts[j];
      double start=Gap(a.B,b.A),end=Gap(a.B,b.B),d=Math.Min(start,end);
      if(d>best || (pick>=0 && d<.00001 && best<.00001))continue;
      best=d;rev=end<start;pick=j;
     }
     if(pick<0)break;
     var z=parts[pick];parts.RemoveAt(pick);
     if(rev)z.Reverse();a.Append(z);
    }
    if(Gap(a.A,a.B)>tol){next.Add(a);continue;}
    if(a.P.Count<3)continue;
    var box=Curves.Box(a.P);
    if(box.Width<.06 || box.Height<.06 || box.Width>60 || box.Height>23)continue;
    var p=new GraphicsPath(a.P.ToArray(),a.T.ToArray(),FillMode.Alternate);
    p.CloseFigure();paths.Add(p);
   }
   parts=next;
   if(parts.Count==0)break;
  }
  return paths;
 }
 static List<GraphicsPath> CombineHoles(List<GraphicsPath> paths){
  var output=new List<GraphicsPath>();
  foreach(var path in paths.OrderByDescending(p=>p.GetBounds().Width*p.GetBounds().Height)){
   var b=path.GetBounds();
   var host=output.FirstOrDefault(p=>p.GetBounds().Contains(b) && p.IsVisible(path.PathPoints[0]));
   if(host==null)output.Add(path);
   else{host.AddPath(path,false);path.Dispose();}
  }
  return output;
 }
 [ThreadStatic] static string sheetNote;
 static bool ProfileSheet(List<Mark> strokes,List<Mark> fills){
  if(strokes.Count(z=>z.ColorLine && z.Pen>.42)<700)return false;
  // Repeated grey row codes on an alternate keycap/fixture drawing.
  var labels=fills.Where(z=>z.Neutral && z.Tone>80 && z.Tone<190 && z.W>.3 && z.H>1 && z.H<8).ToList();
  if(labels.Count<220)return false;
  return labels.GroupBy(z=>new {z.Ink,N=FPDFPath_CountSegments(z.Obj),W=Math.Round(z.W),H=Math.Round(z.H)})
    .Count(g=>g.Count()>=25 && g.Max(z=>z.X)-g.Min(z=>z.X)>350)>=3;
 }
 static Art Reconstruct(List<Mark> strokes,List<Mark> fills,float height,RectangleF roi,RectangleF logo){
  var pens=strokes.GroupBy(z=>z.Key).Where(g=>g.Count()>=70).ToList();
  bool mixed=fills.Count(z=>!z.Neutral && z.W<16 && z.H<16)>95;
  foreach(var pen in pens.OrderByDescending(g=>g.First().ColorLine)){
   var style=pen.First();
   bool cad=style.Neutral;
   if(cad && (!mixed || style.Pen>.61 || pen.Count()<1500))continue;
   if(!cad && (style.Pen<.42 || pen.Count()<700))continue;
   var loops=Loops(pen,height,cad);
   var boxes=loops.Select(p=>p.GetBounds()).Where(b=>b.Height>3 && b.Width>.5).OrderBy(b=>b.Top).ToList();
   var rows=new List<List<RectangleF>>();
   foreach(var b in boxes){
    if(rows.Count==0 || b.Top-rows.Last().First().Top>13)rows.Add(new List<RectangleF>());
    rows.Last().Add(b);
   }
   var bands=rows.Where(g=>g.Count>=7 && g.Max(r=>r.Right)-g.Min(r=>r.Left)>360).ToList();
   var run=new List<List<RectangleF>>();
   foreach(var row in bands){
    var seq=new List<List<RectangleF>>{row};
    foreach(var other in bands){
     var gap=Median(other.Select(r=>r.Top))-Median(seq.Last().Select(r=>r.Top));
     if(gap>38 && gap<80)seq.Add(other);
    }
    if(seq.Count>run.Count)run=seq;
   }
   if(run.Count<5 || run.Count>7 || loops.Count<95){foreach(var p in loops)p.Dispose();continue;}
   var area=run.SelectMany(g=>g).Aggregate(RectangleF.Union);
   area.Inflate(39,8);area.Height+=26;
   if(!roi.IsEmpty)area.Intersect(roi);
   loops.RemoveAll(p=>{var r=p.GetBounds();
    if(area.Contains(r) && (!cad || run.Any(g=>Math.Abs(g.First().Top+6-(r.Top+r.Height/2))<14)))return false;p.Dispose();return true;});
   if(loops.Count<75){foreach(var p in loops)p.Dispose();continue;}
   var output=CombineHoles(loops);
   if(!cad){
    foreach(var aux in pens.Where(g=>g.Key!=pen.Key && g.First().ColorLine && g.First().Pen>=.42 && g.Count()<700))
     output.AddRange(CombineHoles(Loops(aux.Where(z=>area.Contains(z.X,z.Y)),height,false)));
   }
   var legend=fills.Where(z=>area.Contains(z.X,z.Y) && z.W<38 && z.H<23 && (!cad || !z.Neutral)).ToList();
   var extra=new List<GraphicsPath>();var marks=new List<Mark>();
   foreach(var z in legend){
    var path=Outline(z,height);if(path!=null){extra.Add(path);marks.Add(z);}
   }
   Knockouts(extra,marks);
   var ids=new HashSet<int>();
   if(logo.IsEmpty && marks.Count>=4){
    var matches=Brand.Find(marks,fills,area.Top,area.Bottom,area.Left,area.Right);
    foreach(int i in matches)ids.Add(output.Count+i);
   }
   output.AddRange(extra);
   // Filled media glyphs may be accompanied by strokes such as the
   // separators between the OS legends or the battery outline.
   foreach(var z in strokes.Where(z=>area.Contains(z.X,z.Y) && z.Pen>.45 && z.Pen<.8 && z.W<32 && z.H<12 &&
      !pens.Any(g=>g.Key==z.Key) && legend.Any(a=>(a.Ink==z.Ink || (!a.Neutral && !z.Neutral && z.Rule!=0 && z.H<2 && z.W>10)) && Math.Abs(a.X-z.X)<16 && Math.Abs(a.Y-z.Y)<12))){
    var path=Outline(z,height);if(path!=null)output.Add(path);
   }
   if(!logo.IsEmpty){
    for(int i=0;i<output.Count;i++){
     var r=output[i].GetBounds();
     if(logo.Contains(r.Left+r.Width/2,r.Top+r.Height/2))ids.Add(i);
    }
    if(ids.Count>output.Count-40){foreach(var p in output)p.Dispose();throw new Exception("Logo 选区过大，请重新框选");}
   }
   var art=new Art(output,"描边与填充 · "+run.Count+" 行",true,false,ids);
   if(!logo.IsEmpty && ids.Count==0){
    var proof=new List<GraphicsPath>();
    foreach(var z in fills.Where(t=>logo.Contains(new RectangleF(t.X-t.W/2,t.Y-t.H/2,t.W,t.H)))){
     var path=Outline(z,height);if(path!=null)proof.Add(path);
    }
    if(proof.Count>0)art.Proof=new Art(proof,"独立标样",true,true);
    else art.Mode+=" · Logo 框内无完整轮廓";
   }
   return art;
  }
  return null;
 }
}
