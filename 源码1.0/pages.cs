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


class Selection {
 public RectangleF Keys,Logo;
 public Cut[][] Omit=new Cut[0][];
}
// Original pre-split index plus a coordinate check against stale selections.
struct Cut {
 public int Id;
 public float X,Y;
 public Cut(int id,RectangleF r,RectangleF origin){
  Id=id;X=origin.X+r.X+r.Width/2;Y=origin.Y+r.Y+r.Height/2;
 }
}
static partial class Pdf {
 [DllImport("pdfium.dll")] static extern float FPDF_GetPageWidthF(IntPtr p);
 [DllImport("pdfium.dll")] static extern int FPDFFormObj_CountObjects(IntPtr o);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFFormObj_GetObject(IntPtr o,int i);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFBitmap_Create(int w,int h,int alpha);
 [DllImport("pdfium.dll")] static extern void FPDFBitmap_Destroy(IntPtr bmp);
 [DllImport("pdfium.dll")] static extern void FPDFBitmap_FillRect(IntPtr bmp,int x,int y,int w,int h,uint rgba);
 [DllImport("pdfium.dll")] static extern void FPDF_RenderPageBitmap(IntPtr bmp,IntPtr p,int x,int y,int w,int h,int rotation,int flags);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bmp);
 [DllImport("pdfium.dll")] static extern int FPDFBitmap_GetStride(IntPtr bmp);
 [StructLayout(LayoutKind.Sequential)]struct PageBox{public float left,top,right,bottom;}
 [DllImport("pdfium.dll")] static extern int FPDF_GetPageBoundingBox(IntPtr p,out PageBox b);
 public static System.Windows.Media.Imaging.BitmapSource Preview(IntPtr p,int limit){
  double w=FPDF_GetPageWidthF(p),h=FPDF_GetPageHeightF(p),k=limit/Math.Max(w,h);
  int x=Math.Max(1,(int)Math.Round(w*k)),y=Math.Max(1,(int)Math.Round(h*k));
  var bmp=FPDFBitmap_Create(x,y,0);
  if(bmp==IntPtr.Zero)throw new Exception("原页预览内存不足");
  try{
   FPDFBitmap_FillRect(bmp,0,0,x,y,0xffffffff);
   FPDF_RenderPageBitmap(bmp,p,0,0,x,y,0,0);
   int stride=FPDFBitmap_GetStride(bmp);
   var pic=System.Windows.Media.Imaging.BitmapSource.Create(x,y,96,96,System.Windows.Media.PixelFormats.Bgr32,null,FPDFBitmap_GetBuffer(bmp),stride*y,stride);
   pic.Freeze();return pic;
  }finally{FPDFBitmap_Destroy(bmp);}
 }
 static Matrix6 Chain(Matrix6 p,Matrix6 t){
  return new Matrix6{a=p.a*t.a+p.c*t.b,b=p.b*t.a+p.d*t.b,c=p.a*t.c+p.c*t.d,d=p.b*t.c+p.d*t.d,e=p.a*t.e+p.c*t.f+p.e,f=p.b*t.e+p.d*t.f+p.f};
 }
 static Matrix6 PageMatrix(IntPtr p){
  PageBox b;FPDF_GetPageBoundingBox(p,out b);
  switch(FPDFPage_GetRotation(p)){
   case 1:return new Matrix6{c=1,b=-1,e=-b.bottom,f=b.right};
   case 2:return new Matrix6{a=-1,d=-1,e=b.right,f=b.top};
   case 3:return new Matrix6{c=-1,b=1,e=b.top,f=-b.left};
   default:return new Matrix6{a=1,d=1,e=-b.left,f=-b.bottom};
  }
 }
 static IEnumerable<KeyValuePair<IntPtr,Matrix6>> Objects(IntPtr parent,Matrix6 map,int depth=0){
  int n=depth==0?FPDFPage_CountObjects(parent):FPDFFormObj_CountObjects(parent);
  for(int i=0;i<n;i++){
   var o=depth==0?FPDFPage_GetObject(parent,i):FPDFFormObj_GetObject(parent,i);
   int type=FPDFPageObj_GetType(o);
   if(type==2)yield return new KeyValuePair<IntPtr,Matrix6>(o,map);
   if(type==5 && depth<12){
    Matrix6 m;if(FPDFPageObj_GetMatrix(o,out m)==0)continue;
    foreach(var v in Objects(o,Chain(map,m),depth+1))yield return v;
   }
  }
 }
 static RectangleF Region(RectangleF r,IntPtr p){
  float w=FPDF_GetPageWidthF(p),h=FPDF_GetPageHeightF(p);
  return new RectangleF(r.X*w,r.Y*h,r.Width*w,r.Height*h);
 }
 static string Reason(IntPtr p,string file){
  int n=FPDFPage_CountObjects(p),images=0,text=0,filled=0;
  for(int i=0;i<n;i++){
   var o=FPDFPage_GetObject(p,i);
   int t=FPDFPageObj_GetType(o),m,s;
   if(t==1)text++;
   if(t==3)images++;
   if(t==2 && FPDFPath_GetDrawMode(o,out m,out s)!=0 && m!=0 && s==0)filled++;
  }
  if(filled<65 && n>8000 && Regex.IsMatch(Path.GetFileName(file),"爆炸图|拆解图|分解图"))return "拆解图未找到正面键位，请换用键帽文版";
  if(n>8000 && filled<40)return "未找到正面键位，请检查是否为结构线稿";
  if(images>0 && filled<30)return "可能为图片页，请使用转曲矢量 PDF";
  if(text>85 && filled<65)return "文字可能未转曲，请转曲后重试";
  if(filled<40)return "缺少键帽字形，请检查是否为正面文版";
  return "未定位到键盘行，可在原页框选键位";
 }
}
