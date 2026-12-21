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
 // The page grid in technical drawings has paired vertical rails. The mirrored
 // row numbers sit between them. Verify both rails before dropping the frame.
 static bool StripFrame(List<Mark> list,List<RectangleF> rules,float width,float height){
  var rails=rules.Where(r=>r.Height>.76f*height && r.Width<2).ToList();
  var l=rails.Where(r=>r.Left<width*.075f).ToList();
  var rgt=rails.Where(r=>r.Right>width*.925f).ToList();
  var headers=rules.Where(r=>r.Width>width*.82f && r.Height<2 && r.Top<height*.10f).ToList();
  if(l.Count<2 || rgt.Count<2 || headers.Count<2)return false;
  float left=l.Max(r=>r.Right),right=rgt.Min(r=>r.Left),top=headers.Max(r=>r.Bottom);
  if(left-l.Min(r=>r.Left)<3 || rgt.Max(r=>r.Right)-right<3)return false;
  var sides=list.Where(z=>z.Fill && z.X<left).ToList();
  if(sides.Count(a=>list.Any(b=>b.Fill && b.X>right && Math.Abs(a.Y-b.Y)<2 &&
    Math.Abs(a.H-b.H)<.6f && Math.Abs(a.W-b.W)<.6f))<3)return false;
  list.RemoveAll(z=>z.X<=left || z.X>=right || z.Y<=top);
  return true;
 }
 // A remote block of dimensions can extend the row medians across a second
 // product. Only prune a side if the opposite side is a populated keyboard.
 static void TrimSideNotes(List<Mark> list,float top,float bottom,float pitch,ref float left,ref float right){
  float lo=left,hi=right;
  var v=list.Where(z=>z.Fill && z.Y>=top && z.Y<=bottom && z.X>=lo && z.X<=hi).OrderBy(z=>z.X).ToArray();
  if(v.Length<80)return;
  float unit=Math.Max(12,Math.Min(85,Math.Max(pitch,(bottom-top)/6f)));
  for(int i=1;i<v.Length;i++){
   float gap=v[i].X-v[i].W/2-v[i-1].X-v[i-1].W/2;
   if(gap<unit*3.25f)continue;
   bool suffix=i>=v.Length*.76 && v[i-1].X-v[0].X>unit*9;
   bool prefix=i<=v.Length*.24 && v.Last().X-v[i].X>unit*9;
   if(!suffix && !prefix)continue;
   var small=suffix?v.Skip(i):v.Take(i);
   if(small.Max(z=>z.Y)-small.Min(z=>z.Y)>unit*3.7f && gap<unit*5.5f)continue;
   if(suffix)right=Math.Min(right,v[i-1].X+unit*.9f);
   else left=Math.Max(left,v[i].X-unit*.9f);
  }
 }
 // Identify a tall, solid slider aperture on an indicator panel. The adjacent
 // two stacked switch labels must be present to avoid removing numeral glyphs.
 static bool Slider(Mark z,List<Mark> all,Dictionary<int,RectangleF> plates){
  if(!z.Fill || !z.White || z.H<15 || z.H<z.W*1.64 || z.W<6 || FPDFPath_CountSegments(z.Obj)>24)return false;
  foreach(var p in plates){
   var rect=p.Value;
   if(p.Key>z.Index || !rect.Contains(z.X,z.Y) || z.H<.45f*rect.Height || z.W>.19f*rect.Width)continue;
   var nearby=all.Where(a=>a.Fill && a.White && a.H<z.H*.32f && rect.Contains(a.X,a.Y) &&
    Math.Abs(a.X-z.X)>z.W*.5f && Math.Abs(a.X-z.X)<z.W*1.65f).ToList();
   if(nearby.Count>=3 && nearby.Min(a=>a.Y)<z.Y-z.H*.12f && nearby.Max(a=>a.Y)>z.Y+z.H*.12f)return true;
  }
  return false;
 }
}
