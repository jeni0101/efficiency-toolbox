using System;
using System.Globalization;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ZXing.OneD;

namespace SerialTool {
 public class Job {
  public static readonly string[] Names={"Code 128","Code 39","Code 93","ITF","EAN-13","EAN-8","UPC-A"};
  public int Format, Digits=5, Count=2500, PerBox=50, Columns=8;
  public string Model="MU627", Month="202606", Color="G";
  public long Start=1;
  public double Width=50, Height=14, GapX=1, GapY=12, Margin=6, Font=2.1;
  public bool Label=true, Svg=true;
  public int Boxes {get{return (Count+PerBox-1)/PerBox;}}
  public bool FixedSheet;
  public double TotalW=435, TotalH=196, Padding=1, Stroke=0.1, Extension=6;
  // 0 = print only, 1 = individual labels, 2 = one contour around the group.
  public int Cut;
  public bool Board {get{return Cut==2;}}
  public double DieW {get{return FixedSheet?TotalW:GridW;}}
  public double DieH {get{return FixedSheet?TotalH:GridH;}}
  public double Inset {get{return Cut==0?0:Padding;}}
  public double StepX {get{return Width+(Cut==1?2*Padding:0)+GapX;}}
  public double StepY {get{return Height+(Cut==1?2*Padding:0)+GapY;}}
  public double Border {get{return Board?0:Cut==0?Margin:Math.Max(Margin,Stroke/2);}}
  int Fit(double total,double size,double pitch){
   double available=total-2*(Border+Inset)-size;
   return available < -1e-8 ? 0 : 1+(int)Math.Floor((available+1e-8)/pitch);
  }
  public int Cols {get{
   int max=Math.Min(Columns,PerBox);
   return FixedSheet?Math.Min(max,Fit(TotalW,Width,StepX)):max;
  }}
  public int Rows {get{
   int need=(PerBox+Cols-1)/Cols;
   return FixedSheet?Math.Min(need,Fit(TotalH,Height,StepY)):need;
  }}
  public int Capacity {get{return Math.Min(PerBox,Cols*Rows);}}
  public int PerBoxPages {get{return (PerBox+Capacity-1)/Capacity;}}
  public int BoxQuantity(int box){return Math.Min(PerBox,Count-box*PerBox);}
  public int Pages {get{return (Boxes-1)*PerBoxPages+(BoxQuantity(Boxes-1)+Capacity-1)/Capacity;}}
  public int Box(int page){return page/PerBoxPages;}
  public int Offset(int page){return (page%PerBoxPages)*Capacity;}
  public int First(int page){return Box(page)*PerBox+Offset(page);}
  public int Quantity(int page){return Math.Min(Capacity,BoxQuantity(Box(page))-Offset(page));}
  public double GridW {get{return Width+2*Inset+(Cols-1)*StepX;}}
  public double GridH {get{return Height+2*Inset+(Rows-1)*StepY;}}
  public double PageW {get{return Board?DieW+Extension*2:FixedSheet?TotalW:GridW+Border*2;}}
  public double PageH {get{return Board?DieH+Extension*2:FixedSheet?TotalH:GridH+Border*2;}}
  public double Left {get{return (PageW-GridW)/2+Inset;}}
  public double Top {get{return (PageH-GridH)/2+Inset;}}
  public IEnumerable<Contour> Cuts(IList<Cell> cells){
   if(Cut==0||cells.Count==0)yield break;
   if(Cut==2){
    // A partial last page uses the same die as every full page.
    yield return new Contour(Extension,Extension,DieW,DieH,false,false);
   }else{
    for(int i=0;i<cells.Count;i++){
     var cell=cells[i];
     yield return new Contour(cell.X-Inset,cell.Y-Inset,Width+2*Inset,Height+2*Inset,
      GapX==0&&i%Cols>0,GapY==0&&i>=Cols);
    }
   }
  }
  public double BarH {get{return Label?Height-Font*1.6:Height;}}
  public long Last {get{return Start+Count-1;}}
  public string Name {get{return Names[Format];}}
  public static string F(double d){return d.ToString("0.#####",CultureInfo.InvariantCulture);}
  public static void Check(bool b,string error){if(!b)throw new ArgumentException(error);}
  public static int EanCheck(string raw){
   int sum=0;
   for(int i=0;i<raw.Length;i++)sum+=(raw[raw.Length-1-i]-'0')*(i%2==0?3:1);
   return (10-sum%10)%10;
  }
  public string Code(int offset){
   string s=Model+Month+(Start+offset).ToString("D"+Digits,CultureInfo.InvariantCulture)+Color;
   if(Format>=4)s+=EanCheck(s);
   return s;
  }
  public void Validate(){
   Check(Format>=0&&Format<Names.Length,"请选择条码标准。");
   Check(Count>=1&&Count<=100000,"生成数量应为 1 至 100000。");
   Check(PerBox>=1&&PerBox<=500,"每箱数量应为 1 至 500。");
   Check(Columns>=1&&Columns<=32,"每行应为 1 至 32 列。");
   Check(Digits>=1&&Digits<=14,"流水位数应为 1 至 14。");
   Check(Start>=0&&Start<=99999999999999L&&Last.ToString().Length<=Digits,"末号超出设定位数，请增加流水位数或减少数量。");
   DateTime dt;
   Check(Month==""||DateTime.TryParseExact(Month,"yyyyMM",CultureInfo.InvariantCulture,DateTimeStyles.None,out dt),"年月需为有效的 6 位年月，如 202606。也可以留空。");
   string fixedPart=Model+Month+Color;
   Check(Regex.IsMatch(fixedPart,@"\A[ -~]*\z"),"型号和颜色代码支持半角英文、数字及符号。");
   int len=fixedPart.Length+Digits;
   Check(len<=80,"编号最长 80 位。");
   if(Format==1||Format==2)Check(Regex.IsMatch(fixedPart,@"\A[A-Z0-9 .$/+%-]*\z"),Name+" 请使用大写字母、数字、空格或 - . $ / + %。");
   if(Format>=3)Check(Regex.IsMatch(fixedPart,@"\A[0-9]*\z"),Name+" 仅接受数字，请调整型号和颜色代码，或点击「纯数字示例」。");
   if(Format==3)Check(len%2==0, "ITF 需要偶数位数字，请调整流水位数。");
   if(Format>=4){
    int needed=Format==4?12:Format==5?7:11;
    Check(len==needed,Name+" 需 "+needed+" 位数字，当前 "+len+" 位。末位校验码自动追加。");
   }
   Check(Width>=5&&Width<=1000&&Height>=2&&Height<=1000,"单码宽度为 5–1000 mm，高度为 2–1000 mm。");
   Check(GapX>=0&&GapY>=0&&Margin>=0&&GapX<=500&&GapY<=500&&Margin<=500,"间距及页边距应为 0–500 mm。");
   Check(!Label||(Font>=0.5&&Font<=50&&BarH>=1),"请调小字高或增大总高度，条纹至少留 1 mm。");
   Check(Cut>=0&&Cut<=2,"请指定刀线类型。");
   Check(Cut==0||(Padding>=0&&Padding<=100&&Stroke>=0.01&&Stroke<=2),"刀线外扩为 0–100 mm，线宽为 0.01–2 mm。");
   Check(!FixedSheet||(TotalW>0&&TotalW<=5000&&TotalH>0&&TotalH<=5000),"整版宽高须大于 0 且不超过 5000 mm。");
   Check(!Board||(Extension>=0&&Extension<=500),"画布每边外扩范围为 0–500 mm。");
   Check(Cols>0&&Rows>0,(Board?"刀线内":"整版")+"放不下一个条码，含边距至少需 "+F(Width+2*(Inset+Border))+" × "+F(Height+2*(Inset+Border))+" mm。");
   Check(PageW<=5000&&PageH<=5000,"画布超过 5 米，请减小尺寸、列数或每箱数量。");
   try{Bits(Code(0));Bits(Code(Count-1));}catch(Exception){throw new ArgumentException(Name+" 无法编码，请检查字符与位数。");}
  }
  public bool[] Bits(string s){
   switch(Format){
    case 0:return new Code128Writer().encode(s);
    case 1:return new Code39Writer().encode(s);
    case 2:return new Code93Writer().encode(s);
    case 3:return new ITFWriter().encode(s);
    case 4:return new EAN13Writer().encode(s);
    case 5:return new EAN8Writer().encode(s);
    default:return new EAN13Writer().encode("0"+s);
   }
  }
  public int Quiet {get{return Format==4?11:10;}}
  public double Module {get{return Width/(Bits(Code(0)).Length+2*Quiet);}}
  public IEnumerable<Cell> Sheet(int page){
   for(int i=0;i<Quantity(page);i++)
    yield return new Cell(this,First(page)+i,Left+i%Cols*StepX,Top+i/Cols*StepY);
  }
 }
 // Shared edges at zero gap are cut exactly once. Start from bottom left.
 public class Contour {
  public double X,Y,W,H;
  public bool SkipLeft,SkipTop;
  public Contour(double x,double y,double w,double h,bool left,bool top){
   X=x;Y=y;W=w;H=h;SkipLeft=left;SkipTop=top;
  }
  public string Path(bool pdf){
   string a=Job.F(X),b=Job.F(Y),c=Job.F(X+W),d=Job.F(Y+H);
   Func<string,string,bool,string> point=(x,y,move)=>pdf?x+" "+y+(move?" m ":" l "):(move?"M":"L")+x+" "+y;
   if(!SkipTop&&!SkipLeft)return point(a,b,true)+point(c,b,false)+point(c,d,false)+point(a,d,false)+(pdf?"h\n":"Z");
   if(SkipTop)return point(c,b,true)+point(c,d,false)+point(a,d,false)+(SkipLeft?"":point(a,b,false));
   return point(a,b,true)+point(c,b,false)+point(c,d,false)+point(a,d,false);
  }
 }
 public class Cell {
  public string Value;
  public int Index;
  public double X,Y,Step,TextX,TextY,Em;
  public bool[] Bits;
  public Job Spec;
  public Cell(Job spec,int i,double x,double y){
   Index=i; X=x;Y=y;Spec=spec;Value=spec.Code(i);Bits=spec.Bits(Value);
   Step=spec.Width/(Bits.Length+spec.Quiet*2);
   Em=Math.Min(spec.Font/0.64,spec.Width*0.94/(Value.Length*0.55));
   TextX=x+(spec.Width-Em*Value.Length*0.55)/2;TextY=y+spec.BarH+spec.Font*0.25;
  }
  public void Bars(Action<double,double,double,double> rect){
   for(int i=0;i<Bits.Length;){
    if(!Bits[i]){i++;continue;}
    int j=i++;while(i<Bits.Length&&Bits[i])i++;
    rect(X+(j+Spec.Quiet)*Step,Y,(i-j)*Step,Spec.BarH);
   }
  }
  public void Letters(Action<char,double,double,double> glyph){
   if(!Spec.Label)return;
   for(int i=0;i<Value.Length;i++)if(Value[i]!=' ')glyph(Value[i],TextX+i*Em*0.55,TextY,Em);
  }
 }
}
