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
 // A curved row can have more vertical travel than one key pitch. Recover the
 // connected set in page coordinates instead of straightening the lettering.
 static bool FollowKeys(List<Mark> anchors,ref float left,ref float top,ref float right,ref float bottom,ref float pitch){
  var ink=anchors.Where(z=>z.Neutral && z.W<30 && z.H<23 && z.H>.4).ToList();
  if(ink.Count<95 || ink.Count>4500)return false;
  var original=new RectangleF(left,top,right-left,bottom-top);
  int most=0;RectangleF best=RectangleF.Empty;float step=0;
  foreach(float d in new float[]{54,42,32,24,18,68}){
   var candidates=ink.Where(z=>z.H<d*.45f && z.W<d*.58f).ToList();
   var group=new int[candidates.Count];
   for(int i=0;i<group.Length;i++)group[i]=i;
   for(int i=0;i<group.Length;i++){
    Mark a=candidates[i];
    for(int j=i-1;j>=0;j--){
     Mark b=candidates[j];float dy=a.Y-b.Y;
     if(dy>d*1.64f)break;
     float dx=Math.Abs(a.X-b.X);
     if(dx*dx+dy*dy>d*d*2.70f)continue;
     int u=i,v=j;
     while(group[u]!=u)u=group[u];
     while(group[v]!=v)v=group[v];
     if(u!=v)group[u]=v;
    }
   }
   for(int i=0;i<group.Length;i++)while(group[i]!=group[group[i]])group[i]=group[group[i]];
   foreach(var component in Enumerable.Range(0,group.Length).GroupBy(j=>group[j])){
    var c=component.Select(j=>candidates[j]).ToList();
    if(c.Count<95 || c.Count<=most)continue;
    var box=RectangleF.FromLTRB(c.Min(z=>z.X),c.Min(z=>z.Y),c.Max(z=>z.X),c.Max(z=>z.Y));
    if(box.Width<10*d || box.Width>26*d || box.Height<4.0*d || box.Height>7.0*d || box.Width<box.Height*1.9)continue;
    // Require wide coverage at multiple depths, not just a line of technical notes.
    int cells=c.Select(z=>(int)((z.X-box.Left)/d)+100*(int)((z.Y-box.Top)/d)).Distinct().Count();
    if(cells<44 || c.GroupBy(z=>(int)((z.Y-box.Top)/d)).Count(r=>r.Max(z=>z.X)-r.Min(z=>z.X)>box.Width*.5)<4)continue;
    if(!original.IsEmpty){
     int inside=c.Count(z=>original.Contains(z.X,z.Y));
     if(inside<45 || c.Count-inside<Math.Max(22,c.Count*.12))continue;
    }
    most=c.Count;best=box;step=d;
   }
  }
  if(most==0)return false;
  best.Inflate(step*.28f,step*.26f);
  left=best.Left;top=best.Top;right=best.Right;bottom=best.Bottom;pitch=step;
  return true;
 }
}
