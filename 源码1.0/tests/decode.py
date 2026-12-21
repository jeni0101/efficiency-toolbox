from pathlib import Path
import sys,ctypes as C,csv,xml.etree.ElementTree as ET
from PIL import Image
sys.path.insert(0,str(Path('验收7.0/decoder').resolve()))
import zxingcpp as zx
root=Path(Path("验收7.0/latest.txt").read_text(encoding='utf-8'))
pdf=C.CDLL(str(Path("提效工具箱7.0/pdfium.dll").resolve()))
P=C.c_void_p
I=C.c_int
def func(name,t,*args):
 f=getattr(pdf,'FPDF'+name)
 f.restype=t
 f.argtypes=args
 return f
func('_InitLibrary',None)()
load=func('_LoadMemDocument64',P,P,C.c_size_t,P)
page=func('_LoadPage',P,P,I)
cnt=func('_GetPageCount',I,P)
dim=[func('_GetPage'+s+'F',C.c_float,P) for s in ['Width','Height']]
bitmap=func('Bitmap_Create',P,I,I,I)
fill=func('Bitmap_FillRect',None,P,I,I,I,I,C.c_ulong)
render=func('_RenderPageBitmap',None,P,P,I,I,I,I,I,I)
get=func('Bitmap_GetBuffer',P,P)
bmclear=func('Bitmap_Destroy',None,P)
unpage=func('_ClosePage',None,P)
unload=func('_CloseDocument',None,P)
total=0
for ix in range(9):
 d=next((root/str(ix)).iterdir())
 data=(d/'整批条码.pdf').read_bytes()
 doc=load(data,len(data),None)
 assert doc
 codes=(d/'原始编号.txt').read_text().splitlines()
 assert len(codes)==len(set(codes))
 if ix==0: assert codes==[f'MU627202606{i:05}G' for i in range(1,2501)]
 boxes=list(csv.reader((d/'分箱范围.csv').open(encoding='utf-8-sig')))[1:]
 assert len(boxes)==cnt(doc)==len(list((d/'每箱SVG').glob('*.svg')))
 k=0
 for no,box in enumerate(boxes):
  pg=page(doc,no)
  mm=[fn(pg)*25.4/72 for fn in dim]
  if ix==0: assert abs(mm[0]-419)<.01 and abs(mm[1]-182)<.01,mm
  if ix==1: assert abs(mm[0]-278.4)<.01 and abs(mm[1]-443.4)<.01,mm
  svg=ET.parse(d/'每箱SVG'/f'箱_{no+1:04d}.svg')
  group=[t.text for t in svg.findall('.//{*}title')]
  assert group==codes[k:k+int(box[1])]
  assert [v.lstrip("'") for v in box[2:4]]==[group[0],group[-1]]
  scale=12
  w,h=[round(n*scale) for n in mm]
  bm=bitmap(w,h,0)
  fill(bm,0,0,w,h,0xFFFFFFFF)
  render(bm,pg,0,0,w,h,0,0)
  im=Image.frombytes("RGB",(w,h),C.string_at(get(bm),w*h*4),"raw","BGRX")
  bmclear(bm)
  unpage(pg)
  if ix==no==0:
   im.crop((72,72,672,240)).save('验收7.0/single.png')
   im.resize((1508,655),Image.Resampling.LANCZOS).save('验收7.0/sheet.png')
  for i,expected in enumerate(group):
   cols,width,height,dx,dy,m=(4,63.5,21.8,2.8,12,8) if ix==1 else (8,[50,63.5,85,70,50,50,50,50,50][ix],14,1,12,6)
   x=m+(i%cols)*(width+dx)
   y=m+(i//cols)*(height+dy)
   crop=im.crop(tuple(round(v*scale) for v in (x,y,x+width,y+height)))
   result=zx.read_barcode(crop,try_rotate=False,try_invert=False)
   assert result and (result.text==expected or ix==7 and result.text=='0'+expected),(ix,k,expected,result and result.text)
   k+=1
 assert k==len(codes)
 print(ix,k,'OK')
 total+=k
 unload(doc)
print('Verified',total)
import re
for ix,wh,number,cols,rows,capacity,stepx,stepy,margin in [(9,(210,297),112,3,10,30,53,28,1),(10,(135.25,72.75),53,2,2,4,51,26,1.5),(11,(168,60),9,3,3,9,52,16,1),(12,(435,196),2500,8,7,50,53,28,1),(13,(220,110),51,4,4,16,51,26,1)]:
 d=next((root/str(ix)).iterdir())
 codes=(d/'原始编号.txt').read_text().splitlines()
 assert codes==[f'MU627202606{i:05}G' for i in range(1,number+1)]
 files=sorted((d/'每箱SVG').glob('*.svg'))
 data=[(d/(n+'.pdf')).read_bytes() for n in ['整批条码','刀线','条码与刀线']]
 assert b'/CutContour' not in data[0] and b'/CutContour' in data[1] and b'/CutContour' in data[2]
 docs=[load(b,len(b),None) for b in data]
 assert all(cnt(doc)==len(files) for doc in docs)
 boxes=list(csv.reader((d/'分箱范围.csv').open(encoding='utf-8-sig')))[1:]
 detail=list(csv.reader((d/'流水明细.csv').open(encoding='utf-8-sig')))[1:]
 k=0
 for no,file in enumerate(files):
  group=[t.text for t in ET.parse(file).findall('.//{*}title')]
  cuts=ET.parse(d/'刀线SVG'/file.name).findall('.//{*}path')
  assert len(cuts)==(1 if ix in (10,13) else len(group))
  assert group==codes[k:k+len(group)]
  edges=set()
  for cut in cuts:
   path=cut.attrib['d']
   pairs=[tuple(map(float,pair)) for pair in re.findall(r'[ML]([\d.]+) ([\d.]+)',path)]
   if ix in (10,13):
    b=6 if ix==10 else 5
    assert pairs==[(b,b),(wh[0]-b,b),(wh[0]-b,wh[1]-b),(b,wh[1]-b)],pairs
    pdf_path=(' '.join(f'{x:g} {y:g} '+('m' if i==0 else 'l') for i,(x,y) in enumerate(pairs))+' h').encode()
    assert data[1].count(pdf_path)==len(files)==data[2].count(pdf_path)
   if path.endswith('Z'): pairs.append(pairs[0])
   for x,y in zip(pairs,pairs[1:]):
    key=tuple(sorted([x,y]))
    assert key not in edges
    edges.add(key)
  if ix==11: assert len(edges)==24
  pages=[page(doc,no) for doc in docs]
  for pg in pages: assert all(abs(fn(pg)*25.4/72-expected)<.002 for fn,expected in zip(dim,wh))
  scale=12
  w,h=[round(n*scale) for n in wh]
  bm=bitmap(w,h,0)
  fill(bm,0,0,w,h,0xFFFFFFFF)
  render(bm,pages[2],0,0,w,h,0,0)
  im=Image.frombytes("RGB",(w,h),C.string_at(get(bm),w*h*4),"raw","BGRX")
  bmclear(bm)
  for pg in pages: unpage(pg)
  for i,expected in enumerate(group):
   x=(wh[0]-50-(cols-1)*stepx)/2+(i%cols)*stepx
   y=(wh[1]-14-(rows-1)*stepy)/2+(i//cols)*stepy
   crop=im.crop(tuple(round(v*scale) for v in (x,y,x+50,y+14)))
   result=zx.read_barcode(crop,try_rotate=False,try_invert=False)
   assert result and result.text==expected,(ix,k,expected)
   box,seq,row,col,code,pg,sub=detail[k]
   assert int(pg)==no+1 and code==expected and int(box)==k//50+1 and int(seq)==k%50+1
   assert int(boxes[k//50][4])<=no+1<=int(boxes[k//50][5])
   k+=1
 assert k==number
 for doc in docs:unload(doc)
 print(ix,k,'OK',wh,len(files))
 total+=k
print('All verified',total)
func('_DestroyLibrary',None)()
