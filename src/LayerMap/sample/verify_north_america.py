"""Read the final FlatBuffer directly and check its geography against the public recipe."""
from collections import Counter, defaultdict
from pathlib import Path
import json, math, struct, sys
from decimal import Decimal
import numpy as np
from PIL import Image
import rasterio
from pyproj import Transformer
from rasterio.warp import reproject,Resampling
from rasterio.transform import from_bounds

root=Path(sys.argv[1])
raw=(root/"north-america.btl").read_bytes()
wide=raw[4:8]==b"LM32"
def n(fmt,pos):
    return struct.unpack_from("<"+fmt,raw,pos)[0]
def field(table,slot):
    vt=table-n("i",table)
    entry=4+slot*2
    return table+n("H",vt+entry) if entry<n("H",vt) and n("H",vt+entry) else None
def ptr(pos):
    return pos+n("I",pos)
def child(t,i): return ptr(field(t,i))
def vector(t,i):
    loc=child(t,i)
    return n("I",loc),loc+4
def array(t,i,dtype):
    count,loc=vector(t,i)
    return np.frombuffer(raw,dtype,count,loc)
def keys(t,i):
    count,v=vector(t,i)
    return {n("i" if wide else "h",f) if (f:=field(ptr(v+j*4),0)) is not None else 0 for j in range(count)}
base=ptr(0); terrain=child(base,1); regions=child(base,5)
cols,rows,*rect=struct.unpack_from("<6H",raw,field(terrain,0))
tiles=array(terrain,2,"<u2")
assert rect==[0,0,cols,rows] and len(tiles)==cols*rows
attrs_count,loc=vector(terrain,3)
types=np.zeros(len(tiles),dtype="uint8")
variants=np.zeros_like(types)
offset=0
for i,code in enumerate(tiles):
    for mask in (0x400,0x800,0x1000):
        if code&mask:
            if mask==0x800: types[i],variants[i]=struct.unpack_from("BB",raw,loc+offset*4)
            offset+=1
assert offset==attrs_count
sea=(tiles&0x200)!=0
river=(types>=46)&(types<=48)
assert not (river&sea).any()
prov=array(regions,2,"<i4" if wide else "<i2")
anchors=keys(regions,6)
assert len(prov)==len(tiles) and set(prov)==anchors|{-1} and all(prov[a]==a for a in anchors)
assert keys(child(base,6),3)==anchors
world_w=69*(cols-1)+92
world_h=80*rows+(40 if cols>1 else 0)
scale=min(8/69,2400/max(world_w,world_h))
width,height=math.ceil(world_w*scale),math.ceil(world_h*scale)
sx,sy=width/world_w,height/world_h
source=np.asarray(Image.open(root/"provinces.png").convert("RGB").resize((width,height),Image.Resampling.NEAREST)).astype("uint32")
source=source[:,:,0]*65536+source[:,:,1]*256+source[:,:,2]
water_src=np.zeros((height,width),dtype="uint8")
with rasterio.open(root/"elevation-laea.tif") as e, rasterio.open(root/"water-wgs84.tif") as w:
    reproject(rasterio.band(w,1),water_src,dst_crs=e.crs,dst_transform=from_bounds(*e.bounds,width,height),resampling=Resampling.nearest)
legend=json.loads((root/"province-colors.json").read_text(encoding="utf-8"))
assigned=defaultdict(Counter)
recipe=json.loads((root/"north-america.json").read_text(encoding="utf-8-sig"))
settings=recipe.get("Terrain",{})
strength=settings.get("RiverWaterStrength",50 if "Terrain" in recipe else 0)
water_percent=Decimal(str(settings.get("WaterPercent",50)))
river_percent=Decimal(str(settings.get("RiverPercent",1.67)))
original_river=np.zeros(len(tiles),dtype=bool)
converted=np.zeros(len(tiles),dtype=bool)
for i in range(len(tiles)):
    cx=i%cols*69+46; cy=i//cols*80+40+(i%cols%2)*40
    samples=[]
    sample_count=water_count=river_count=0
    for y in range(max(0,math.floor((cy-40)*sy)),min(height-1,int((cy+40)*sy))+1):
        dy=abs((y+.5)/sy-cy)
        if dy>40: continue
        half=46-23*dy/40
        x0=max(0,math.ceil((cx-half)*sx-.5)); x1=min(width-1,math.floor((cx+half)*sx-.5))
        w=water_src[y,x0:x1+1]
        wet=(w==1)|(w==2)
        water_count+=np.count_nonzero(wet)
        river_count+=np.count_nonzero(w==3)
        sample_count+=w.size
        if prov[i]>=0:
            samples.extend(source[y,x0:x1+1][~wet])
    original_water=water_count>0 and (water_count==sample_count or 100*water_count>water_percent*sample_count)
    river_min=(sample_count+59)//60 if river_percent==Decimal("1.67") else max(1,math.ceil(river_percent*sample_count/100))
    original_river[i]=not original_water and river_count>=river_min
    converted[i]=original_river[i] and strength>0 and 100*river_count>=(100-strength)*sample_count
    assert sea[i]==(original_water or converted[i]),("water",i)
    assert river[i]==(original_river[i] and not converted[i]),("river",i)
    if prov[i]<0: continue
    votes=Counter(samples)
    winner=min(votes,key=lambda v:(-votes[v],v))
    assigned[int(prov[i])][int(winner)]+=1
