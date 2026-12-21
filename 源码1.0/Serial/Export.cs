using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Security;
using System.Threading;

namespace SerialTool {
 // Coordinates are in em units. The same outlines feed WPF, PDF and SVG.
 public sealed class Glyph {
  public string Svg, Pdf;
  static string F(double v){return Job.F(v);}
  static GraphicsPath Shape(FontFamily font,string s){
   var p=new GraphicsPath();
   using(var fmt=StringFormat.GenericTypographic)
    p.AddString(s,font,(int)FontStyle.Bold,1000,new PointF(0,0),fmt);
   return p;
  }
  public Glyph(char c){
   using(var font=new FontFamily("Consolas"))
   using(var refPath=Shape(font,"H"))
   using(var path=Shape(font,c.ToString())){
    var box=refPath.GetBounds();
    var pts=path.PathPoints;var types=path.PathTypes;
    var svg=new StringBuilder();var pdf=new StringBuilder();
    Func<int,string> at=i=>F(0.275+(pts[i].X-box.Left-box.Width/2)/1000)+" "+F((pts[i].Y-box.Top)/1000);
    for(int i=0;i<pts.Length;i++){
     int t=types[i]&7;
     string coords=at(i);
     if(t==3){coords+=" "+at(i+1)+" "+at(i+2);i+=2;}
     svg.Append(t==0?"M":t==1?"L":"C").Append(coords);
     pdf.Append(coords).Append(t==0?" m\n":t==1?" l\n":" c\n");
     if((types[i]&128)!=0){svg.Append("Z");pdf.Append("h\n");}
    }
    Svg=svg.ToString();Pdf=pdf.Append("f*\n").ToString();
   }
  }
 }
 sealed class VectorPdf:IDisposable {
  readonly FileStream stream;
  readonly List<long> offsets=new List<long>{0,0,0};
  readonly List<int> pages=new List<int>();
  static string F(double v){return Job.F(v);}
  const double Pt=72/25.4;
  readonly Job job;
  readonly bool print,cut;
  readonly Dictionary<char,int> glyphIds=new Dictionary<char,int>();
  void Write(string s){byte[] b=Encoding.ASCII.GetBytes(s);stream.Write(b,0,b.Length);}
  int Obj(string body,int id=0){
   if(id==0){id=offsets.Count;offsets.Add(0);}
   offsets[id]=stream.Position;
   Write(id+" 0 obj\n"+body+"\nendobj\n");return id;
  }
  int Data(string s,string keys=""){return Obj("<< "+keys+" /Length "+s.Length+" >>\nstream\n"+s+"\nendstream");}
  public VectorPdf(string name,Job j,Dictionary<char,Glyph> fonts,bool artwork=true,bool cutting=false){
   print=artwork;cut=cutting;job=j;stream=File.Create(name);
   Write("%PDF-1.4\n");
   Obj("<< /Type /Catalog /Pages 2 0 R >>",1);
   if(print)foreach(var kv in fonts)glyphIds.Add(kv.Key,Data(kv.Value.Pdf,"/Type /XObject /Subtype /Form /BBox [-1 -1 2 2] /Resources << >>"));
  }
  public void Page(List<Cell> cells){
   string width=F(job.PageW*Pt),height=F(job.PageH*Pt);
   var b=new StringBuilder("q\n"+"2.83464566929134 0 0 -2.83464566929134 0 "+height+" cm\n0 0 0 1 k\n");
   if(print)foreach(var cell in cells){
    cell.Bars((x,y,w,h)=>b.Append(F(x)+" "+F(y)+" "+F(w)+" "+F(h)+" re\n"));
    b.Append("f\n");
    cell.Letters((c,x,y,e)=>b.Append("q "+F(e)+" 0 0 "+F(e)+" "+F(x)+" "+F(y)+" cm /g"+(int)c+" Do Q\n"));
   }
   if(cut){
    b.Append("/Knife CS 1 SCN "+F(job.Stroke)+" w 0 J 0 j\n");
    foreach(var path in job.Cuts(cells))b.Append(path.Path(true)).Append(" S\n");
   }
   int content=Data(b.Append("Q\n").ToString());
   pages.Add(Obj("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 "+width+" "+height+"] /Contents "+content+" 0 R >>"));
  }
  public void Finish(){
   var fonts=string.Join(" ",glyphIds.Select(g=>"/g"+(int)g.Key+" "+g.Value+" 0 R"));
   string ink=cut?"/ColorSpace << /Knife [/Separation /CutContour /DeviceCMYK << /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 1 0 0] /N 1 >>] >> ":"";
   Obj("<< /Type /Pages /Resources << "+ink+"/XObject << "+fonts+" >> >> /Count "+pages.Count+" /Kids ["+string.Join(" ",pages.Select(i=>i+" 0 R"))+"] >>",2);
   long start=stream.Position;
   Write("xref\n0 "+offsets.Count+"\n0000000000 65535 f \n");
   for(int i=1;i<offsets.Count;i++)Write(offsets[i].ToString("D10")+" 00000 n \n");
   Write("trailer\n<< /Size "+offsets.Count+" /Root 1 0 R >>\nstartxref\n"+start+"\n%%EOF\n");
  }
  public void Dispose(){stream.Dispose();}
 }
 public static class Export {
  static string F(double v){return Job.F(v);}
  static void Svg(string name,Job j,List<Cell> cells,Dictionary<char,Glyph> glyphs,bool cutOnly=false){
   string w=F(j.PageW),h=F(j.PageH);
   using(var file=new StreamWriter(name,false,new UTF8Encoding(false))){
    file.WriteLine("<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='"+w+"mm' height='"+h+"mm' viewBox='0 0 "+w+" "+h+"'>");
    if(cutOnly){
     file.WriteLine("<g id='CutContour' fill='none' stroke='#ff00ff' stroke-width='"+F(j.Stroke)+"'>");
     foreach(var path in j.Cuts(cells))file.WriteLine("<path d='"+path.Path(false)+"'/>");
     file.WriteLine("</g></svg>");return;
    }
    file.WriteLine("<defs>");
    foreach(var g in glyphs)file.WriteLine("<path id='g"+(int)g.Key+"' fill-rule='evenodd' d='"+g.Value.Svg+"'/>");
    file.WriteLine("</defs>");
    foreach(var cell in cells){
     file.Write("<g id='sn"+(cell.Index+1)+"'><title>"+SecurityElement.Escape(cell.Value)+"</title><path d='");
     cell.Bars((x,y,b,a)=>file.Write("M"+F(x)+" "+F(y)+"h"+F(b)+"v"+F(a)+"h-"+F(b)+"Z"));
     file.WriteLine("'/>");
     cell.Letters((c,x,y,e)=>file.WriteLine("<use xlink:href='#g"+(int)c+"' transform='translate("+F(x)+" "+F(y)+") scale("+F(e)+")'/>"));
     file.WriteLine("</g>");
    }
    file.WriteLine("</svg>");
   }
  }
  static string Csv(string s){
   if("=+-@".Contains(s[0])||s.All(char.IsDigit))s="'"+s;
   return "\""+s.Replace("\"","\"\"")+"\"";
  }
  public static string Run(Job j,string root,Action<int> report,CancellationToken stop){
   j.Validate();
   string tag=DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N").Substring(0,6);
   string dir=Path.Combine(root,"生成中_"+tag);
   string dest=Path.Combine(root,"流水码_"+j.Start.ToString("D"+j.Digits)+"-"+j.Last.ToString("D"+j.Digits)+"_"+tag);
   var fonts=new Dictionary<char,Glyph>();
   if(j.Label)foreach(char c in (j.Code(0)+"0123456789").Distinct())if(c!=' ')fonts.Add(c,new Glyph(c));
   Directory.CreateDirectory(dir);
   string svgRoot=Path.Combine(dir,"每箱SVG");
   if(j.Svg)Directory.CreateDirectory(svgRoot);
   using(var pdf=new VectorPdf(Path.Combine(dir,"整批条码.pdf"),j,fonts))
   using(var knife=j.Cut==0?null:new VectorPdf(Path.Combine(dir,"刀线.pdf"),j,fonts,false,true))
   using(var proof=j.Cut==0?null:new VectorPdf(Path.Combine(dir,"条码与刀线.pdf"),j,fonts,true,true))
   using(var rows=new StreamWriter(Path.Combine(dir,"流水明细.csv"),false,Encoding.UTF8))
   using(var list=new StreamWriter(Path.Combine(dir,"分箱范围.csv"),false,Encoding.UTF8))
   using(var raw=new StreamWriter(Path.Combine(dir,"原始编号.txt"),false,new UTF8Encoding(false))){
    rows.WriteLine("箱号,箱内序号,行,列,完整编号,总页码,箱内页码");list.WriteLine("箱号,数量,首号,末号,起始页,结束页");
    string knifeRoot=Path.Combine(dir,"刀线SVG");
    if(j.Svg&&j.Cut!=0)Directory.CreateDirectory(knifeRoot);
    for(int page=0;page<j.Pages;page++){
     stop.ThrowIfCancellationRequested();
     int box=j.Box(page),qty=j.BoxQuantity(box),first=box*j.PerBox;
     var cells=j.Sheet(page).ToList();
     pdf.Page(cells);
     if(knife!=null){knife.Page(cells);proof.Page(cells);}
     if(j.Svg){
      string file="箱_"+(box+1).ToString("D4")+(j.PerBoxPages==1?"":"_页_"+(page%j.PerBoxPages+1).ToString("D3"))+".svg";
      Svg(Path.Combine(svgRoot,file),j,cells,fonts);
      if(knife!=null)Svg(Path.Combine(knifeRoot,file),j,cells,fonts,true);
     }
     if(j.Offset(page)==0)list.WriteLine((box+1)+","+qty+","+Csv(j.Code(first))+","+Csv(j.Code(first+qty-1))+","+(page+1)+","+(page+(qty+j.Capacity-1)/j.Capacity));
     for(int k=0;k<cells.Count;k++){
      rows.WriteLine((box+1)+","+(j.Offset(page)+k+1)+","+(1+k/j.Cols)+","+(1+k%j.Cols)+","+Csv(cells[k].Value)+","+(page+1)+","+(page%j.PerBoxPages+1));
      raw.WriteLine(cells[k].Value);
     }
     report(page+1);
    }
    pdf.Finish();if(knife!=null){knife.Finish();proof.Finish();}
   }
   string knifeNote=j.Cut==0?"无刀线":(j.Cut==1?"单码刀线，每边外扩 ":"整版刀线 "+F(j.DieW)+" × "+F(j.DieH)+" mm，画布每边外扩 "+F(j.Extension)+" mm，刀线最小内距 ")+F(j.Padding)+" mm，线宽 "+F(j.Stroke)+" mm。整批条码.pdf 用于印刷，刀线.pdf 只含刀线，条码与刀线.pdf 含 CutContour 专色。";
   File.WriteAllText(Path.Combine(dir,"规格.txt"),j.Name+"   "+j.Code(0)+" 至 "+j.Code(j.Count-1)+"\r\n共 "+j.Count+" 个，每箱 "+j.PerBox+" 个，"+j.Boxes+" 箱，共 "+j.Pages+" 页，每页最多 "+j.Capacity+" 个，每行 "+j.Cols+" 列\r\n单码含静区 "+F(j.Width)+" × "+F(j.Height)+" mm，条高 "+F(j.BarH)+" mm\r\n横距 "+F(j.GapX)+" mm，纵距 "+F(j.GapY)+" mm"+(j.Board?"":"，最小页边距 "+F(j.Margin)+" mm")+"\r\n画布 "+F(j.PageW)+" × "+F(j.PageH)+" mm\r\n"+knifeNote+"\r\n打印请选择实际大小 100%，先打印试扫。纯数字和公式开头的 CSV 字段带保护单引号，导入系统用原始编号.txt。",Encoding.UTF8);
   Directory.Move(dir,dest);return dest;
  }
 }
}
