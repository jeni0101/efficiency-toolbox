using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Threading;
using D=System.Drawing;

class ProofTest {
 static string Outline(string s){
  var sb=new StringBuilder("q 0.08 0.16 0.26 rg 18 0 0 -18 43 94 cm\n");
  foreach(char c in s){
   if(c!=' ')sb.Append(new SerialTool.Glyph(c).Pdf);
   sb.Append("1 0 0 1 .55 0 cm\n");
  }
  return sb.Append("Q\n").ToString();
 }
 static string Text(int x,int y,int size,string s){
  return "BT /F "+size+" Tf "+x+" "+y+" Td ("+s+") Tj ET\n";
 }
 static string StreamData(string s,string attr=""){return "<< "+attr+" /Length "+s.Length+" >>\nstream\n"+s+"\nendstream";}
 public static void Sample(string path,bool edit,int count=1,int width=420,bool reorder=false,string move=null,int height=264){
  string front="0.96 0.97 0.99 rg 18 18 384 228 re f\n0.10 0.19 0.34 rg 18 158 384 88 re f\n"+
   "1 1 1 rg "+Text(42,211,23,"NORTH   /   75")+Text(43,181,10,"WIRELESS MECHANICAL KEYBOARD")+
   ".12 .2 .3 rg "+Text(43,127,13,"MODEL   "+(edit?"KT-732":"KT-731"))+Outline(edit?"BATTERY 800mAh":"BATTERY 500mAh")+
   ".28 .38 .52 rg "+Text(43,42,9,"USB-C     /     BLUETOOTH     /     2.4 GHz")+
   "q 48 0 0 48 319 74 cm /Im Do Q\n";
  string border=".52 .64 .85 RG .45 w [4 3] 0 d 12 12 396 240 re S\n";
  string content=reorder?border+front:front+border;
  if(move!=null)content="q "+move+" cm\n"+content+"Q\n";
  string ix=String.Join(" ",Enumerable.Range(0,count).Select(i=>(6+i)+" 0 R"));
  var objs=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>","<< /Type /Pages /Count "+count+" /Kids ["+ix+"] >>",
   "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold >>",
   StreamData(content),StreamData((edit?"F48B52":"2766DD")+" 172F56 172F56 597795>","/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /ASCIIHexDecode")};
  for(int i=0;i<count;i++)objs.Add("<< /Type /Page /Parent 2 0 R /Resources << /Font << /F 3 0 R >> /XObject << /Im 5 0 R >> >> /MediaBox [0 0 "+width+" "+height+"] /Contents 4 0 R >>");
  var src=new StringBuilder("%PDF-1.4\n");var entry=new StringBuilder("xref\n0 "+(objs.Count+1)+"\n0000000000 65535 f \n");
  for(int i=0;i<objs.Count;i++){
   entry.Append(src.Length.ToString("D10")+" 00000 n \n");src.Append((i+1)+" 0 obj\n"+objs[i]+"\nendobj\n");
  }
  int start=src.Length;
  src.Append(entry).Append("trailer\n<< /Size "+(objs.Count+1)+" /Root 1 0 R >>\nstartxref\n"+start+"\n%%EOF\n");
  File.WriteAllText(path,src.ToString(),Encoding.ASCII);
 }
 static D.Bitmap LabelImage(string value){
  var b=new D.Bitmap(720,132);
  using(var g=D.Graphics.FromImage(b))using(var font=new D.Font("Microsoft YaHei",48,D.FontStyle.Regular,D.GraphicsUnit.Pixel)){
   g.Clear(D.Color.White);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
   g.DrawString(value,font,D.Brushes.Black,40,30);
  }
  return b;
 }
 static ProofResult Pair(string old,string newer,string tag,int page=0){
  var job=new ProofJob{Before=old,After=newer,Folder=Path.GetFullPath("验收1.0/"+tag)};
  job.Run();return job.Pages[page];
 }
 public static void Check(bool condition,string label){
  if(!condition)throw new Exception("FAILED "+label);
  Console.WriteLine("OK "+label);
 }
 [STAThread] public static int Main(){
  try{
   Directory.CreateDirectory("验收1.0");
   string isoCfg=Path.Combine(Path.GetFullPath("验收1.0"),"_iso_cfg_proof_"+Guid.NewGuid().ToString("N").Substring(0,6));
   Directory.CreateDirectory(isoCfg);
   Environment.SetEnvironmentVariable("TOOLBOX_CONFIG_DIR",isoCfg);
   string a="验收1.0/旧版.pdf",b="验收1.0/新版.pdf",c="验收1.0/多页.pdf",d="验收1.0/重排.pdf";
   Sample(a,false);Sample(b,true);Sample(c,false,2,425);Sample(d,false,1,420,true);
   Check(!Pair(a,a,"same").Changed,"identical");
   Check(!Pair(a,d,"reorder").Changed,"drawing order without visible impact");
   Check(Pair(a,c,"add",1).Status.Contains("新增"),"added page");
   Check(Pair(c,a,"delete",1).Status.Contains("缺页"),"missing page");
   Check(Pair(c,a,"resize").Status.Contains("画板变化"),"dimensions");
   string moved="验收1.0/整体移位.ai",resized="验收1.0/缩放.pdf",changed="验收1.0/缩放改动.ai";
   Sample(moved,false,1,620,false,"1 0 0 1 71.42 26.75",360);
   Sample(resized,false,1,640,false,"1.25 0 0 1.25 71.42 26.75",380);
   Sample(changed,true,1,640,false,"1.25 0 0 1.25 71.42 26.75",380);
   foreach(var f in new[]{moved,resized,changed}){
    var pair=Pair(a,f,Path.GetFileNameWithoutExtension(f));
    Console.WriteLine(pair+" "+pair.Notes);
    Check(pair.Aligned && pair.Boxes.Count==(f==changed?3:0),"aligned "+f);
   }
   var locked=new ProofJob{Before=a,After=moved,Folder=Path.GetFullPath("验收1.0/locked"),DisableAlignment=true};
   locked.Run();Check(!locked.Pages[0].Aligned && locked.Pages[0].Boxes.Count>0,"disable alignment");
   using(var x=new D.Bitmap(100,100))using(var y=new D.Bitmap(100,100))using(var z=new D.Bitmap(100,100)){
    y.SetPixel(99,99,D.Color.FromArgb(0,0,1));
    Check(ProofJob.Diff(x,y,z,12,CancellationToken.None).Count==0&&ProofJob.Diff(x,y,z,1,CancellationToken.None).Single().X==99,"one-pixel threshold at edge");
   }
   using(var x=new D.Bitmap(120,100))using(var y=new D.Bitmap(120,100))using(var z=new D.Bitmap(120,100)){
    using(var g=D.Graphics.FromImage(x)){g.Clear(D.Color.White);g.FillRectangle(D.Brushes.Black,18,10,5,44);}
    using(var g=D.Graphics.FromImage(y)){g.Clear(D.Color.White);g.FillRectangle(D.Brushes.Black,19,10,5,44);}
    foreach(int level in new[]{12,1})Check(ProofJob.Diff(x,y,z,level,CancellationToken.None,true).Count==0,"tolerate edge rounding");
    using(var g=D.Graphics.FromImage(y)){g.FillRectangle(D.Brushes.Black,30,30,2,2);g.FillRectangle(D.Brushes.Black,88,20,1,48);}
    foreach(int level in new[]{12,1})Check(ProofJob.Diff(x,y,z,level,CancellationToken.None,true).Count==2,"punctuation and hairline");
    using(var g=D.Graphics.FromImage(y)){g.Clear(D.Color.FromArgb(254,255,255));}
    using(var g=D.Graphics.FromImage(x)){g.Clear(D.Color.White);}
    Check(ProofJob.Diff(x,y,z,1,CancellationToken.None,true).Count==1 && ProofJob.Diff(x,y,z,12,CancellationToken.None,true).Count==0,"faint solid color");
   }
   using(var left=LabelImage("额定电压 220V"))using(var right=LabelImage("额定电压 230V"))using(var ocr=new ProofOcr()){
    var notes=ocr.Read(left,right,new List<D.Rectangle>{new D.Rectangle(45,30,470,65)},CancellationToken.None);Console.WriteLine(notes);
    Check(notes.Contains("电压")&&notes.Contains("220")&&notes.Contains("230"),"Chinese bitmap OCR");
   }
   var die=Path.GetFullPath("流水码插件/整版刀线示例.pdf");
   if(File.Exists(die)){
    var test=new ProofJob{Before=die,After=die,Folder=Path.GetFullPath("验收1.0/刀线自比")};
    test.Run();Check(test.Pages.All(p=>!p.Changed),"same die-line file across "+test.Pages.Count+" pages");
   }
   var cancel=new CancellationTokenSource();cancel.Cancel();
   try{new ProofJob{Before=a,After=b,Folder="验收1.0/cancel",Stop=cancel.Token}.Run();throw new Exception("cancellation ignored");}
   catch(OperationCanceledException){Check(true,"cancellation");}
   var app=new Application();var studio=new Studio();var w=studio.win;
   w.WindowStartupLocation=WindowStartupLocation.Manual;w.ShowInTaskbar=false;w.Left=-5000;w.Top=-4000;
   w.ContentRendered+=async(s,e)=>{
    if(w.Tag!=null)return;w.Tag=1;
    try{
     await studio.WorkspaceTest();await studio.ProofCheck(Path.GetFullPath(a),Path.GetFullPath(b));
     w.Close();
    }catch(Exception ex){Console.WriteLine(ex);app.Shutdown(2);}
   };
   return app.Run(w);
  }catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
}
partial class Studio {
 public async Task ProofCheck(string a,string b){
  SelectPage("proof");await Task.Delay(100);Check.Snap(win,"empty");
  var mode=proof.Get<ComboBox>("Sensitivity");
  mode.SelectedIndex=2;
  ProofTest.Check(!proof.Get<CheckBox>("Align").IsEnabled,"raw bypasses alignment");
  mode.SelectedIndex=0;
  ProofTest.Check(proof.Get<CheckBox>("Align").IsEnabled,"normal alignment control");
  proof.Set(a,b);
  var task=proof.Run();SelectPage("home");await task;SelectPage("proof");await Task.Delay(150);
  var detail=proof.Get<TextBox>("Detail").Text;Console.WriteLine(detail);
  var page=proof.Get<ListBox>("PageList").SelectedItem as ProofResult;
  Check.Snap(win,"proof");
  ProofTest.Check(page!=null&&page.Boxes.Count==3,"model number, outlined digit and replaced image");
  ProofTest.Check(detail.Contains("KT-731")&&detail.Contains("KT-732")&&detail.Contains("旧版独有"),"text and vector layers");
  proof.Get<Button>("Next").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  await Task.Delay(120);Check.Snap(win,"crop");
  ProofTest.Check(proof.Get<Image>("Right").Source!=null,"paired crops");
  proof.Get<Button>("Whole").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  proof.Get<RadioButton>("Diff").IsChecked=true;await Task.Delay(100);
  var img=proof.Get<Image>("Left");var box=page.Boxes[2];
  proof.Inspect(new Point(img.ActualWidth*(box.X+box.Width/2.0)/page.Width,img.ActualHeight*(box.Y+box.Height/2.0)/page.Height));
  ProofTest.Check(proof.Get<TextBlock>("Counter").Text=="3 / 3"&&proof.Get<RadioButton>("Pair").IsChecked==true,"click target enters paired view");
  await Task.Delay(120);Check.Snap(win,"battery");
  win.Width=930;win.Height=620;await Task.Delay(130);Check.Snap(win,"small-proof");
  ProofTest.Check(detail.Contains("500")&&detail.Contains("800"),"offline OCR on outlined text");
 }
}
