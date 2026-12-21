using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Reflection;
class Check {
 public static void Snap(Window w,string path){
  w.UpdateLayout();
  var b=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);
  b.Render(w);
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(b));
  Directory.CreateDirectory("验收1.0");
  using(var stream=File.Create("验收1.0/"+path+".png"))png.Save(stream);
 }
 [STAThread] static int Main(string[] args){
  try{
   string isoCfg = Path.Combine(Path.GetFullPath("验收1.0"), "_iso_cfg_check_" + Guid.NewGuid().ToString("N").Substring(0, 6));
   Directory.CreateDirectory(isoCfg);
   Environment.SetEnvironmentVariable("TOOLBOX_CONFIG_DIR", isoCfg);
   var a=new Application();
   a.DispatcherUnhandledException+=(s,e)=>{Console.WriteLine(e.Exception);Environment.Exit(3);};
   var st=new Studio();var w=st.win;w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.Manual;w.Left=-5000;w.Top=-4000;
   w.ContentRendered+=async(s,e)=>{
    if(w.Tag!=null)return;w.Tag=1;
    try{await st.WorkspaceTest();if(args.Length>0)await st.Test(args);w.Close();}
    catch(Exception ex){Console.WriteLine(ex);a.Shutdown(8);}
   };
   return a.Run(w);
  }catch(Exception ex){Console.WriteLine(ex);return 4;}
 }
}
partial class Studio {
 public async Task WorkspaceTest(){
  CheckThat(current=="home"&&Application.Current.Windows.Count==1,"one home window");
  Check.Snap(win,"home");
  SetGlobalOutputRoot(Path.GetFullPath("验收1.0/tooltest"), false);
  SelectPage("sn");
  await Task.Delay(120);
  CheckThat(current=="sn"&&serial!=null&&serial.Current!=null&&Application.Current.Windows.Count==1,"serial opens inside main window");
  Check.Snap(win,"serial");
  Func<string,TextBox> box=n=>(TextBox)serial.View.FindName(n);
  box("TW").Text="210";box("TH").Text="100";box("Margin").Text="5";box("Count").Text="51";
  CheckThat(serial.Current.Board&&serial.Current.PageW==220&&serial.Current.PageH==110,"210x100 becomes 220x110");
  box("TW").Text="40";CheckThat(serial.Current==null,"block undersize");
  box("TW").Text="210";
  var run=(Button)serial.View.FindName("Run");
  run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
  SelectPage("art");await Task.Delay(80);Check.Snap(win,"art");
  SelectPage("home");SelectPage("sn");
  CheckThat(box("Count").Text=="51"&&box("TW").Text=="210","restore page inputs");
  for(int i=0;i<150&&serial.Busy;i++)await Task.Delay(100);
  CheckThat(!serial.Busy&&Directory.GetFiles(root,"刀线.pdf",SearchOption.AllDirectories).Length>0,"background export");
  var other=OpenAnother("sn");other.win.ShowInTaskbar=false;other.win.Left=-5000;other.win.Top=-4000;
  CheckThat(other.serial.Current.Count==100&&serial.Current.Count==51&&Application.Current.Windows.Count==2,"isolated parallel window");
  other.win.Close();CheckThat(Application.Current.Windows.Count==1,"close one");
  win.Width=930;win.Height=620;await Task.Delay(135);Check.Snap(win,"small-serial");
  SelectPage("home");await Task.Delay(135);Check.Snap(win,"small-home");
  win.Width=1240;win.Height=840;SelectPage("art");await Task.Delay(130);
 }
 void CheckThat(bool ok,string name){
  if(!ok)throw new Exception("FAILED: "+name);
  Console.WriteLine("OK "+name);
 }
 async Task Switch(int j){
  Queue.SelectedIndex=j;
  for(int a=0;a<150 && plans.Count==0;a++)await Task.Delay(100);
  win.UpdateLayout();CheckThat(plans.Count>0 && plans[index].Keys!=null,"load "+j);
 }
 Point ScreenAt(Point pos){
  var r=plans[index].Size;
  return Scene.TranslatePoint(new Point(pos.X*Scene.ActualWidth/r.Width,pos.Y*Scene.ActualHeight/r.Height),Area);
 }
 void Press(string name){B(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
 Point FindTarget(){
  var p=plans[index];
  for(int y=-60;y<=60;y++)for(int x=-245;x<=245;x++){
   var test=new Point(Area.ActualWidth/2+x,Area.ActualHeight/2+y);
   int i=Hit(test);
   if(i>=0 && p.Hits[i].FillContains(Local(test)) && p.Hits[i].Bounds.Width>3 && p.Hits[i].Bounds.Height>4)return test;
  }
  throw new Exception("No shape");
 }
 public async Task Test(string[] args){
  root=Path.GetFullPath("验收1.0/mixed");
  Add(args);await Switch(0);
  Get<ComboBox>("Scale").SelectedIndex=3;
  Get<ComboBox>("FileStyle").SelectedIndex=5;
  Get<ComboBox>("LogoStyle").SelectedIndex=3;
  Zoom(5);Press("Pick");
  int count=plans[index].Hits.Count;
  var pt=FindTarget();Hover(pt);
  Check.Snap(win,"pick");
  int picked=Hit(pt);
  Begin(pt);Finish(pt);
  CheckThat(plans[index].Hits.Count==count-1 && tool==PointTool && zoom==5 && !plans[index].Cuts.Any(c=>c.Id==picked),"point and zoom");
  pt=FindTarget();Begin(pt);Finish(pt);CheckThat(plans[index].Hits.Count==count-2,"repeat");
  Press("Undo");CheckThat(plans[index].Hits.Count==count-1,"undo one");
  Press("Lasso");
  var center=ScreenAt(plans[index].Hits[Hit(FindTarget())].Bounds.TopLeft);
  var poly=new[]{new Point(-14,-22),new Point(98,-10),new Point(57,7),new Point(76,72),new Point(-20,56)}.Select(p=>new Point(p.X+center.X,p.Y+center.Y)).ToArray();
  Begin(poly[0]);foreach(var p in poly.Skip(1))Drag(p);win.UpdateLayout();Check.Snap(win,"lasso");
  Finish(poly[4]);int after=plans[index].Hits.Count;
  CheckThat(after<count-1 && tool==Free && zoom==5,"lasso "+after);Press("Undo");
  CheckThat(plans[index].Hits.Count==count-1,"undo lasso");
  Press("Exclude");Begin(new Point(10,10));Finish(new Point(Area.ActualWidth-10,Area.ActualHeight-10));
  CheckThat(plans[index].Hits.Count<count-1,"frame");Press("Undo");Zoom(1);
  Begin(new Point(0,0));Finish(new Point(Area.ActualWidth,Area.ActualHeight));
  CheckThat(plans[index].Hits.Count==count-1 && items[0].Regions[1].Omit.Length==1,"prevent excessive removal");
  await Switch(1);CheckThat(Index("FileStyle")==0 && Index("LogoStyle")==0,"no leakage");
  Get<ComboBox>("FileStyle").SelectedIndex=4;
  await Switch(2);Get<ComboBox>("FileStyle").SelectedIndex=3;
  await Switch(3);Get<ComboBox>("FileStyle").SelectedIndex=2;
  await Switch(0);
  CheckThat(Index("FileStyle")==5 && Index("LogoStyle")==3 && plans[0].Hits.Count==count-1,"restore style and edits");
  Check.Snap(win,"perfile");
  win.Width=930;win.Height=620;await Task.Delay(300);Check.Snap(win,"small");
  await Run();
  CheckThat(items.All(x=>x.Status=="已完成"),"export success");
  CheckThat(!Directory.GetDirectories(lastDir).Any() && !Directory.GetFiles(lastDir,"*.txt").Any(),"flat, no txt");
  var svgs=Directory.GetFiles(lastDir,"*.svg").OrderBy(x=>x).ToList();
  Console.WriteLine(lastDir);
  CheckThat(svgs.Count==5,"no collisions");
  CheckThat(File.ReadAllText(svgs.Single(x=>x.Contains("CX30BL")&&!x.Contains("Logo"))).Split(new[]{"<path "},StringSplitOptions.None).Length-1==417,"edited SVG");
  Press("Undo");CheckThat(plans[index].Hits.Count==count,"restore all");
 }
}
