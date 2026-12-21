using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

// Detection and CTC recognition on the CPU. Never use model output to
// suppress a visual difference or replace the PDF text comparison.
sealed class ProofOcr : IDisposable {
 InferenceSession detector,reader;
 string[] chars;
 string failure;
 public void Dispose(){
  if(reader!=null)reader.Dispose();
  if(detector!=null)detector.Dispose();
 }
 void Init(){
  if(reader!=null)return;
  string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"OCR");
  using(var opts=new SessionOptions{InterOpNumThreads=1,IntraOpNumThreads=2}){
   detector=new InferenceSession(Path.Combine(dir,"ch_PP-OCRv4_det_infer.onnx"),opts);
   reader=new InferenceSession(Path.Combine(dir,"ch_PP-OCRv4_rec_infer.onnx"),opts);
   chars=("\n"+reader.ModelMetadata.CustomMetadataMap["character"]+"\n ").Split('\n');
  }
 }
 static unsafe float[] Infer(InferenceSession model,Bitmap page,Rectangle box,int w,int h,bool detect,out int depth){
  var data=new float[w*h*3];
  using(var input=new Bitmap(w,h,PixelFormat.Format32bppRgb)){
   using(var g=Graphics.FromImage(input)){
    g.InterpolationMode=InterpolationMode.HighQualityBilinear;
    g.DrawImage(page,new Rectangle(0,0,w,h),box,GraphicsUnit.Pixel);
   }
   var bits=input.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,input.PixelFormat);
   try{
    float[] mean=detect?new[]{.485f,.456f,.406f}:new[]{.5f,.5f,.5f};
    float[] std=detect?new[]{.229f,.224f,.225f}:new[]{.5f,.5f,.5f};
    for(int c=0;c<3;c++)for(int y=0;y<h;y++){
     byte* row=(byte*)bits.Scan0+y*bits.Stride;
     int i=(c*h+y)*w;
     for(int x=0;x<w;x++)data[i++]=(row[4*x+c]/255f-mean[c])/std[c];
    }
   }finally{input.UnlockBits(bits);}
  }
  var tensor=new DenseTensor<float>(data,new[]{1,3,h,w});
  using(var output=model.Run(new[]{NamedOnnxValue.CreateFromTensor(model.InputMetadata.Keys.First(),tensor)})){
   var t=output.First().AsTensor<float>();
   depth=t.Dimensions.ToArray().Last();
   return t.ToArray();
  }
 }
 // Connected components of the DB probability map, expanded back to text lines.
 IEnumerable<Rectangle> Detect(Bitmap image,Rectangle area,Rectangle changed){
  double ratio=Math.Min(1.5,1024.0/Math.Max(area.Width,area.Height));
  int w=Math.Max(32,32*(int)Math.Round(area.Width*ratio/32)),h=Math.Max(32,32*(int)Math.Round(area.Height*ratio/32)),d;
  var scores=Infer(detector,image,area,w,h,true,out d);
  if(scores.Length!=w*h)throw new InvalidDataException("检测模型输出尺寸不符");
  var queue=new Queue<int>();
  for(int i=0;i<w*h;i++){
   if(scores[i]<.30f)continue;
   int l=w,t=h,r=0,b=0;
   queue.Enqueue(i);scores[i]=0;
   while(queue.Count>0){
    int k=queue.Dequeue(),x=k%w,y=k/w;
    l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
    for(int yy=Math.Max(0,y-1);yy<=Math.Min(h-1,y+1);yy++)
     for(int xx=Math.Max(0,x-1);xx<=Math.Min(w-1,x+1);xx++){
      int j=yy*w+xx;if(scores[j]<.30f)continue;
      scores[j]=0;queue.Enqueue(j);
     }
   }
   if(b-t<3||r-l<4)continue;
   int pad=(int)(.75*(r-l+1)*(b-t+1)/(r-l+b-t+2))+2;
   Rectangle line=Rectangle.FromLTRB(area.X+(l-pad)*area.Width/w,area.Y+(t-pad)*area.Height/h,
    area.X+(r+pad+1)*area.Width/w,area.Y+(b+pad+1)*area.Height/h);
   line.Intersect(area);
   if(line.IntersectsWith(changed))yield return line;
  }
 }
 string Recognize(Bitmap image,Rectangle line){
  int d,w=Math.Max(16,Math.Min(1280,(int)Math.Ceiling(48.0*line.Width/line.Height)));
  var scores=Infer(reader,image,line,w,48,false,out d);
  if(d!=chars.Length)throw new InvalidDataException("识别模型字典长度不符");
  int prev=-1,count=0;double sum=0;string text="";
  for(int i=0;i<scores.Length;i+=d){
   int id=0;
   for(int j=1;j<d;j++)if(scores[i+j]>scores[i+id])id=j;
   if(id>0 && id!=prev){sum+=scores[i+id];count++;text+=chars[id];}
   prev=id;
  }
  return count==0||sum/count<.68?"":text.Trim();
 }
 string Lines(Bitmap page,Rectangle area,Rectangle focus,CancellationToken stop){
  var items=new List<string>();
  foreach(var row in Detect(page,area,focus).Take(12)){
   stop.ThrowIfCancellationRequested();
   string text=Recognize(page,row);if(text.Length>0)items.Add(text);
  }
  return String.Join(" / ",items);
 }
 public string Read(Bitmap a,Bitmap b,List<Rectangle> boxes,CancellationToken stop,HashSet<int> revisions=null){
  if(failure!=null)return failure;
  try{
   Init();
   var hints=new List<string>{"OCR 辅助识别 · 仅供复核（每区最多 12 行）"};
   var limit=new Rectangle(0,0,a.Width,a.Height);
   for(int i=0;i<Math.Min(boxes.Count,24);i++){
    stop.ThrowIfCancellationRequested();
    var focus=boxes[i];var area=focus;area.Inflate(360,100);area.Intersect(limit);
    string x=Lines(a,area,focus,stop);stop.ThrowIfCancellationRequested();
    string y=Lines(b,area,focus,stop);
    const string rev=@"(?i)^\s*REV[\s._-]*[0-9Oo]{0,5}[\s._-]*\d{1,4}[/.-]\d{1,2}[/.-]\d{1,4}\s*$";
    bool isRevision=x!=y && System.Text.RegularExpressions.Regex.IsMatch(x,rev)&&System.Text.RegularExpressions.Regex.IsMatch(y,rev);
    if(isRevision && revisions!=null)revisions.Add(i);
    if(x!=y)hints.Add("#"+(i+1)+(isRevision?"    疑似版次  ":"    ")+(x==""?"未识别":x)+"  →  "+(y==""?"未识别":y));
   }
   if(hints.Count==1)hints.Add("未读出明确的文字差异，请看红框。");
   if(boxes.Count>24)hints.Add("仅识别前 24 处，其余请按红框复核。");
   return String.Join(Environment.NewLine,hints);
  }catch(OperationCanceledException){throw;}
  catch(Exception e){return failure="OCR 未完成，仍保留画面差异。"+e.GetBaseException().Message;}
 }
}
