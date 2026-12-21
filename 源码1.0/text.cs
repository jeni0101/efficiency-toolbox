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
 [DllImport("pdfium.dll")] static extern IntPtr FPDFText_LoadPage(IntPtr page);
 [DllImport("pdfium.dll")] static extern void FPDFText_ClosePage(IntPtr t);
 [DllImport("pdfium.dll")] static extern int FPDFText_CountChars(IntPtr t);
 [DllImport("pdfium.dll")] static extern uint FPDFText_GetUnicode(IntPtr t,int pos);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFText_GetTextObject(IntPtr t,int pos);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFTextObj_GetFont(IntPtr obj);
 [DllImport("pdfium.dll")] static extern int FPDFFont_GetIsEmbedded(IntPtr f);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFFont_GetGlyphPath(IntPtr font,uint glyph,float size);
 [DllImport("pdfium.dll")] static extern int FPDFGlyphPath_CountGlyphSegments(IntPtr path);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFGlyphPath_GetGlyphPathSegment(IntPtr path,int j);
 [DllImport("pdfium.dll")] static extern int FPDFText_GetCharBox(IntPtr tp,int i,out double left,out double right,out double bottom,out double top);
 static void AddKeyText(IntPtr page,float height,List<GraphicsPath> paths,List<Mark> marks){
  if(FPDFPage_GetRotation(page)!=0)return;
  var area=paths.Select(p=>p.GetBounds()).Aggregate(RectangleF.Union);
  var tp=FPDFText_LoadPage(page);if(tp==IntPtr.Zero)return;
  try{
   var palette=new HashSet<uint>();
   foreach(var m in marks.Where(z=>z.Fill && !z.Neutral)){
    uint r,g,b,a;
    if(FPDFPageObj_GetFillColor(m.Obj,out r,out g,out b,out a)!=0)palette.Add((r<<16)+(g<<8)+b);
   }
   int count=FPDFText_CountChars(tp);
   for(int i=0;i<count;i++){
    uint ch=FPDFText_GetUnicode(tp,i);if(ch<33 || ch>126)continue;
    double l,r,b,t;
    if(FPDFText_GetCharBox(tp,i,out l,out r,out b,out t)==0)continue;
    var rect=RectangleF.FromLTRB((float)l,height-(float)t,(float)r,height-(float)b);
    if(!area.Contains(rect) || rect.Height<1 || rect.Height>14 || rect.Width<.15)continue;
    var o=FPDFText_GetTextObject(tp,i);if(o==IntPtr.Zero)continue;
    uint red,green,blue,alpha;
    if(FPDFPageObj_GetFillColor(o,out red,out green,out blue,out alpha)==0 ||
       !palette.Contains((red<<16)+(green<<8)+blue) || alpha<128)continue;
    var f=FPDFTextObj_GetFont(o);if(f==IntPtr.Zero || FPDFFont_GetIsEmbedded(f)!=1)continue;
    var glyph=FPDFFont_GetGlyphPath(f,ch,1);if(glyph==IntPtr.Zero)continue;
    int n=FPDFGlyphPath_CountGlyphSegments(glyph);if(n<3 || n>6000)continue;
    var points=new V[n];var types=new byte[n];
    for(int j=0;j<n;j++){
     var seg=FPDFGlyphPath_GetGlyphPathSegment(glyph,j);float x,y;
     FPDFPathSegment_GetPoint(seg,out x,out y);points[j]=new V(x,-y);
     int type=FPDFPathSegment_GetType(seg);
     types[j]=(byte)(type==2?0:type==1?3:1);
     if(FPDFPathSegment_GetClose(seg)!=0)types[j]|=128;
    }
    var path=new GraphicsPath(points,types,FillMode.Winding);
    var old=path.GetBounds();
    if(old.Width<=0 || old.Height<=0){path.Dispose();continue;}
    float sx=rect.Width/old.Width,sy=rect.Height/old.Height;
    if(sx<.55*sy || sx>1.75*sy){path.Dispose();continue;}
    using(var move=new Matrix(sx,0,0,sy,rect.X-old.X*sx,rect.Y-old.Y*sy))path.Transform(move);
    paths.Add(path);
   }
  }finally{FPDFText_ClosePage(tp);}
 }
}
