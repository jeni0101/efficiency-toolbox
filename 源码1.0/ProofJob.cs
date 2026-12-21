using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Net;

public sealed class ProofResult {
 public int Number,Width,Height;
 public double Millimeters,OffsetX,OffsetY;
 public bool Aligned;
 public readonly HashSet<int> Revisions=new HashSet<int>();
 public string Where(int index){
  var b=Boxes[index];double u=Millimeters;
  return "#"+(index+1)+"    旧稿 X "+(b.X*u+OffsetX).ToString("0.#")+" mm    旧稿 Y "+(b.Y*u+OffsetY).ToString("0.#")+" mm    范围约 "+(b.Width*u).ToString("0.##")+" × "+(b.Height*u).ToString("0.##")+" mm";
 }
 public string Old,New,Marked,Info,Notes,Status,PathDetail;
 public List<Rectangle> Boxes;
 public bool Changed;
 public override string ToString(){return "P"+Number+"    "+Status;}
}

public sealed class ProofJob {
 public string Before,After,Folder,Report;
 public bool Strict,UseOcr,Raw,DisableAlignment;
 public int? CustomThreshold;
 public double IgnoreBorderMm;
 public readonly List<ProofResult> Pages=new List<ProofResult>();
 public Action<string> Progress=delegate{};
 public CancellationToken Stop;
 public string Summary;
 public const string Scope="按页码匹配。框数按区域统计，整体变换与结构差异单列。转曲和图片文字以画面为准，OCR 仅供参考。未检查分色、专色版、叠印或条码可读性。";
 static string Esc(string s){return WebUtility.HtmlEncode(s);}
 static string FileName(string path){return Esc(Path.GetFileName(path));}
 static Dictionary<T,int> Delta<T>(IEnumerable<T> a,IEnumerable<T> b){
  var d=new Dictionary<T,int>();
  foreach(var t in a){int k;d.TryGetValue(t,out k);d[t]=k-1;}
  foreach(var t in b){int k;d.TryGetValue(t,out k);d[t]=k+1;}
  return d;
 }
 // Per-channel symmetric local envelope. The edge tolerance is relative to
 // neighbourhood contrast, not a global cutoff. A missing fine line still
 // falls outside the uniform patch on the opposite page.
 static unsafe int Evidence(byte* a,byte* b,int strideA,int strideB,int x,int y,int w,int h,int floor,bool strict){
  int strength=0,contrast=0;
  for(int c=0;c<3;c++){
   int aa=a[c],bb=b[c];if(Math.Abs(aa-bb)<floor)continue;
   int al=aa,ah=aa,bl=bb,bh=bb;
   for(int dy=y==0?0:-1;dy<=(y==h-1?0:1);dy++){
    byte* p=a+dy*strideA+c;byte* q=b+dy*strideB+c;
    for(int dx=x==0?0:-4;dx<=(x==w-1?0:4);dx+=4){
     int av=p[dx],bv=q[dx];
     if(av<al)al=av;if(av>ah)ah=av;
     if(bv<bl)bl=bv;if(bv>bh)bh=bv;
    }
   }
   int residual=Math.Max(Math.Max(aa-bh,bl-aa),Math.Max(bb-ah,al-bb));
   int span=Math.Max(ah-al,bh-bl);
   contrast=Math.Max(contrast,span);
   if(residual>=floor && (residual*100>=span*(strict?34:44)||residual>=90))strength=Math.Max(strength,residual);
  }
  if(strength>=90)return 3;
  if(strength>=floor && contrast<=Math.Max(4,strength/2))return 2;
  return strength>=floor?1:0;
 }
 static bool Supported(byte[] mask,int w,int h,int x,int y,bool strict){
  int i=y*w+x,level=mask[i];if(level==0)return false;
  if(level==3)return true;
  int need=level==2?(strict?3:5):(strict?5:7);
  for(int dy=Math.Max(0,y-1);dy<=Math.Min(h-1,y+1);dy++)
   for(int dx=Math.Max(0,x-1);dx<=Math.Min(w-1,x+1);dx++)
    if(mask[dy*w+dx]!=0 && --need==0)return true;
  return false;
 }
 // Preserve the raw mask for print diagnostics. Smart modes only highlight
 // supported differences, and fold nested fragments into their outer region.
 internal static unsafe List<Rectangle> Diff(Bitmap a,Bitmap b,Bitmap mark,int threshold,CancellationToken stop,bool smart=false){
  int w=a.Width,h=a.Height,step=smart?12:8;
  bool strict=threshold==1;
  var rect=new Rectangle(0,0,w,h);
  int cols=(w+step-1)/step,rows=(h+step-1)/step;
  var cells=new Rectangle[cols*rows];
  var mask=smart?new byte[w*h]:null;
  BitmapData da=null,db=null,dm=null;
  try{
   da=a.LockBits(rect,ImageLockMode.ReadOnly,a.PixelFormat);
   db=b.LockBits(rect,ImageLockMode.ReadOnly,b.PixelFormat);
   dm=mark.LockBits(rect,ImageLockMode.WriteOnly,mark.PixelFormat);
   if(smart)for(int y=0;y<h;y++){
    if((y&31)==0)stop.ThrowIfCancellationRequested();
    byte* p=(byte*)da.Scan0+y*da.Stride,q=(byte*)db.Scan0+y*db.Stride;
    for(int x=0;x<w;x++,p+=4,q+=4){
     if(Math.Abs(p[0]-q[0])<threshold&&Math.Abs(p[1]-q[1])<threshold&&Math.Abs(p[2]-q[2])<threshold)continue;
     mask[y*w+x]=(byte)Evidence(p,q,da.Stride,db.Stride,x,y,w,h,threshold,strict);
    }
   }
   for(int y=0;y<h;y++){
    if((y&63)==0)stop.ThrowIfCancellationRequested();
    byte* p=(byte*)da.Scan0+y*da.Stride,q=(byte*)db.Scan0+y*db.Stride;
    int* m=(int*)((byte*)dm.Scan0+y*dm.Stride);
    for(int x=0;x<w;x++,p+=4,q+=4){
     bool changed=smart?Supported(mask,w,h,x,y,strict):
      Math.Abs(p[0]-q[0])>=threshold||Math.Abs(p[1]-q[1])>=threshold||Math.Abs(p[2]-q[2])>=threshold;
     if(changed){
      int i=y/step*cols+x/step;
      var pixel=new Rectangle(x,y,1,1);
      cells[i]=cells[i].IsEmpty?pixel:Rectangle.Union(cells[i],pixel);
      m[x]=0xF41B50;
     }else{
      int v=130+(q[0]+2*q[1]+q[2])/9;
      m[x]=v*0x010101;
     }
    }
   }
  }finally{
   if(da!=null)a.UnlockBits(da);
   if(db!=null)b.UnlockBits(db);
   if(dm!=null)mark.UnlockBits(dm);
  }
  var result=new List<Rectangle>();var queue=new Queue<int>();
  for(int i=0;i<cells.Length;i++){
   if(cells[i].IsEmpty)continue;
   var box=cells[i];cells[i]=Rectangle.Empty;queue.Enqueue(i);
   while(queue.Count>0){
    int t=queue.Dequeue(),x=t%cols,y=t/cols;
    for(int yy=Math.Max(0,y-2);yy<=Math.Min(rows-1,y+2);yy++)
     for(int xx=Math.Max(0,x-2);xx<=Math.Min(cols-1,x+2);xx++){
      int k=yy*cols+xx;if(cells[k].IsEmpty)continue;
      queue.Enqueue(k);box=Rectangle.Union(box,cells[k]);cells[k]=Rectangle.Empty;
     }
   }
   result.Add(box);
  }
  if(smart && result.Count<1500){
   for(int i=result.Count-1;i>=0;i--){
    var box=result[i];
    for(int j=0;j<result.Count;j++){
     if(j==i)continue;
     var parent=result[j];
     if(parent.Width*parent.Height<box.Width*box.Height)continue;
     parent.Inflate(12,12);
     if(parent.Contains(box)){
      result[j]=Rectangle.Union(box,result[j]);result.RemoveAt(i);break;
     }
    }
   }
  }
  return result;
 }
 // Group fragments only when the old and new vector geometry matches
 // independently of translation. Keep all underlying marked pixels.
 static List<string> GroupShapes(Pdf.ProofPage oldPage,Pdf.ProofPage newPage,double scale,List<Rectangle> boxes,Registration align){
  var notes=new List<string>();
  if(boxes.Count==0||boxes.Count>1500)return notes;
  var previous=oldPage.Shapes.ToLookup(k=>k.Key);
  foreach(var group in newPage.Shapes.GroupBy(k=>k.Key)){
   if(group.Count()!=1||previous[group.Key].Count()!=1)continue;
   var a=previous[group.Key].First();var b=group.First();
   double dx=b.X*align.K+align.X-a.X,dy=b.Y*align.K+align.Y-a.Y;
   double movement=Math.Sqrt(dx*dx+dy*dy);
   if(movement<.03 || movement>6)continue;
   if(a.Contour.Length!=b.Contour.Length||(a.Types[0]&7)!=0)continue;
   // Illustrator exports can round individual Bezier coordinates differently.
   bool translated=true;
   for(int j=0;j<a.Contour.Length;j++){
    if(a.Types[j]!=b.Types[j] || Math.Abs(b.Contour[j].X*align.K+align.X-a.Contour[j].X-dx)>.005 ||
       Math.Abs(b.Contour[j].Y*align.K+align.Y-a.Contour[j].Y-dy)>.005){translated=false;break;}
   }
   if(!translated)continue;
   PointF[] pts;byte[] types;
   try{
    using(var path=new System.Drawing.Drawing2D.GraphicsPath(a.Contour,a.Types))
    using(var transform=new System.Drawing.Drawing2D.Matrix((float)scale,0,0,(float)scale,(float)(-align.Left*scale),(float)(-align.Top*scale))){
     path.Flatten(transform,1.5f);pts=path.PathPoints;types=path.PathTypes;
    }
   }catch(ArgumentException){continue;}
   int radius=(int)Math.Ceiling(scale*movement)+5;
   var matches=new List<int>();
   for(int k=0;k<boxes.Count;k++){
    var zone=boxes[k];
    int near=radius+(Math.Min(zone.Width,zone.Height)<scale*3?(int)Math.Ceiling(scale*6):0);
    zone.Inflate(near,near);
    int first=0;bool hit=false;
    for(int i=0;i<pts.Length&&!hit;i++){
     if((types[i]&7)==0)first=i;
     else hit=Crosses(pts[i-1],pts[i],zone);
     if((types[i]&128)!=0)hit|=Crosses(pts[i],pts[first],zone);
    }
    if(hit)matches.Add(k);
   }
   if(matches.Count==0)continue;
   int index=matches[0];
   for(int j=matches.Count-1;j>0;j--){
    int k=matches[j];
    boxes[index]=Rectangle.Union(boxes[index],boxes[k]);boxes.RemoveAt(k);
   }
   // Tiny fragments embedded in a newly unified outline stay visible in
   // the mask. Avoid a second callout over the same art.
   if(matches.Count>1)for(int j=boxes.Count-1;j>=0;j--){
    if(j==index||!boxes[index].Contains(boxes[j]))continue;
    if(Math.Max(boxes[j].Width,boxes[j].Height)>scale*2)continue;
    boxes.RemoveAt(j);if(j<index)index--;
   }
   if(notes.Count<6)notes.Add("同形路径偏移  "+(Math.Abs(dx)>.02?(dx<0?"向左 ":"向右 ")+(Math.Abs(dx)*25.4/72).ToString("0.##")+" mm  ":"")+
    (Math.Abs(dy)>.02?(dy<0?"向上 ":"向下 ")+(Math.Abs(dy)*25.4/72).ToString("0.##")+" mm":""));
  }
  return notes.Distinct().ToList();
 }
 static bool Crosses(PointF a,PointF b,Rectangle area){
  if(Math.Max(a.X,b.X)<area.Left||Math.Min(a.X,b.X)>area.Right||
     Math.Max(a.Y,b.Y)<area.Top||Math.Min(a.Y,b.Y)>area.Bottom)return false;
  double dx=b.X-a.X,dy=b.Y-a.Y;
  double separation=(area.Left+area.Right-2*a.X)*dy-(area.Top+area.Bottom-2*a.Y)*dx;
  return Math.Abs(separation)<=area.Width*Math.Abs(dy)+area.Height*Math.Abs(dx);
 }
 static void DrawBoxes(Bitmap mark,List<Rectangle> boxes,HashSet<int> revisions){
  float u=Math.Max(1,Math.Max(mark.Width,mark.Height)/1200f);
  using(var g=Graphics.FromImage(mark))
  using(var ink=new SolidBrush(Color.FromArgb(192,21,62)))
  using(var pen=new Pen(ink,1.6f*u))
  using(var font=new Font("Segoe UI",20*u,FontStyle.Bold,GraphicsUnit.Pixel)){
   for(int i=0;i<boxes.Count;i++){
    ink.Color=revisions.Contains(i)?Color.FromArgb(190,98,9):Color.FromArgb(192,21,62);
    pen.Color=ink.Color;
    var b=boxes[i];b.Inflate((int)(4*u),(int)(4*u));g.DrawRectangle(pen,b);
    if(i>=150)continue;
    string label=" "+(i+1)+" ";
    var size=g.MeasureString(label,font);
    float x=Math.Max(0,Math.Min(mark.Width-size.Width,b.X)),y=Math.Max(0,b.Y-size.Height);
    g.FillRectangle(ink,x,y,size.Width,size.Height);
    g.DrawString(label,font,Brushes.White,x,y);
   }
  }
 }
 ProofResult Compare(Pdf.ProofPage a,Pdf.ProofPage b,int n,ProofOcr ocr){
  double w=Math.Max(a.W,b.W),h=Math.Max(a.H,b.H);
  if(!(w>0 && h>0 && w<1000000 && h<1000000) || (a.Exists && (a.W<=0||a.H<=0)) || (b.Exists && (b.W<=0||b.H<=0)))throw new Exception("无效的页面尺寸");
  var paths=Delta(a.Paths(Stop),b.Paths(Stop));
  var align=Registration.Match(a,b,!Raw&&!DisableAlignment,Stop);
  w=align.W;h=align.H;
  double scale=Math.Min(300/72.0,Math.Min(6000/Math.Max(w,h),Math.Sqrt(16000000/(w*h))));
  var r=new ProofResult{Millimeters=25.4/72/scale,Number=n,Width=Math.Max(1,(int)Math.Round(w*scale)),Height=Math.Max(1,(int)Math.Round(h*scale))};
  r.OffsetX=align.Left*25.4/72;r.OffsetY=align.Top*25.4/72;r.Aligned=align.Applied;
  var s=new StringBuilder();
  bool size=Math.Abs(a.W-b.W)>.001||Math.Abs(a.H-b.H)>.001;
  r.Info="旧  "+a.Size+"    →    新  "+b.Size+"    ·    "+(scale*72).ToString("0.#")+" dpi";
  if(size)s.AppendLine(!a.Exists?"新版新增此页":!b.Exists?"新版缺少此页":"页面尺寸变化，请复核画板及出血。");
  int removed=-paths.Values.Where(i=>i<0).Sum(),added=paths.Values.Where(i=>i>0).Sum();
  bool vector=removed+added>0;
  r.PathDetail=vector?"原始矢量路径  旧版独有 "+removed+" 条，新版独有 "+added+" 条。转曲、移动或重绘会改变路径数量。":"矢量路径  未发现变化";
  var oldLines=a.Lines();var newLines=b.Lines();
  bool structure=(oldLines.Count==0)!=(newLines.Count==0);
  bool textChanged=!structure&&!oldLines.SequenceEqual(newLines);
  if(structure)s.AppendLine("文字层与转曲或图片混合，已按画面核对。原始路径统计见报告。");
  else if(textChanged){
   var lines=Delta(oldLines,newLines);
   s.AppendLine("文字层差异（按整行列出）");
   if(lines.Values.All(k=>k==0))s.AppendLine("提取顺序发生变化");
   foreach(int sign in new[]{-1,1})foreach(var item in lines.Where(i=>Math.Sign(i.Value)==sign))
    s.AppendLine((sign<0?"旧  −  ":"新  +  ")+item.Key+(Math.Abs(item.Value)>1?"  × "+Math.Abs(item.Value):""));
  }else s.AppendLine(oldLines.Count>0?"文字层  未发现变化":"无可提取文字，需核对转曲或图片内容");
  if(!structure&&!align.Applied)s.AppendLine(r.PathDetail);
  string prefix=Path.Combine(Folder,"P"+n.ToString("000"));
  r.Old=prefix+"-old.png";r.New=prefix+"-new.png";r.Marked=prefix+"-diff.png";
  Stop.ThrowIfCancellationRequested();
  using(var left=align.Render(a,false,r.Width,r.Height,scale))
  using(var right=align.Render(b,true,r.Width,r.Height,scale))
  using(var marked=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppRgb)){
   int effectiveThreshold=CustomThreshold.HasValue && CustomThreshold.Value>0 ? CustomThreshold.Value : (Raw||Strict?1:12);
   r.Boxes=Diff(left,right,marked,effectiveThreshold,Stop,!Raw);
   if(IgnoreBorderMm>0 && r.Millimeters>0){
    int marginPx=(int)Math.Round(IgnoreBorderMm/r.Millimeters);
    if(marginPx>0 && marginPx*2<r.Width && marginPx*2<r.Height){
     var inner=new Rectangle(marginPx,marginPx,r.Width-marginPx*2,r.Height-marginPx*2);
     r.Boxes=r.Boxes.Where(bx=>bx.IntersectsWith(inner)).ToList();
    }
   }
   if(!Raw){
    var geometry=GroupShapes(a,b,scale,r.Boxes,align);
    if(geometry.Count>0)s.Insert(0,String.Join(Environment.NewLine,geometry)+Environment.NewLine);
   }
   string oldImage=a.ImageSize(),newImage=b.ImageSize();
   if(oldImage!=""&&newImage!=""&&oldImage!=newImage)
    s.Insert(0,"嵌入图片  "+oldImage+"  →  "+newImage+" px，请核对明暗与清晰度。"+Environment.NewLine);

   Stop.ThrowIfCancellationRequested();
   if(r.Boxes.Count>150)s.AppendLine("仅前 150 个框标号，所有变化像素均以红色显示。");
   if(UseOcr && r.Boxes.Count>0 && a.Exists && b.Exists){
    Progress("第 "+n+" 页  ·  本地识别差异区域文字");
    s.Insert(0,ocr.Read(left,right,r.Boxes,Stop,r.Revisions)+Environment.NewLine);
   }
   DrawBoxes(marked,r.Boxes,r.Revisions);
   left.Save(r.Old,ImageFormat.Png);right.Save(r.New,ImageFormat.Png);marked.Save(r.Marked,ImageFormat.Png);
  }
  if(align.Info!=null)s.Insert(0,align.Info+Environment.NewLine);
  r.Changed=size||align.Applied||r.Boxes.Count!=0;
  if(!r.Changed && (textChanged||structure||vector))s.Insert(0,"未检出明显画面差异，请复核结构信息。"+Environment.NewLine);
  r.Status=(!a.Exists?"新增页":!b.Exists?"缺页":size?"画板变化  ":align.Applied?"整体对齐  ":"")+
   (r.Boxes.Count>0?"  "+(r.Boxes.Count-r.Revisions.Count)+" 处画面"+(r.Revisions.Count>0?" · "+r.Revisions.Count+" 处版次":""):size||align.Applied?" · 局部 0":(textChanged||structure||vector)?"仅结构差异":"未检出差异");
  r.Status=r.Status.Trim();r.Notes=s.ToString().TrimEnd();return r;
 }
 static string DetailPair(ProofResult p,int index){
  var b=p.Boxes[index];
  b.Inflate(Math.Max(360,b.Width/7),Math.Max(90,b.Height/6));
  b.Intersect(new Rectangle(0,0,p.Width,p.Height));
  if(b.Width<=0||b.Height<=0)return "";
  Func<string,string,string> crop=(file,label)=>"<a href='"+FileName(file)+"'>"+label+
   "<svg xmlns='http://www.w3.org/2000/svg' viewBox='"+b.X+" "+b.Y+" "+b.Width+" "+b.Height+"'><image href='"+FileName(file)+"' width='"+p.Width+"' height='"+p.Height+"'/></svg></a>";
  return "<article><h3>"+(p.Revisions.Contains(index)?"疑似版次　":"画面复核　")+p.Where(index)+"</h3><div>"+crop(p.Old,"旧版")+crop(p.New,"新版")+"</div></article>";
 }
 public void Run(){
  Directory.CreateDirectory(Folder);
  using(var ocr=new ProofOcr()){
   Pdf.ReadProof(Before,After,(a,b)=>{
    int count=Math.Max(a.Pages,b.Pages);
    for(int i=0;i<count;i++){
     Stop.ThrowIfCancellationRequested();
     Progress("正在比对  "+(i+1)+" / "+count+"  页");
     using(var x=a.Open(i))using(var y=b.Open(i))Pages.Add(Compare(x,y,i+1,ocr));
    }
    int rev=Pages.Sum(p=>p.Revisions.Count);
    Summary="旧 "+a.Pages+" 页  ·  新 "+b.Pages+" 页  ·  "+(Pages.Sum(p=>p.Boxes.Count)-rev)+" 处画面差异"+(rev>0?"  ·  "+rev+" 处版次":"")+
     (Pages.Any(p=>p.Aligned)?"  ·  已对齐":Pages.Any(p=>p.Status.Contains("画板变化"))?"  ·  画板变化":"");
   },Stop);
  }
  Stop.ThrowIfCancellationRequested();
  var html=new StringBuilder("<!doctype html><html lang=zh-CN><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>包装校验报告</title><style>body{max-width:1160px;font:16px/1.7 'Microsoft YaHei UI',sans-serif;color:#182947;background:#eef3fa;margin:32px auto;padding:0 18px}section{background:white;padding:2% 3%;border-radius:16px;margin:2em 0;break-before:page}h2{color:#244dbe}article{border-top:1px solid #dae1ed;margin:24px 0}h3{font-size:15px}svg{display:block;width:100%;max-height:520px;background:#edf2f8;border:1px solid #dae1ed}pre{white-space:pre-wrap;overflow-wrap:anywhere;font:inherit}summary{color:#2752bc;cursor:pointer;margin-bottom:1em}img{display:block;width:100%;border:1px solid #dde3ed}div{display:flex;gap:2%}div a{width:49%}a{color:#2752bc;text-decoration:none}</style><h1>包装校验报告</h1>");
  html.Append("<p>旧版　"+FileName(Before)+"<br>新版　"+FileName(After)+"</p><b>"+Summary+"</b><p>"+(Raw?"原始像素 · 通道差 ≥ 1":Strict?"精细校验 · 过滤边缘噪声":"标准校验 · 过滤边缘噪声")+"　"+(Raw||DisableAlignment?"画板原位":"自动对齐已选，图像和坐标以旧稿为基准")+"　"+(UseOcr?"OCR 已选":"OCR 未选")+"<br>"+Scope+" 红色为差异像素，橙框为疑似版次。点击图片可放大。缺失页以白底代替。</p>");
  foreach(var p in Pages){
   html.Append("<section><h2>"+p+"</h2>"+p.Info+"<pre>"+Esc(p.Notes)+"</pre>");
   if(!p.Notes.Contains(p.PathDetail))html.Append("<details><summary>原始文件结构（单独统计）</summary>"+Esc(p.PathDetail)+"</details>");
   Func<string,string,string> pic=(file,title)=>"<a href='"+FileName(file)+"'>"+title+"<img loading=lazy src='"+FileName(file)+"'></a>";
   if(p.Boxes.Count>0)html.Append("<details><summary>差异位置（相对旧稿左上角，最多列出 150 处）</summary><pre>"+String.Join("\n",Enumerable.Range(0,Math.Min(150,p.Boxes.Count)).Select(i=>p.Where(i)))+"</pre></details>");
   html.Append(pic(p.Marked,"差异标记"));
   for(int i=0;i<Math.Min(p.Boxes.Count,12);i++)html.Append(DetailPair(p,i));
   if(p.Boxes.Count>12)html.Append("<p>局部对照展示前 12 处，其余请在工作台逐处查看。</p>");
   html.Append("<details><summary>两版整页对照</summary><div>"+pic(p.Old,"旧版")+pic(p.New,"新版")+"</div></details></section>");
  }
  Report=Path.Combine(Folder,"包装校验报告.html");
  File.WriteAllText(Report,html.Append("</html>").ToString(),Encoding.UTF8);
 }
}