index=[]
for a in sorted(anchors):
    colors=assigned[a]
    # Independent nearest-resampling can disagree at an isolated boundary pixel.
    color,match=colors.most_common(1)[0]
    assert color and match/sum(colors.values())>.9,(a,colors)
    key=f"{color:06X}"
    index.append(dict(anchor=a,column=a%cols,row=a//cols,hexes=sum(colors.values()),color=key,name=legend[key]))
assert len({r["color"] for r in index})==len(index)
names={row["anchor"]:row["name"] for row in index}
with rasterio.open(root/"elevation-laea.tif") as src:
    xmin,ymin,xmax,ymax=src.bounds
    project=Transformer.from_crs(4326,src.crs,always_xy=True)
def locate(lon,lat):
    x,y=project.transform(lon,lat)
    gx=(x-xmin)/(xmax-xmin)*world_w; gy=(ymax-y)/(ymax-ymin)*world_h
    q=round((gx-46)/69)
    near=[]
    for col in range(max(0,q-1),min(cols,q+2)):
        row=round((gy-40-(col%2)*40)/80)
        if row in range(rows):
            dx=col*69+46-gx; dy=row*80+40+(col%2)*40-gy
            near.append((dx*dx+dy*dy,col+row*cols))
    return min(near)[1]
checks=[
 ("Pacific",-135,35,True),("Atlantic",-55,36,True),("Hudson Bay",-85,61,True),
 ("Gulf of Mexico",-91,25,True),("Lake Superior",-87.6,47.5,True),
 ("Interior Alaska",-150,64,False),("Central Greenland",-42,74,False),("Central Cuba",-79.95,21.9,False),
 ("Saskatchewan",-105.5,50.5,False),("Mexico City",-99.13,19.43,False),
 ("Canadian Rockies",-116.6,51.5,False),("Lower Mississippi",-90.9,32.35,bool(converted[locate(-90.9,32.35)]))]
controls={}
for name,lon,lat,water in checks:
    i=locate(lon,lat)
    assert bool(sea[i])==water,(name,i)
    controls[name]=(int(i),int(tiles[i]&7),int(types[i]),names.get(int(prov[i])))
assert controls["Central Greenland"][1]==3
rky=controls["Canadian Rockies"][0]
relief_near=sum(31<=int(types[r*cols+c])<=44 for r in range(rky//cols-1,rky//cols+2) for c in range(rky%cols-1,rky%cols+2))
print("Canadian Rockies mountain/hill cells in 3 x 3 around the reference point:",relief_near)
assert relief_near>=4
assert "Saskatchewan" in controls["Saskatchewan"][3] and "Alaska" in controls["Interior Alaska"][3]
miss=controls["Lower Mississippi"][0]
assert original_river[miss] and (river[miss] or converted[miss])
print("Hydrography matched every hex, including",int(converted.sum()),"river-to-water conversions")
print("Independent FlatBuffer checks",cols,rows,len(tiles),int(sea.sum()),int(river.sum()),len(index),"provinces")
print("province agreement",sum(x.most_common(1)[0][1] for x in assigned.values()),"of",int((prov>=0).sum()))
print("water hexes with provinces",int(np.count_nonzero(sea&(prov>=0))))
assert not (sea&(prov>=0)).any()
assert np.array_equal(prov>=0,~sea)
print(json.dumps(controls,indent=2,ensure_ascii=False))
(root/"province-index.json").write_text(json.dumps(index,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
