using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;

// Keep both documents pinned through the last page. PDFium shares global state
// with the original artwork tool, so serialize library access with that tool.
static partial class Pdf {
 internal sealed class ProofDoc : IDisposable {
  GCHandle pin;
  IntPtr doc;
  public int Pages;
  readonly bool illustrator;
  readonly string aiError="此 AI 文件没有可校验的 PDF 画面。请在 Illustrator 中另存副本并勾选「创建 PDF 兼容文件」，或导出 PDF。";
  public ProofDoc(string path){
   illustrator=String.Equals(Path.GetExtension(path),".ai",StringComparison.OrdinalIgnoreCase);
   var data=File.ReadAllBytes(path);
   if(illustrator && !Encoding.ASCII.GetString(data,0,Math.Min(1024,data.Length)).Contains("%PDF-"))throw new InvalidDataException(aiError);
   pin=GCHandle.Alloc(data,GCHandleType.Pinned);
   try{
    doc=FPDF_LoadMemDocument64(pin.AddrOfPinnedObject(),(UIntPtr)data.Length,IntPtr.Zero);
    if(doc==IntPtr.Zero || (Pages=FPDF_GetPageCount(doc))<1)
     throw new InvalidDataException(illustrator?aiError:"无法读取 "+Path.GetFileName(path)+"，请检查文件是否损坏或加密。");
   }catch{Dispose();throw;}
  }
  public void Dispose(){
   if(doc!=IntPtr.Zero){FPDF_CloseDocument(doc);doc=IntPtr.Zero;}
   if(pin.IsAllocated)pin.Free();
  }
  public ProofPage Open(int i){
   if(i>=Pages)return new ProofPage();
   var p=FPDF_LoadPage(doc,i);
   if(p==IntPtr.Zero)throw new InvalidDataException("第 "+(i+1)+" 页载入失败");
   var page=new ProofPage{Page=p,W=FPDF_GetPageWidthF(p),H=FPDF_GetPageHeightF(p)};
   try{
    if(illustrator || FPDFPage_CountObjects(p)<50){
     string text=String.Concat(page.Lines()).Replace(" ","").ToLowerInvariant();
     int labels=text.Split(new[]{"illustrator"},StringSplitOptions.None).Length-1;
     if((labels>=2&&text.Contains("pdf")&&text.Length<900&&page.TextOnly()) ||
        text.Contains("savedwithoutpdfcontent")||text.Contains("未包含pdf内容")||text.Contains("withoutpdfcompatibility"))
      throw new InvalidDataException(aiError);
    }
    return page;
   }catch{page.Dispose();throw;}
  }
 }
 internal sealed class ProofPage : IDisposable {
  internal IntPtr Page;
  internal double W,H;
  public bool Exists { get{return Page!=IntPtr.Zero;} }
  public void Dispose(){if(Exists){FPDF_ClosePage(Page);Page=IntPtr.Zero;}}
  public string Size {get{return Exists?(W*25.4/72).ToString("0.##")+" × "+(H*25.4/72).ToString("0.##")+" mm":"无此页";}}
  public bool TextOnly(){
   for(int i=0;i<FPDFPage_CountObjects(Page);i++)if(FPDFPageObj_GetType(FPDFPage_GetObject(Page,i))!=1)return false;
   return true;
  }
  [DllImport("pdfium.dll")] static extern void FPDF_RenderPageBitmapWithMatrix(IntPtr bmp,IntPtr page,ref Matrix6 matrix,ref PageBox clip,int flags);
  public Bitmap Render(int w,int h,double scale,double offsetX=0,double offsetY=0,bool precise=false){
   var image=new Bitmap(w,h,PixelFormat.Format32bppRgb);
   try{
    var b=FPDFBitmap_Create(w,h,0);
    if(b==IntPtr.Zero)throw new Exception("渲染内存不足");
    try{
     FPDFBitmap_FillRect(b,0,0,w,h,0xffffffff);
     if(Exists && precise){
      var transform=new Matrix6{a=(float)scale,d=(float)scale,e=(float)offsetX,f=(float)offsetY};
      var clip=new PageBox{left=(float)offsetX,top=(float)offsetY,right=(float)(offsetX+W*scale),bottom=(float)(offsetY+H*scale)};
      FPDF_RenderPageBitmapWithMatrix(b,Page,ref transform,ref clip,0);
     }else if(Exists)FPDF_RenderPageBitmap(b,Page,0,0,Math.Max(1,(int)Math.Round(W*scale)),Math.Max(1,(int)Math.Round(H*scale)),0,0);
     var dst=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,image.PixelFormat);
     try{
      int stride=FPDFBitmap_GetStride(b);
      unsafe{
       for(int y=0;y<h;y++)Buffer.MemoryCopy((byte*)FPDFBitmap_GetBuffer(b)+y*stride,(byte*)dst.Scan0+y*dst.Stride,dst.Stride,w*4);
      }
     }finally{image.UnlockBits(dst);}
    }finally{FPDFBitmap_Destroy(b);}
    return image;
   }catch{image.Dispose();throw;}
  }
  public List<string> Lines(){
   var rows=new List<string>();
   if(!Exists)return rows;
   var tp=FPDFText_LoadPage(Page);
   if(tp==IntPtr.Zero)throw new Exception("文字层读取失败");
   try{
    int n=FPDFText_CountChars(tp);
    var s=new StringBuilder();
    for(int i=0;i<n;i++){
     uint ch=FPDFText_GetUnicode(tp,i);
     if(ch==10||ch==13){
      if(s.Length>0){rows.Add(s.ToString());s.Clear();}
     }else if(ch>0 && ch<=0x10ffff && (ch<0xd800||ch>0xdfff))s.Append(char.ConvertFromUtf32((int)ch));
     else s.Append('\uFFFD');
    }
    if(s.Length>0)rows.Add(s.ToString());
   }finally{FPDFText_ClosePage(tp);}
   return rows;
  }
  static ulong Mix(ulong h,long x){return unchecked((h^(ulong)x)*1099511628211UL);}
  static long Q(double value){return (long)Math.Round(value*1000);}
  static ulong Ink(ulong h,IntPtr o,bool fill){
   uint r,g,b,a;
   int ok=fill?FPDFPageObj_GetFillColor(o,out r,out g,out b,out a):FPDFPageObj_GetStrokeColor(o,out r,out g,out b,out a);
   return Mix(h,ok==0?-1L:(long)((r<<24)|(g<<16)|(b<<8)|a));
  }
  internal sealed class Shape {
   public ulong Key;
   public float X,Y;
   public PointF[] Contour;
   public byte[] Types;
  }
  public readonly List<Shape> Shapes=new List<Shape>();
  [DllImport("pdfium.dll")] static extern int FPDFImageObj_GetImagePixelSize(IntPtr o,out uint width,out uint height);
  [DllImport("pdfium.dll")] static extern int FPDFPageObj_GetBounds(IntPtr o,out float left,out float bottom,out float right,out float top);
  public RectangleF ArtBounds(){
   var bounds=RectangleF.Empty;if(!Exists)return bounds;
   Matrix6 m=PageMatrix(Page);
   int n=FPDFPage_CountObjects(Page);
   for(int i=0;i<n;i++){
    float l,b,r,t;
    if(FPDFPageObj_GetBounds(FPDFPage_GetObject(Page,i),out l,out b,out r,out t)==0)continue;
    float x=l*m.a+b*m.c+m.e,y=(float)H-l*m.b-b*m.d-m.f;
    float x2=r*m.a+t*m.c+m.e,y2=(float)H-r*m.b-t*m.d-m.f;
    var box=RectangleF.FromLTRB(Math.Min(x,x2),Math.Min(y,y2),Math.Max(x,x2),Math.Max(y,y2));
    if(box.Width<=0||box.Height<=0||box.Width>W*4||box.Height>H*4)continue;
    bounds=bounds.IsEmpty?box:RectangleF.Union(bounds,box);
   }
   return bounds;
  }
  public string ImageSize(){
   if(!Exists)return "";
   string size="";
   for(int i=0,n=FPDFPage_CountObjects(Page);i<n;i++){
    var obj=FPDFPage_GetObject(Page,i);
    if(FPDFPageObj_GetType(obj)!=3)continue;
    uint w,h;
    if(size!=""||FPDFImageObj_GetImagePixelSize(obj,out w,out h)==0)return "";
    size=w+" × "+h;
   }
   return size;
  }
  public IEnumerable<ulong> Paths(CancellationToken stop){
   if(!Exists)yield break;
   foreach(var entry in Objects(Page,PageMatrix(Page))){
    stop.ThrowIfCancellationRequested();
    var o=entry.Key;Matrix6 m;int fill,stroke;float pen;
    if(FPDFPageObj_GetMatrix(o,out m)==0||FPDFPath_GetDrawMode(o,out fill,out stroke)==0)throw new Exception("路径属性读取失败");
    if(fill==0 && stroke==0)continue;
    m=Chain(entry.Value,m);
    ulong key=Mix(Mix(14695981039346656037UL,fill),stroke);
    if(fill!=0)key=Ink(key,o,true);
    if(stroke!=0){
     key=Ink(key,o,false);
     if(FPDFPageObj_GetStrokeWidth(o,out pen)!=0){
      key=Mix(key,Q(pen*Math.Sqrt(m.a*m.a+m.b*m.b)));
      key=Mix(key,Q(pen*Math.Sqrt(m.c*m.c+m.d*m.d)));
     }
    }
    int n=FPDFPath_CountSegments(o);
    // Keep a bounded trace of large shapes for matching by translation.
    bool trace=n>=4 && n<=2048 && Shapes.Count<512;
    var points=trace?new PointF[n]:null;var types=trace?new byte[n]:null;
    float x0=0,y0=0;ulong relative=key;bool large=false;
    for(int j=0;j<n;j++){
     var seg=FPDFPath_GetPathSegment(o,j);float x,y;
     if(FPDFPathSegment_GetPoint(seg,out x,out y)==0)throw new Exception("路径坐标缺失");
     int kind=FPDFPathSegment_GetType(seg),close=FPDFPathSegment_GetClose(seg);
     if(trace){
      float u=x*m.a+y*m.c,v=-(x*m.b+y*m.d);
      if(j==0){x0=u;y0=v;}
      if(Math.Abs(u-x0)>45||Math.Abs(v-y0)>45)large=true;
      relative=Mix(relative,kind*2+close);
      points[j]=new PointF(u+m.e,(float)H+v-m.f);
      types[j]=(byte)((kind==2?0:kind==1?3:1)|(close!=0?128:0));
     }
     key=Mix(key,kind*2+close);
     key=Mix(key,Q(x*m.a+y*m.c+m.e));
     key=Mix(key,Q(H-(x*m.b+y*m.d+m.f)));
    }
    if(large)Shapes.Add(new Shape{Key=relative,X=points[0].X,Y=points[0].Y,Contour=points,Types=types});
    yield return key;
   }
  }
 }
 public static void ReadProof(string oldFile,string newFile,Action<ProofDoc,ProofDoc> work,CancellationToken stop){
  while(!Monitor.TryEnter(typeof(Pdf),120))stop.ThrowIfCancellationRequested();
  try{
   FPDF_InitLibrary();
   try{using(var a=new ProofDoc(oldFile))using(var b=new ProofDoc(newFile))work(a,b);}
   finally{FPDF_DestroyLibrary();}
  }finally{Monitor.Exit(typeof(Pdf));}
 }
}
