"""Run with python verify.py <batch result directory> on the 6 PDF fixtures.
Order: CX30BL (July), CX71 PT, CX71 RU, CX28A (Aug 03, Aug 29), CX35 black.
Uses only the standard library. Works at any export scale, with split enabled.
"""
import sys, pathlib, re, struct, xml.etree.ElementTree as ET

def check(ok,msg):
    if not ok: raise ValueError(msg)

def verify(file):
    root=ET.parse(file).getroot()
    width,height=map(float,root.get("viewBox").split()[2:])
    with file.with_suffix(".png").open('rb') as f:
        header=f.read(26)
    check(header[:8]==b"\x89PNG\r\n\x1a\n","PNG header")
    check(struct.unpack(">II",header[16:24])==(int(root.get("width")),int(root.get("height"))),"PNG/SVG dimensions")
    parts=[]
    for path in root.iter():
        if not path.tag.endswith("path"): continue
        d=path.get("d")
        points=re.findall(r"(-?[0-9.]+),(-?[0-9.]+)",d)
        x,y=zip(*[(float(u),float(v)) for u,v in points])
        parts.append(((max(x)+min(x))/2,(max(y)+min(y))/2,max(x)-min(x),max(y)-min(y),d.count("M")))
    if "Logo" in file.name:
        check(96<width<103 and 36<height<40 and len(parts)>=20,"Incomplete logo")
        check(any(w>35 and h>35 and n>=2 for x,y,w,h,n in parts),"Emblem or eye lost")
        check(sum(x>45 for x,y,w,h,n in parts)>=15,"Wordmark lost")
    elif "CX30BL" in file.name:
        check(not any(840<x<930 and 164<y<201 for x,y,w,h,n in parts),"Logo retained in keys")
    elif "CX71" in file.name:
        check(825<width<837 and 228<height<245,"CX71 unexpected layout bounds")
        check(not any((x<45 and y<20 and ((w>21 and h<2) or (h>22 and w<2))) or (x<50 and 95<y<115 and w>60) for x,y,w,h,n in parts),"Cap outline retained")
    else:
        check(file.name.split("@")[0].endswith("_P1"),"Profile sheet instead of front")
        full="CX28A" in file.name
        check((1170<width<1185 if full else 825<width<837) and 290<height<318,"Missing row/side")
        if full:
            check(any(720<x<760 and 65<y<80 and w>24 for x,y,w,h,n in parts),"Backspace arrow missing")
            check(sum(y>290 and w>22 and h<1 for x,y,w,h,n in parts)>=3,"OS separators missing")
        for row in range(6):
            y0=[4,71,125,179,233,286][row] if full else 4+row*53.9
            band=[x for x,y,w,h,n in parts if abs(y-y0)<13]
            check(len(band)>=10 and max(band)-min(band)>width*.78,"Missing row content "+str(row))
        for col in range(10):
            check(any(abs(x-91-54*col)<9 and abs(y-(126 if full else 112))<8 and h>8 for x,y,w,h,n in parts),"Q-P missing letter "+str(col))
        check(any(337<x<355 and h>9 and n>=3 for x,y,w,h,n in parts),"B counters missing")
        if not full:
            check(sum(14<y<27 for x,y,w,h,n in parts)>35,"Media row missing")
            check(any(587<x<600 and 178<y<190 and h>9 for x,y,w,h,n in parts),"Cedilla missing")
    print(file.parent.name,file.name,len(parts),"OK")

files=sorted(pathlib.Path(sys.argv[1]).rglob("*.svg"))
check(len(files)==9,"Expected 8 keyboard pages and 1 logo")
for file in files: verify(file)


