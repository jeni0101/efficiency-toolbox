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

// ============================================================================
// PDF Client Artwork Logo Detection (Extractor Domain)
// ----------------------------------------------------------------------------
// Strictly handles customer/client logos embedded inside engineering PDFs.
// Completely decoupled from the Toolbox product brand mark (see UiTheme.BuildProductBrandMark
// and IconGeoProductBrand in Theme.cs / theme.xaml).
// ============================================================================
static partial class Pdf {
 static class ClientLogoDetector {
  public static void MergeOverprints(List<Mark> marks,List<GraphicsPath> paths,HashSet<int> match){
   Brand.MergeOverprints(marks,paths,match);
  }
  public static HashSet<int> FindClientLogoMarks(List<Mark> marks,List<Mark> all,float top,float bottom,float left,float right){
   return Brand.Find(marks,all,top,bottom,left,right);
  }
 }

 static class Brand {
  static RectangleF Box(Mark z){return new RectangleF(z.X-z.W/2,z.Y-z.H/2,z.W,z.H);}
  static bool Compact(List<Mark> marks){
   if(marks.Count<4)return false;
   var box=marks.Select(Box).Aggregate(RectangleF.Union);
   if(box.Width<36 || box.Width>195 || box.Height<6 || box.Height>43 || box.Width<box.Height*1.55f)return false;
   float end=box.Left;
   foreach(var r in marks.Select(Box).OrderBy(z=>z.Left)){
    if(r.Left-end>(marks.Any(m=>m.H>24 && FPDFPath_CountSegments(m.Obj)>70)?16:9))return false;
    end=Math.Max(end,r.Right);
   }
   return true;
  }
  // A geometric wordmark may contain only quadrilaterals. Validate its
  // translated vertices against the proof and count each overprint once.
  static bool Twins(Mark a,Mark b){
   int n=FPDFPath_CountSegments(a.Obj);
   if(n>24 || n!=FPDFPath_CountSegments(b.Obj) || Math.Abs(a.W-b.W)>.09 || Math.Abs(a.H-b.H)>.09)return false;
   Matrix6 u,v;
   if(FPDFPageObj_GetMatrix(a.Obj,out u)==0 || FPDFPageObj_GetMatrix(b.Obj,out v)==0)return false;
   u=Chain(a.Parent,u);v=Chain(b.Parent,v);
   for(int j=0;j<n;j++){
    var s=FPDFPath_GetPathSegment(a.Obj,j);var t=FPDFPath_GetPathSegment(b.Obj,j);
    float x,y,p,q;
    if(FPDFPathSegment_GetType(s)!=FPDFPathSegment_GetType(t) ||
       FPDFPathSegment_GetPoint(s,out x,out y)==0 || FPDFPathSegment_GetPoint(t,out p,out q)==0)return false;
    if(Math.Abs((x*u.a+y*u.c+u.e-a.X)-(p*v.a+q*v.c+v.e-b.X))>.09 ||
       Math.Abs((x*u.b+y*u.d+u.f+a.Y)-(p*v.b+q*v.d+v.f+b.Y))>.09)return false;
   }
   return true;
  }
  static bool Geometric(List<Mark> group,ILookup<int,Mark> outside){
   var unique=new List<Mark>();
   foreach(var z in group){
    if(!unique.Any(b=>Math.Abs(z.X-b.X)<.22 && Math.Abs(z.Y-b.Y)<.22 && Twins(z,b)))unique.Add(z);
   }
   if(!Compact(unique) || unique.Max(z=>z.H)<10 || unique.Any(z=>z.Ink!=unique[0].Ink) ||
      unique.Select(z=>new {W=Math.Round(z.W,1),H=Math.Round(z.H,1)}).Distinct().Count()<2)return false;
   var first=unique.OrderByDescending(z=>z.W*z.H).First();
   foreach(var copy in outside[FPDFPath_CountSegments(first.Obj)].Where(b=>Twins(first,b))){
    float dx=copy.X-first.X,dy=copy.Y-first.Y;
    if(unique.All(z=>outside[FPDFPath_CountSegments(z.Obj)].Any(b=>
      Math.Abs(b.X-z.X-dx)<.22 && Math.Abs(b.Y-z.Y-dy)<.22 && Twins(z,b))))return true;
   }
   return false;
  }
  public static void MergeOverprints(List<Mark> marks,List<GraphicsPath> paths,HashSet<int> match){
   if(match.Count<4)return;
   var kept=new List<int>();
   foreach(int i in match.OrderBy(x=>x)){
    var a=marks[i];
    if(!a.Fill || !kept.Any(j=>marks[j].Fill && a.Ink==marks[j].Ink &&
      Math.Abs(marks[j].X-a.X)<.2 && Math.Abs(marks[j].Y-a.Y)<.2 && Twins(a,marks[j])))kept.Add(i);
   }
   if(kept.Count==match.Count)return;
   var omit=new HashSet<int>(match.Except(kept));
   match.Clear();
   foreach(int i in kept)match.Add(i-omit.Count(j=>j<i));
   foreach(int j in omit.OrderByDescending(x=>x)){marks.RemoveAt(j);paths[j].Dispose();paths.RemoveAt(j);}
  }
  public static HashSet<int> Find(List<Mark> marks,List<Mark> all,float top,float bottom,float left,float right){
   // An engineering sheet often repeats the client logo outside the keyboard with dimensions.
   // Verify a rigid translation of multiple matching contours, not just a word or color.
   var outside=all.Where(z=>z.Fill && (z.Y>bottom+12 || z.Y<top-12 || z.X<left-12 || z.X>right+12))
    .ToLookup(z=>FPDFPath_CountSegments(z.Obj));
   var votes=new Dictionary<long,List<Mark>>();
   foreach(var a in marks.Where(z=>z.Fill)){
    int count=FPDFPath_CountSegments(a.Obj);
    foreach(var b in outside[count]){
     if(Math.Abs(b.W-a.W)>.18 || Math.Abs(b.H-a.H)>.18)continue;
     double dx=b.X-a.X,dy=b.Y-a.Y;
     for(int step=0;step<2;step++){
      long k=((long)Math.Round(dx+step*.5)*100000+(long)Math.Round(dy+step*.5))*2+step;
      List<Mark> group;
      if(!votes.TryGetValue(k,out group))votes[k]=group=new List<Mark>();
      if(!group.Contains(a))group.Add(a);
     }
    }
   }
   var ids=new HashSet<int>();
   foreach(var candidate in votes.Values.OrderByDescending(z=>z.Count)){
    if(candidate.Count<4)break;
    if(candidate.Any(m=>ids.Contains(m.Index)) || !Compact(candidate))continue;
    if(candidate.Select(z=>FPDFPath_CountSegments(z.Obj)).Distinct().Count()<3 && !Geometric(candidate,outside))continue;
    var box=candidate.Select(Box).Aggregate(RectangleF.Union);
    box.Inflate(.65f,.65f);
    foreach(var z in marks)if(box.Contains(Box(z)))ids.Add(z.Index);
   }
   // A distinctive, isolated client mark in the long spacebar can appear without a separate proof.
   if(ids.Count==0){
    float x0=marks.Min(a=>a.X),width=marks.Max(a=>a.X)-x0;
    var island=marks.Where(a=>a.Fill && a.Y>bottom-48 && a.X>x0+205 && a.X<x0+Math.Min(525,width*.69)).ToList();
    if(island.Count>=7 && Compact(island) && island.Any(z=>z.H>=12 || z.W>14)
     && island.Select(z=>FPDFPath_CountSegments(z.Obj)).Distinct().Count()>=5){
      foreach(var z in island)ids.Add(z.Index);
    }
   }
   return new HashSet<int>(Enumerable.Range(0,marks.Count).Where(i=>ids.Contains(marks[i].Index)));
  }
 }
}
