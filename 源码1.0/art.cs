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

sealed class Art:IDisposable {
 public string Mode;
 public Art Logo,Proof;
 public RectangleF Bounds {get{return bounds;}}
 public bool IsLogo {get;private set;}
 public IEnumerable<GraphicsPath> Shapes {get{return shapes;}}
 public bool Separate {get{return independent;}}
 readonly HashSet<int> logoIndices;
 public int LogoCount {get{return logoIndices==null?0:logoIndices.Count;}}
 public void Split(){
  if(Proof!=null){Logo=Proof;return;}
  if(LogoCount==0 || Logo!=null)return;
  var selected=shapes.Where((p,i)=>logoIndices.Contains(i)).ToList();
  Logo=new Art(selected,"Logo",true,true);
  shapes.RemoveAll(p=>selected.Contains(p));
 }
 public string Position(int scale){
  if(Logo==null)return "";
  if(Proof!=null)return "从正面键区以外的独立标样提取，没有键位图内的放置坐标。";
  RectangleF r=Logo.Bounds;
  float sx=(float)Math.Ceiling(bounds.Width*scale)/bounds.Width,sy=(float)Math.Ceiling(bounds.Height*scale)/bounds.Height;
  return string.Format(CultureInfo.InvariantCulture,"Logo 在键位图中的位置（像素，自左上角起）   X {0:0.##}   Y {1:0.##}   宽 {2:0.##}   高 {3:0.##}",r.Left*sx,r.Top*sy,r.Width*sx,r.Height*sy);
 }
 readonly bool independent;
 readonly List<GraphicsPath> shapes;
 RectangleF bounds;
 public int[] SourceIds;
 public bool Brand(int i){return logoIndices!=null && logoIndices.Contains(i);}
 // Retain managed path data for the current document. No PDF handles survive preview.
 Art(List<GraphicsPath> paths,RectangleF rect,bool separate,string mode,HashSet<int> ids){
  shapes=paths;bounds=rect;independent=separate;Mode=mode;logoIndices=ids;
 }
 public Func<Art> Snapshot(){
  var data=shapes.Select(g=>new {Pts=g.PathPoints,Types=g.PathTypes,Fill=g.FillMode}).ToArray();
  var rect=bounds;var label=Mode;var separate=independent;
  var ids=logoIndices==null?null:logoIndices.ToArray();
  var proof=Proof==null?null:Proof.Snapshot();
  return ()=>{
   var paths=data.Select(g=>new GraphicsPath(g.Pts,g.Types,g.Fill)).ToList();
   var a=new Art(paths,rect,separate,label,ids==null?null:new HashSet<int>(ids));
   if(proof!=null)a.Proof=proof();
   return a;
  };
 }
 public void Exclude(Cut[][] steps){
  var omit=new HashSet<int>();var ids=new List<int>();
  foreach(var c in steps.SelectMany(s=>s)){
   if(c.Id>=Count)throw new Exception("键区已变化，请在原页恢复自动后重选");
   var now=new Cut(c.Id,shapes[c.Id].GetBounds(),bounds);
   if(Math.Abs(c.X-now.X)>1 || Math.Abs(c.Y-now.Y)>1)throw new Exception("键区已变化，请在原页恢复自动后重选");
   omit.Add(c.Id);
  }
  var keep=new List<GraphicsPath>();var logo=new HashSet<int>();
  for(int i=0;i<shapes.Count;i++){
   if(omit.Contains(i))continue;
   ids.Add(i);
   if(logoIndices!=null && logoIndices.Contains(i))logo.Add(keep.Count);
   keep.Add(shapes[i]);
  }
  if(keep.Count==shapes.Count){Mode+=" · 未选中轮廓";return;}
  if(keep.Count-logo.Count<40)throw new Exception("剩余键位过少，已取消本次删除");
  var rect=keep.Select(g=>g.GetBounds()).Aggregate(RectangleF.Union);
  if(rect.Width<100 || rect.Height<40)throw new Exception("范围过大，已取消本次删除");
  SourceIds=ids.ToArray();
  int removed=shapes.Count-keep.Count;
  foreach(var p in shapes.Except(keep))p.Dispose();
  shapes.Clear();shapes.AddRange(keep);
  if(logoIndices!=null){logoIndices.Clear();logoIndices.UnionWith(logo);}
  bounds=new RectangleF(bounds.X+rect.X,bounds.Y+rect.Y,rect.Width,rect.Height);
  using(var move=new Matrix(1,0,0,1,-rect.X,-rect.Y))foreach(var shape in shapes)shape.Transform(move);
  Mode+=" · 已删除 "+removed+" 条";
 }
 public int Count {get{return shapes.Count;}}
 public Art(List<GraphicsPath> p,string mode,bool separate=false,bool logo=false,HashSet<int> indices=null){
  logoIndices=indices;IsLogo=logo;
  independent=separate;
  shapes=p;Mode=mode;
  if(!logo && p.Count<40)throw new Exception("轮廓不足，未识别为完整键盘");
  var boxes=p.Select(t=>t.GetBounds()).ToList();
  bounds=boxes.Aggregate((a,b)=>RectangleF.Union(a,b));
  if((!logo && (bounds.Width<200 || bounds.Height<65)) || bounds.Width>1950 || bounds.Height>1600 || !logo && boxes.Any(v=>v.Width>100 || v.Height>45))
    throw new Exception("键帽范围异常，已跳过");
  using(var move=new Matrix(1,0,0,1,-bounds.Left,-bounds.Top))
   foreach(var shape in p)shape.Transform(move);
 }
 public void Dispose(){if(Logo!=null)Logo.Dispose();else if(Proof!=null)Proof.Dispose();foreach(var p in shapes)p.Dispose();}
 static string F(float n){return n.ToString("0.####",CultureInfo.InvariantCulture);}
 public string Export(string prefix,int scale,int style){
  if(style==0)style=independent?2:1;
  bool alpha=style==2 || style==3,black=style==2 || style==4;
  string ink=black?"#000":"#fff",paper=black?"#fff":"#000";
  int W=(int)Math.Ceiling(bounds.Width*scale),H=(int)Math.Ceiling(bounds.Height*scale);
  if((long)W*H>610000000 || W>32000 || H>32000)throw new Exception("像素尺寸过大，请选择较低倍率");
  var b=new StringBuilder();
  b.AppendFormat("<svg xmlns='http://www.w3.org/2000/svg' width='{0}' height='{1}' viewBox='0 0 {2} {3}' preserveAspectRatio='none'>\n",W,H,F(bounds.Width),F(bounds.Height));
  if(!alpha)b.Append("<rect width='100%' height='100%' fill='"+paper+"'/>\n");
  if(!independent)b.Append("<path fill='"+ink+"' fill-rule='evenodd' d='");
  foreach(var path in shapes){
   if(independent)b.Append("<path fill='"+ink+"' fill-rule='"+(path.FillMode==FillMode.Alternate?"evenodd":"nonzero")+"' d='");
   var pts=path.PathPoints;var types=path.PathTypes;
   for(int i=0;i<pts.Length;i++){
    int kind=types[i]&7;b.Append(kind==0?'M':kind==1?'L':'C');
    int end=i+(kind==3?2:0);
    for(;i<=end;i++)b.Append(F(pts[i].X)).Append(',').Append(F(pts[i].Y)).Append(' ');
    i--;if((types[i]&128)!=0)b.Append("Z\n");
   }
   if(independent)b.Append("'/>\n");
  }
  if(!independent)b.Append("'/>");
  b.Append("</svg>");
  File.WriteAllText(prefix+".svg",b.ToString(),new UTF8Encoding(false));
  int pw=IsLogo?Math.Min(880,Math.Max(1,(int)(1200*bounds.Width/bounds.Height))):1800;
  Raster(prefix+"-预览.png",pw,(int)Math.Round(pw*bounds.Height/bounds.Width),96,4,false,black);
  Raster(prefix+".png",W,H,72*scale,4,alpha,black);
  return W+" × "+H+"   "+new[]{"","黑底白字","透明黑字","透明白字","白底黑字"}[style];
 }
 // Isolate glyphs including their counters so only visible patches need supersampling.
 IEnumerable<GraphicsPath> Groups(){
  if(independent){
   foreach(var p in shapes)yield return (GraphicsPath)p.Clone();
   yield break;
  }
  var list=new List<GraphicsPath>(shapes);
  while(list.Count>0){
   var group=new GraphicsPath(FillMode.Alternate);
   group.AddPath(list[list.Count-1],false);list.RemoveAt(list.Count-1);
   var box=group.GetBounds();box.Inflate(.08f,.08f);
   for(int j=list.Count-1;j>=0;j--){
    var rect=list[j].GetBounds();
    if(!rect.IntersectsWith(box))continue;
    group.AddPath(list[j],false);list.RemoveAt(j);
    if(!box.Contains(rect)){rect.Inflate(.08f,.08f);box=RectangleF.Union(box,rect);j=list.Count;}
   }
   yield return group;
  }
 }
 void Raster(string file,int W,int H,int dpi,int aa,bool alpha,bool black){
  float sx=W/bounds.Width,sy=H/bounds.Height;
  using(var bmp=new Bitmap(W,H,alpha?PixelFormat.Format32bppArgb:PixelFormat.Format8bppIndexed)){
   bmp.SetResolution(dpi,dpi);
   if(!alpha){
   var palette=bmp.Palette;
   for(int i=0;i<256;i++){int v=black?255-i:i;palette.Entries[i]=Color.FromArgb(v,v,v);}
   bmp.Palette=palette;
   }
   var dst=bmp.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadWrite,bmp.PixelFormat);
   try{
    foreach(var path in Groups())using(path){
     var rect=path.GetBounds();
     int x=Math.Max(0,(int)(rect.X*sx)-2),y=Math.Max(0,(int)(rect.Y*sy)-2);
     int w=Math.Min(W-x,(int)Math.Ceiling(rect.Right*sx)+2-x),h=Math.Min(H-y,(int)Math.Ceiling(rect.Bottom*sy)+2-y);
     if(w<=0||h<=0)continue;
     if((long)w*h*aa*aa>38000000)throw new Exception("连通区域过大，请调低倍率");
     using(var tile=new Bitmap(w*aa,h*aa,PixelFormat.Format32bppRgb))
     using(var m=new Matrix(sx*aa,0,0,sy*aa,-x*aa,-y*aa)){
      path.Transform(m);
      using(var g=Graphics.FromImage(tile)){
       g.SmoothingMode=SmoothingMode.AntiAlias;
       g.PixelOffsetMode=PixelOffsetMode.Half;
       g.FillPath(Brushes.White,path);
      }
      var src=tile.LockBits(new Rectangle(0,0,tile.Width,tile.Height),ImageLockMode.ReadOnly,tile.PixelFormat);
      try{Reduce(src,dst,x,y,w,h,aa,alpha,black);}finally{tile.UnlockBits(src);}
     }
    }
   }finally{bmp.UnlockBits(dst);}
   bmp.Save(file,ImageFormat.Png);
  }
 }
 static unsafe void Reduce(BitmapData src,BitmapData dst,int x,int y,int w,int h,int aa,bool alpha,bool black){
  int k=aa*aa;
  for(int i=0;i<h;i++){
   byte* row=(byte*)dst.Scan0+(y+i)*dst.Stride+x*(alpha?4:1);
   byte* pix=(byte*)src.Scan0+i*aa*src.Stride;
   for(int j=0;j<w;j++,pix+=4*aa){
    int total=0;
    for(int a=0;a<aa;a++){
     byte* q=pix+a*src.Stride;
     for(int b=0;b<aa;b++)total+=q[b*4];
    }
    int value=(total+k/2)/k;
    if(alpha){
     byte* dest=row+4*j;
     if(value>dest[3]){dest[3]=(byte)value;dest[0]=dest[1]=dest[2]=(byte)(black?0:255);}
    }else if(value>row[j])row[j]=(byte)value;
   }
  }
 }
}
