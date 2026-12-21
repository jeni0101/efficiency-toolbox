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
using System.Reflection;
using System.Text.RegularExpressions;
using Toolbox.Core;
using Toolbox.AI;
using V=System.Drawing.PointF;
using Poly=System.Collections.Generic.List<System.Drawing.PointF>;

class Batch {
 public Dictionary<string,Dictionary<int,Selection>> Regions=new Dictionary<string,Dictionary<int,Selection>>();
 public Dictionary<string,int> Styles=new Dictionary<string,int>(),LogoStyles=new Dictionary<string,int>();
 public bool Folders,Positions;
 public int Scale=20,Page=0,Style=0;
 public bool Smooth=true,Split=true;
 public string Destination;
 public Action<int,string> State=(i,s)=>{};
 public Action<int,int,string> Progress=null;
 public string Root;
 public string TaskId=null;
 public string ConflictPolicy=SettingsStore.ConflictAutoSuffix;
 public Action<string,string> Log;
 public volatile bool Stop;
 public static IEnumerable<string> Expand(IEnumerable<string> input){
  return input.SelectMany(x=>Directory.Exists(x)?Directory.GetFiles(x,"*.pdf"):new[]{x})
   .Where(x=>File.Exists(x)&&Path.GetExtension(x).Equals(".pdf",StringComparison.OrdinalIgnoreCase))
   .Select(x=>Path.GetFullPath(x)).Distinct(StringComparer.OrdinalIgnoreCase);
 }
 public static string Model(string file){
    string name=Path.GetFileNameWithoutExtension(file);
    var code=Regex.Match(name,@"(?:CK|CX|^T|^\d+X--H)-?\d+[A-Za-z]*(?:\s+[AB](?=-))?(?:\+CM-?\d+[A-Za-z]*)?",RegexOptions.IgnoreCase);
    string model=Regex.Replace(code.Success?code.Value:name.Trim(),@"\s+","_");
    var edition=Regex.Match(name,@"\((\d+)\)\s*$");
    if(edition.Success)model+="_"+edition.Groups[1].Value;
    if(model.Length>28)model=model.Substring(0,28);
    if(model.Length==0)model="PDF";
   return model;
 }
 public int Run(string[] files){
  int missing=0,errors=0,done=0,skips=0,brands=0;
  Directory.CreateDirectory(Root);
  string batchTag=DateTime.Now.ToString("yyyyMMdd_HHmmss_fff",CultureInfo.InvariantCulture)+"_"+Guid.NewGuid().ToString("N").Substring(0,4);
  if(!string.IsNullOrWhiteSpace(TaskId)){
   string shortTask=OutputPathGuard.SanitizeSegment(TaskId,"task");
   if(shortTask.Length>12)shortTask=shortTask.Substring(shortTask.Length-12);
   batchTag=batchTag+"_"+shortTask;
  }
  string folder=OutputPathGuard.ResolveUniqueDirectory(Root,batchTag,ConflictPolicy);
  Destination=folder;
  Action<string,string> log=Log??((s,p)=>{});
   for(int i=0;i<files.Length && !Stop;i++){
    string file=files[i];
    string name=Path.GetFileNameWithoutExtension(file),model=Model(file);
    string tag=(i+1).ToString("00")+"_"+model;
    string dir=Folders?OutputPathGuard.ResolveUniqueDirectory(folder,tag,ConflictPolicy):folder;
    string stem=Folders?model:tag;
    int style,logoStyle;
    if(!Styles.TryGetValue(file,out style)||style<0)style=Style;
    if(!LogoStyles.TryGetValue(file,out logoStyle)||logoStyle<=0)logoStyle=(style==3||style==1)?3:2;
    State(i,"正在导出");
    if(Progress!=null)Progress(i,files.Length,name);
    log("正在处理 "+(i+1)+" / "+files.Length+"   "+name,null);
    try{
     int before=done;Dictionary<int,Selection> regions;Regions.TryGetValue(file,out regions);
     Pdf.Process(file,Page,Smooth,(page,art)=>{
      if(Stop)throw new OperationCanceledException();
      if(Split)art.Split();
      Directory.CreateDirectory(dir);
      string prefix=Path.Combine(dir,stem+"_P"+page+"@"+Scale+"x");
      string detail="P"+page+"   "+art.Mode+"   "+art.Count+" 条路径   "+art.Export(prefix,Scale,style);
      if(art.Logo!=null){
       string logo=Path.Combine(dir,stem+"_P"+page+"_Logo@"+Scale+"x");
       detail+=(art.Proof!=null?"   Logo 标样 ":"   Logo ")+art.Logo.Export(logo,Scale,logoStyle);
       if(Positions)File.WriteAllText(logo+"-位置.txt",art.Position(Scale),Encoding.UTF8);
       brands++;
      }
      log(detail,prefix+"-预览.png");done++;
     },(page,why)=>{string note="P"+page+"   跳过 · "+why;log(note,null);skips++;},regions);
     if(done==before){State(i,"无键位 · 查看原页");missing++;}else State(i,"已完成");
    }catch(OperationCanceledException){State(i,"已停止");break;}
    catch(Exception ex){State(i,"异常");errors++;log("失败 · "+model+" · "+ex.Message,null);}
   }
   if(Progress!=null)Progress(files.Length,files.Length,Stop?"已停止":"处理完成");
   string status=(Stop?"已停止":"处理完成")+"    成功 "+done+" 页    Logo "+brands+" 个    跳过 "+skips+" 页"+(missing>0?"   无键位 "+missing+" 份":"")+"    异常 "+errors+" 份";
   log(status,null);
  return errors+missing;
 }
 private static int _hostResolverInstalled;
 internal static void EnsureHostAssemblyResolver(){
  if(Interlocked.Exchange(ref _hostResolverInstalled,1)!=0)return;
  AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){
   try{
    if(string.IsNullOrEmpty(e.Name))return null;
    AssemblyName req=new AssemblyName(e.Name);
    Assembly hostAsm=typeof(Batch).Assembly;
    string hostName=hostAsm.GetName().Name;
    if(string.Equals(req.Name,hostName,StringComparison.OrdinalIgnoreCase)
       || string.Equals(req.Name,"提效工具箱",StringComparison.OrdinalIgnoreCase))
     return hostAsm;
   }catch{}
   return null;
  };
 }
 [STAThread]
 static int Main(string[] args){
  try{
   EnsureHostAssemblyResolver();
   OpenAiClient.EnsureTlsConfigured();
   if(args.Contains("--batch")){
    var batch=new Batch();
    var names=new List<string>();
    foreach(string s in args){
     if(s=="--batch")continue;
     if(s.StartsWith("--out="))batch.Root=s.Substring(6);
     else if(s.StartsWith("--scale="))batch.Scale=int.Parse(s.Substring(8));
     else if(s.StartsWith("--page="))batch.Page=int.Parse(s.Substring(7));
     else if(s.StartsWith("--style="))batch.Style=int.Parse(s.Substring(8));
     else if(s=="--keep-logo")batch.Split=false;
     else if(s=="--folders")batch.Folders=true;
     else if(s=="--positions")batch.Positions=true;
     else if(s=="--raw")batch.Smooth=false;
     else names.Add(s);
    }
    var files=Expand(names).ToArray();
    if(files.Length==0 || batch.Root==null || batch.Scale<1 || batch.Scale>20 || batch.Page<0 || batch.Style<0 || batch.Style>4)return 2;
    batch.Log=(s,p)=>Console.WriteLine(s);
    return batch.Run(files)>0?1:0;
   }
   UiTheme.EnsureGlobalTypographyDefaults();
   return Studio.Open(args);
  }catch(Exception e){
   if(!args.Contains("--batch"))MessageBox.Show(e.Message,ToolboxIdentity.DisplayTitle);
   else Console.Error.WriteLine(e.ToString());
   return 3;
  }
 }
}
