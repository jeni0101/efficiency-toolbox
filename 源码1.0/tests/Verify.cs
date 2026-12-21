using System;
using System.IO;
using System.Linq;
using System.Threading;
using SerialTool;

class Verify {
 static void Assert(bool b){if(!b)throw new Exception("断言失败");}
 static void Reject(Job job){
  try{job.Validate();}catch(ArgumentException){return;}
  throw new Exception("未拦截错误参数");
 }
 static void Main(string[] args){
  var j=new Job();
  Assert(j.Boxes==50&&j.Code(0)=="MU62720260600001G"&&j.Code(49)=="MU62720260600050G"&&j.Code(50)=="MU62720260600051G"&&j.Code(2499)=="MU62720260602500G");
  Reject(new Job{Start=99999,Count=2});Reject(new Job{Month="202613"});Reject(new Job{Format=3});Reject(new Job{Columns=0});Reject(new Job{Width=double.NaN});
  Assert(Job.EanCheck("400638133393")==1);
  var tail=new Job{Start=99,Count=53,Columns=4,Width=63.5,Height=21.8,GapX=2.8,Margin=8};
  Assert(tail.Quantity(1)==3&&tail.Sheet(1).Last().Value=="MU62720260600151G");
  string outRoot=args.Length>0?args[0]:"验收1.0";
  Directory.CreateDirectory(outRoot);
  string root=Path.Combine(outRoot,"tests_"+DateTime.Now.ToString("HHmmssfff"));
  Directory.CreateDirectory(root);
  File.WriteAllText(Path.Combine(outRoot,"latest.txt"),Path.GetFullPath(root),new System.Text.UTF8Encoding(false));
  var a4=new Job{Count=112,Cut=1,FixedSheet=true,TotalW=210,TotalH=297};
  var outer=new Job{Count=53,Cut=2,Extension=6,Padding=1.5,FixedSheet=true,TotalW=123.25,TotalH=60.75};
  var small=new Job{Cut=2,Extension=5,Count=51,FixedSheet=true,TotalW=210,TotalH=100};
  small.Validate();Assert(small.Cols==4&&small.Rows==4&&small.Pages==5);
  Assert(small.PageW==220&&small.PageH==110&&small.Quantity(4)==1);
  foreach(double bleed in new[]{0,0.1,1.25,5,14,99.1}){
   small.Extension=bleed;small.Validate();
   Assert(small.Pages==5&&small.PageW==210+2*bleed&&small.PageH==100+2*bleed);
   for(int p=0;p<small.Pages;p++){
    var outline=small.Cuts(small.Sheet(p).ToList()).Single();
    Assert(outline.X==bleed&&outline.Y==bleed&&outline.W==210&&outline.H==100);
   }
  }
  small.Extension=5;
  Reject(new Job{Cut=2,FixedSheet=true,TotalW=51.99});
  Reject(new Job{Cut=2,FixedSheet=true,TotalH=15.99});
  Reject(new Job{Cut=2,Extension=-1});
  var touch=new Job{Count=9,Columns=3,PerBox=9,Cut=1,GapX=0,GapY=0};
  var def=new Job{FixedSheet=true,Cut=1};
  Reject(new Job{FixedSheet=true,Cut=1,TotalW=63.999});
  Reject(new Job{FixedSheet=true,Cut=1,TotalH=27.99});
  Reject(new Job{Cut=1,Stroke=0});
  foreach(var n in new[]{a4,outer,touch,def})n.Validate();
  Assert(a4.Cols==3&&a4.Rows==10&&a4.Pages==5&&a4.First(2)==50&&a4.Quantity(4)==12);
  Assert(outer.Cols==2&&outer.Rows==2&&outer.Pages==14&&outer.Quantity(13)==3);
  Assert(def.Capacity==50&&def.Pages==50&&def.GridW==423&&def.GridH==184);
  foreach(var n in new[]{a4,outer,touch,def}){
   int index=0;
   for(int k=0;k<n.Pages;k++){
    var cells=n.Sheet(k).ToList();
    foreach(var c in cells){
     Assert(c.Index==index++&&c.X>=n.Margin&&c.Y>=n.Margin&&c.X+n.Width<=n.PageW-n.Margin&&c.Y+n.Height<=n.PageH-n.Margin);
    }
    var paths=n.Cuts(cells).ToList();
    Assert(paths.Count==(n.Cut==1?cells.Count:1));
    foreach(var p in paths)Assert(p.X>=n.Margin&&p.Y>=n.Margin&&p.X+p.W<=n.PageW-n.Margin&&p.Y+p.H<=n.PageH-n.Margin);
   }
   Assert(index==n.Count);
  }
  var jobs=new[]{j,tail,new Job{Format=1,Width=85,Count=5,PerBox=5},new Job{Format=2,Width=70,Count=5,PerBox=5},new Job{Format=3,Model="",Month="",Color="",Digits=10,Count=5,PerBox=5},new Job{Format=4,Model="4006381",Month="",Color="",Count=5,PerBox=5},new Job{Format=5,Model="12",Month="",Color="",Count=5,PerBox=5},new Job{Format=6,Model="123456",Month="",Color="",Count=5,PerBox=5},new Job{Model="CK-88",Month="",Color="",Digits=4,Count=2,PerBox=1,Label=false},a4,outer,touch,def,small};
  for(int i=0;i<jobs.Length;i++){
   var job=jobs[i];
   var dir=Export.Run(job,Path.Combine(root,i.ToString()),n=>{},CancellationToken.None);
   Console.WriteLine(job.Name+" "+job.Code(0)+" "+job.Code(job.Count-1)+" "+job.Module+"  "+dir);
  }
 }
}
