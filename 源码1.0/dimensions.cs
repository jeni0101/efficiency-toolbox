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
 // Reject dimension assemblies after fixing the keyboard region. Draw-mode
 // flags are unreliable: even an open two-point rule may be marked filled.
 static void StripDimensions(List<Mark> list,Dictionary<string,int> counts,List<Mark> axes){
  var lines=list.Where(z=>!z.Fill && counts[z.Key]<=115 && FPDFPath_CountSegments(z.Obj)==2 &&
    Math.Min(z.W,z.H)<=4 && Math.Max(z.W,z.H)>6).ToList();
  var tips=list.Where(z=>z.Fill && z.W>=1 && z.H>=1 && z.W<=16 && z.H<=16 &&
    z.W<2.1f*z.H && z.H<2.1f*z.W && FPDFPath_CountSegments(z.Obj)<=14).ToList();
  var omit=new HashSet<Mark>();
  // Crosshair alignment guides, including black reprints. Require an
  // intersecting pair with short symmetric end ticks on both axes.
  foreach(var pen in axes.Where(z=>counts[z.Key]<=115).GroupBy(z=>z.Key)){
   var shortLines=pen.Where(z=>Math.Max(z.W,z.H)<=9).ToList();
   if(shortLines.Count<4)continue;
   var guides=new Dictionary<Mark,List<Mark>>();
   foreach(var axis in pen.Where(z=>Math.Max(z.W,z.H)>24)){
    bool horiz=axis.W>axis.H;
    float half=(horiz?axis.W-axis.H:axis.H-axis.W)/2;
    var ends=shortLines.Where(z=>(z.W>z.H)==horiz && Math.Abs(z.Index-axis.Index)<=6 &&
      Math.Abs(horiz?z.Y-axis.Y:z.X-axis.X)<.2 &&
      Math.Abs(Math.Abs(horiz?z.X-axis.X:z.Y-axis.Y)-half)<8).ToList();
    if(ends.Any(a=>ends.Any(b=>a!=b && Math.Abs(a.W-b.W)<.25 && Math.Abs(a.H-b.H)<.25 &&
      Math.Abs(horiz?a.X+b.X-2*axis.X:a.Y+b.Y-2*axis.Y)<3.8)))guides.Add(axis,ends);
   }
   foreach(var x in guides.Keys.Where(z=>z.W>z.H))
    foreach(var y in guides.Keys.Where(z=>z.H>z.W && Math.Abs(z.X-x.X)<2 && Math.Abs(z.Y-x.Y)<2)){
     omit.Add(x);omit.Add(y);omit.UnionWith(guides[x]);omit.UnionWith(guides[y]);
    }
  }
  foreach(var line in lines){
   bool horizontal=line.W>line.H;
   float half=(horizontal?line.W-line.H:line.H-line.W)/2;
   var ends=tips.Where(t=>t.Ink==line.Ink && Math.Abs(t.Index-line.Index)<=10 &&
     Math.Abs(horizontal?t.Y-line.Y:t.X-line.X)<.4 &&
     Math.Abs(Math.Abs(horizontal?t.X-line.X:t.Y-line.Y)-half)<=(horizontal?t.W:t.H)*.54+.2).ToList();
   foreach(var a in ends.Where(t=>horizontal?t.X<line.X:t.Y<line.Y)){
    var b=ends.FirstOrDefault(t=>(horizontal?t.X>line.X:t.Y>line.Y) &&
     Math.Abs(t.W-a.W)<.2 && Math.Abs(t.H-a.H)<.2 && FPDFPath_CountSegments(t.Obj)==FPDFPath_CountSegments(a.Obj) &&
     Math.Abs(horizontal?t.X+a.X-2*line.X:t.Y+a.Y-2*line.Y)<.5);
    if(b==null)continue;
    omit.Add(a);omit.Add(b);omit.Add(line);
    foreach(var tick in lines.Where(t=>t.Key==line.Key && Math.Abs(t.Index-line.Index)<=6 &&
     (t.W<t.H)==horizontal && Math.Abs(Math.Abs(horizontal?t.X-line.X:t.Y-line.Y)-half)<.4 &&
     Math.Abs(horizontal?t.Y-line.Y:t.X-line.X)<(horizontal?t.H:t.W)/2+.2))omit.Add(tick);
    break;
   }
  }
  // A second stroke on the mould drawing sometimes uses a different pen.
  // Require a matching CAD corner, or two arcs on the same indicator hole.
  var frame=list.Where(z=>!z.Fill && counts[z.Key]>800 && z.Neutral && z.W>3 && z.H>3).ToList();
  var arcs=list.Where(z=>!z.Fill && counts[z.Key]<=115 && z.Neutral && z.W>3 && z.H>3 &&
   (FPDFPath_CountSegments(z.Obj)==4 || FPDFPath_CountSegments(z.Obj)==7) &&
   FPDFPathSegment_GetType(FPDFPath_GetPathSegment(z.Obj,1))==1).ToList();
  foreach(var arc in arcs){
   if(frame.Any(t=>Math.Abs(t.X-arc.X)<.25 && Math.Abs(t.Y-arc.Y)<.25 && Math.Abs(t.W-arc.W)<.9 &&
      Math.Abs(t.H-arc.H)<.9 && FPDFPath_CountSegments(t.Obj)==FPDFPath_CountSegments(arc.Obj)))omit.Add(arc);
   if(Math.Abs(arc.W-2*arc.H)<.75 && arcs.Any(t=>t!=arc && Math.Abs(t.X-arc.X)<.2 && Math.Abs(t.Y-arc.Y)<.3 &&
      Math.Abs(t.W-arc.W)<.8 && Math.Abs(t.H-arc.H)<.55) &&
      frame.Any(t=>Math.Abs(t.X-arc.X)<.2 && Math.Abs(t.W-t.H)<.1 && Math.Abs(t.W-arc.W)<1.2 &&
      Math.Abs(Math.Abs(t.Y-arc.Y)-arc.H/2)<.4 && FPDFPath_CountSegments(t.Obj)==13))omit.Add(arc);
  }
  list.RemoveAll(omit.Contains);
 }
}
