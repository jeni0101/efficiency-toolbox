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
 [StructLayout(LayoutKind.Sequential)]
 struct Matrix6 { public float a,b,c,d,e,f; }
 [DllImport("pdfium.dll")] static extern void FPDF_InitLibrary();
 [DllImport("pdfium.dll")] static extern void FPDF_DestroyLibrary();
 [DllImport("pdfium.dll")] static extern IntPtr FPDF_LoadMemDocument64(IntPtr data,UIntPtr size,IntPtr password);
 [DllImport("pdfium.dll")] static extern void FPDF_CloseDocument(IntPtr doc);
 [DllImport("pdfium.dll")] static extern int FPDF_GetPageCount(IntPtr doc);
 [DllImport("pdfium.dll")] static extern IntPtr FPDF_LoadPage(IntPtr doc,int index);
 [DllImport("pdfium.dll")] static extern void FPDF_ClosePage(IntPtr p);
 [DllImport("pdfium.dll")] static extern float FPDF_GetPageHeightF(IntPtr p);
 [DllImport("pdfium.dll")] static extern int FPDFPage_GetRotation(IntPtr p);
 [DllImport("pdfium.dll")] static extern int FPDFPage_CountObjects(IntPtr p);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFPage_GetObject(IntPtr p,int index);
 [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetType(IntPtr obj);
 [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetMatrix(IntPtr obj,out Matrix6 matrix);
 [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetFillColor(IntPtr o,out uint r,out uint g,out uint b,out uint a);
 [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetStrokeColor(IntPtr o,out uint r,out uint g,out uint b,out uint a);
 [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetStrokeWidth(IntPtr o,out float w);
 [DllImport("pdfium.dll")] static extern int FPDFPath_GetDrawMode(IntPtr o,out int mode,out int stroke);
 [DllImport("pdfium.dll")] static extern int FPDFPath_CountSegments(IntPtr o);
 [DllImport("pdfium.dll")] static extern IntPtr FPDFPath_GetPathSegment(IntPtr o,int j);
 [DllImport("pdfium.dll")] static extern int FPDFPathSegment_GetPoint(IntPtr s,out float x,out float y);
 [DllImport("pdfium.dll")] static extern int FPDFPathSegment_GetType(IntPtr s);
 [DllImport("pdfium.dll")] static extern int FPDFPathSegment_GetClose(IntPtr s);
 public static void Process(string file,int selected,bool smooth,Action<int,Art> export,Action<int,string> skipped,Dictionary<int,Selection> regions=null,Action<int,IntPtr,Art,string> preview=null) {
  lock(typeof(Pdf)){
  byte[] bytes=File.ReadAllBytes(file);
  var pin=GCHandle.Alloc(bytes,GCHandleType.Pinned);
  IntPtr doc=IntPtr.Zero;
  FPDF_InitLibrary();
  try {
   doc=FPDF_LoadMemDocument64(pin.AddrOfPinnedObject(),(UIntPtr)bytes.Length,IntPtr.Zero);
   if(doc==IntPtr.Zero)throw new Exception("PDF 无法打开，请确认文件完整且未加密");
   int count=FPDF_GetPageCount(doc);
   if(count<1 || selected>count)throw new Exception("没有对应页面");
   var problems=new List<string>();
   for(int i=0;i<count;i++){
    if(selected!=0 && i!=selected-1)continue;
    IntPtr page=FPDF_LoadPage(doc,i);
    if(page==IntPtr.Zero)throw new Exception("第 "+(i+1)+" 页读取失败");
    try {
     Selection region=null;
     if(regions!=null)regions.TryGetValue(i+1,out region);
     using(var art=Read(page,smooth,region??new Selection())){
      if(preview==null && art!=null && region!=null && region.Omit.Length>0)art.Exclude(region.Omit);
      string why=art!=null?"":region!=null && !region.Keys.IsEmpty?"框内字形不足，请重新框选完整键区":(sheetNote??Reason(page,file));
      if(preview!=null)preview(i+1,page,art,why);
      if(art==null){skipped(i+1,why);continue;}
      export(i+1,art);
     }
    }catch(OperationCanceledException){throw;}
    catch(Exception ex){if(preview!=null){preview(i+1,page,null,ex.Message);continue;}problems.Add("P"+(i+1)+" "+ex.Message);}
    finally{FPDF_ClosePage(page);}
   }
   if(problems.Count>0)throw new Exception(string.Join(" / ",problems));
   
  }finally{
   if(doc!=IntPtr.Zero)FPDF_CloseDocument(doc);
   FPDF_DestroyLibrary(); pin.Free();
  }
 }
 }
 static Art Read(IntPtr page,bool smooth,Selection selection) {
  sheetNote=null;
  float H=FPDF_GetPageHeightF(page);
  var roi=Region(selection.Keys,page);
  var lines=new List<Poly>();
  var filled=new List<GraphicsPath>();
  foreach(var entry in Objects(page,PageMatrix(page))){
   var obj=entry.Key;
   int mode,stroke; uint r,g,b,alpha;float pen;
   if(FPDFPath_GetDrawMode(obj,out mode,out stroke)==0)continue;
   // The two templates have separate spot colors for dimensions and key legends.
   bool fill=mode!=0 && stroke==0 && FPDFPageObj_GetFillColor(obj,out r,out g,out b,out alpha)!=0 &&
    r>=215 && r<=245 && g<=12 && b>=10 && b<=32 && alpha>200;
   bool outline=stroke!=0 && mode==0 && FPDFPageObj_GetStrokeWidth(obj,out pen)!=0 && pen>.63 && pen<.73 &&
    FPDFPageObj_GetStrokeColor(obj,out r,out g,out b,out alpha)!=0 && r>=215 && r<=245 && g>=18 && g<=46 && b<=40 && alpha>200;
   if(!fill && !outline)continue;
   Matrix6 m;
   if(FPDFPageObj_GetMatrix(obj,out m)==0)throw new Exception("读取矩阵失败");
   m=Chain(entry.Value,m);
   int n=FPDFPath_CountSegments(obj);
   var pts=new Poly();var types=new List<byte>();
   for(int j=0;j<n;j++){
    var s=FPDFPath_GetPathSegment(obj,j);
    float x,y;
    if(FPDFPathSegment_GetPoint(s,out x,out y)==0)throw new Exception("轮廓坐标缺失");
    int t=FPDFPathSegment_GetType(s);
    if(outline && t==2 && pts.Count>0){lines.Add(pts);pts=new Poly();}
    if(outline && t==1){foreach(var old in filled)old.Dispose();return FindLayout(page,H,selection);}
    pts.Add(new V(x*m.a+y*m.c+m.e,H-(x*m.b+y*m.d+m.f)));
    types.Add((byte)(t==2?0:t==1?3:1));
    if(FPDFPathSegment_GetClose(s)!=0){
     if(outline)pts.Add(pts[0]);
     else types[types.Count-1]|=128;
    }
   }
   if(outline && pts.Count>1)lines.Add(pts);
   if(fill && pts.Count>2 && (roi.IsEmpty || roi.Contains(Curves.Box(pts)))){types[types.Count-1]|=128;filled.Add(new GraphicsPath(pts.ToArray(),types.ToArray(),FillMode.Alternate));}
  }
  if(filled.Count>=100 && lines.Count<40 && filled.All(z=>z.GetBounds().Width<38 && z.GetBounds().Height<30) && filled.Select(z=>z.GetBounds()).Aggregate(RectangleF.Union).Width>500)return new Art(filled,"填充曲线 · 保留原稿");
  foreach(var z in filled)z.Dispose();
  if(lines.Count<100 || filled.Count>=40)return FindLayout(page,H,selection);
  var paths=new List<GraphicsPath>();
  foreach(var p in Curves.Join(lines)){
   if(p.Count<3)continue;
   var box=Curves.Box(p);
   if(!roi.IsEmpty && !roi.Contains(box))continue;
   if(box.Width<.005 || box.Height<.005)continue;
   if(box.Width>95 || box.Height>42){foreach(var z in paths)z.Dispose();return FindLayout(page,H,selection);}
   paths.Add(Curves.Build(p,smooth));
  }
  if(paths.Count<40){foreach(var z in paths)z.Dispose();return FindLayout(page,H,selection);}
  return new Art(paths,smooth?"分段描边 · 平滑重建":"分段描边 · 原始折线");
 }
}
