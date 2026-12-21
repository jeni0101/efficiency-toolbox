using System;
using System.IO;
using System.Linq;
class CompareFiles {
 [STAThread] static int Main(string[] args){
  foreach(string mode in args.Skip(2)){
   var job=new ProofJob{Before=args[0],After=args[1],UseOcr=!mode.Contains("plain"),Strict=mode.StartsWith("fine"),Raw=mode.StartsWith("raw"),Folder=Path.GetFullPath("验收1.0/实测/"+mode)};
   try{job.Run();}catch(InvalidDataException ex){Console.WriteLine(ex.Message);return 2;}Console.WriteLine(mode+"  "+job.Summary);
   foreach(var p in job.Pages){
    Console.WriteLine(p+"  "+String.Join(" ",p.Boxes.Take(25).Select(b=>b.X+","+b.Y+"+"+b.Width+"x"+b.Height)));
    Console.WriteLine(p.Notes.Substring(0,Math.Min(p.Notes.Length,440)));
   }
  }
  return 0;
 }
}
