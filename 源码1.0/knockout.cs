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


using Media=System.Windows.Media;
using Point2=System.Windows.Point;
static partial class Pdf {
 // All consumers use the same vector result, including transparent exports.
 static Media.StreamGeometry Shape(GraphicsPath p){
  var g=new Media.StreamGeometry{FillRule=p.FillMode==FillMode.Winding?Media.FillRule.Nonzero:Media.FillRule.EvenOdd};
  var q=p.PathPoints.Select(v=>new Point2(v.X,v.Y)).ToArray();var t=p.PathTypes;
  using(var ctx=g.Open()){
   for(int i=0;i<q.Length;i++){
    switch(t[i]&7){
     case 0:ctx.BeginFigure(q[i],true,true);break;
     case 1:ctx.LineTo(q[i],true,false);break;
     case 3:ctx.BezierTo(q[i],q[i+1],q[i+2],true,false);i+=2;break;
    }
   }
  }
  g.Freeze();return g;
 }
 static V Pos(Point2 p){return new V((float)p.X,(float)p.Y);}
 static GraphicsPath Subtract(GraphicsPath source,Media.Geometry cutter){
  const double tol=.001;
  var a=Shape(source);
  var detail=a.FillContainsWithDetail(cutter,tol,Media.ToleranceType.Absolute);
  if(detail==Media.IntersectionDetail.Empty)return source;
  var diff=Media.Geometry.Combine(a,cutter,Media.GeometryCombineMode.Exclude,null,tol,Media.ToleranceType.Absolute);
  var result=new GraphicsPath(FillMode.Alternate);
  foreach(var f in diff.GetFlattenedPathGeometry(tol,Media.ToleranceType.Absolute).Figures){
   var points=new List<V>{Pos(f.StartPoint)};
   foreach(var seg in f.Segments){
    var line=seg as Media.LineSegment;
    if(line!=null)points.Add(Pos(line.Point));
    var poly=seg as Media.PolyLineSegment;
    if(poly!=null)points.AddRange(poly.Points.Select(Pos));
   }
   if(points.Count>=3)result.AddPolygon(points.ToArray());
  }
  source.Dispose();
  if(result.PointCount>=3)return result;
  result.Dispose();return null;
 }
 static void Knockouts(List<GraphicsPath> paths,List<Mark> marks){
  // Keep white legends on dark panels. Only a white overprint enclosed by an
  // earlier ink object acts as a knockout. Later ink islands are untouched.
  for(int j=0;j<marks.Count;j++){
   var white=marks[j];if(!white.White || !white.Fill)continue;
   var cut=paths[j].GetBounds();
   bool enclosed=false;
   for(int i=0;i<j;i++){
    var m=marks[i];
    if(m.White || !m.Fill || m.W*m.H<white.W*white.H*1.05f)continue;
    var box=new RectangleF(m.X-m.W/2,m.Y-m.H/2,m.W,m.H);
    box.Inflate(.02f,.02f);
    if(box.Contains(cut)){enclosed=true;break;}
   }
   if(!enclosed)continue;
   var mask=Shape(paths[j]);
   for(int i=0;i<j;i++){
    if(paths[i]==null || marks[i].White || !cut.IntersectsWith(paths[i].GetBounds()))continue;
    paths[i]=Subtract(paths[i],mask);
   }
   paths[j].Dispose();paths[j]=null;
  }
  for(int i=paths.Count-1;i>=0;i--)if(paths[i]==null){paths.RemoveAt(i);marks.RemoveAt(i);}
 }
}
