"""Prepare the public North America example. The C# application generates the BTL."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
from pathlib import Path
from time import sleep

import numpy as np
from PIL import Image
from pyproj import Transformer
import rasterio
from rasterio.features import rasterize
from rasterio.transform import from_bounds
from rasterio.warp import reproject, Resampling
import requests
import shapefile

EARTH = "https://naturalearth.s3.amazonaws.com"
TERRAIN = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium"
BIOMES = "https://services.arcgis.com/P3ePLMYs2RVChkJx/ArcGIS/rest/services/Resolve_Ecoregions/FeatureServer/0/query"
CRS = "+proj=laea +lat_0=48 +lon_0=-100 +datum=WGS84 +units=m +no_defs"
BASES = {
    "land": ("50m_physical", "ne_50m_land"),
    "lakes": ("50m_physical", "ne_50m_lakes"),
    "rivers": ("50m_physical", "ne_50m_rivers_lake_centerlines"),
    "ice": ("50m_physical", "ne_50m_glaciated_areas"),
    "countries": ("50m_cultural", "ne_50m_admin_0_countries"),
    "states": ("10m_cultural", "ne_10m_admin_1_states_provinces"),
}

def download(url, dest, params=None):
    if dest.exists():
        return dest
    for attempt in range(3):
        try:
            r = requests.get(url, params=params, timeout=(12, 100))
            r.raise_for_status()
            if params and "features" not in r.json():
                raise ValueError(r.text[:300])
            if not r.content:
                raise ValueError("Empty response")
            tmp = dest.with_suffix(dest.suffix + ".part")
            tmp.write_bytes(r.content)
            tmp.replace(dest)
            return dest
        except (requests.RequestException, ValueError):
            if attempt == 2:
                raise
            sleep(attempt + 1)

def prepare(output, cache):
    output.mkdir(parents=True, exist_ok=True)
    cache.mkdir(parents=True, exist_ok=True)
    def natural(item):
        _, (group, name) = item
        return download(f"{EARTH}/{group}/{name}.zip", cache / (name + ".zip"))
    with ThreadPoolExecutor(max_workers=7) as pool:
        fs = [pool.submit(natural, item) for item in BASES.items()]
        bio = pool.submit(download, BIOMES, cache / "biomes.json",
            {"where":"1=1","outFields":"BIOME_NUM","outSR":4326,"f":"geojson",
             "maxAllowableOffset":0.08,"geometryPrecision":3,"returnGeometry":"true"})
        archives = dict(zip(BASES, [x.result() for x in fs]))
        biomes = json.loads(bio.result().read_bytes())
        if biomes.get("exceededTransferLimit"):
            raise ValueError("Incomplete ecoregion response")
    def entries(key):
        with shapefile.Reader(str(archives[key]), encoding="utf-8", encodingErrors="replace") as reader:
            for row in reader.iterShapeRecords():
                if row.shape.shapeType:
                    yield row.shape.__geo_interface__, row.record.as_dict()
    width, height = 5760, 2880
    global_transform = from_bounds(-180, -90, 180, 90, width, height)
    def burn(shapes, dest, touched=False):
        rasterize(shapes, out=dest, transform=global_transform, all_touched=touched)
    def tiff(name, values, crs, transform, nodata=None):
        with rasterio.open(output / name, "w", driver="GTiff", width=values.shape[1],
            height=values.shape[0], count=1, dtype=values.dtype, crs=crs,
            transform=transform, nodata=nodata, compress="deflate", tiled=True) as dst:
            dst.write(values, 1)
    print("Rasterizing Natural Earth hydrography", flush=True)
    # 0 land, 1 ocean, 2 lake, 3 river, matching the Copernicus WBM legend.
    water = np.ones((height, width), dtype="uint8")
    burn(((g,0) for g,_ in entries("land")), water)
    river = np.zeros_like(water)
    burn(((g,1) for g,a in entries("rivers") if int(a.get("scalerank",9)) <= 4), river, True)
    water[(river == 1) & (water == 0)] = 3
    burn(((g,2) for g,_ in entries("lakes")), water)
    tiff("water-wgs84.tif", water, "EPSG:4326", global_transform)
    # Biome is a regional vegetation proxy, not an observed land-cover survey.
    cover = np.zeros_like(water)
    biome_codes = {1:10,2:10,3:10,4:10,5:10,6:10,7:30,8:30,9:30,10:30,11:100,12:20,13:60,14:10}
    burn(((f["geometry"],biome_codes.get(int(f["properties"]["BIOME_NUM"]),0))
          for f in biomes["features"] if f["geometry"]), cover)
    burn(((g,70) for g,_ in entries("ice")), cover)
    ids = np.zeros((height,width), dtype="uint16")
    names = {}
    def country_shapes():
        for g,a in entries("countries"):
            name = a.get("ADMIN") or a["NAME"]
            num = len(names) + 1
            names[num] = name
            yield g,num
    burn(country_shapes(), ids)
    def state_shapes():
        for g,a in entries("states"):
            if a.get("adm0_a3") not in ("USA","CAN","MEX"):
                continue
            num = len(names) + 1
            names[num] = f"{a['adm0_a3']} / {a.get('name_en') or a.get('name') or a.get('iso_3166_2')}"
            yield g,num
    burn(state_shapes(), ids)
    ids[(water == 1) | (water == 2)] = 0
    # Measure all North American land polygons in a continental equal-area projection.
    # Hawaii is politically US but geographically outside North America.
    project = Transformer.from_crs(4326, CRS, always_xy=True)
    xx, yy = [], []
    for geom, attr in entries("countries"):
        if attr.get("CONTINENT") != "North America":
            continue
        polygons = geom["coordinates"] if geom["type"] == "MultiPolygon" else [geom["coordinates"]]
        for rings in polygons:
            lon,lat = np.asarray(rings[0]).T[:2]
            if not (lat.max() > 6 and lat.min() < 85) or (lon.mean() < -150 and lat.mean() < 30):
                continue
            if not (-180 <= lon.mean() < -10 or (lon.mean() > 165 and lat.mean() > 48)):
                continue
            x,y = project.transform(lon,lat)
            xx.extend(x); yy.extend(y)
    bounds = [min(xx)-260000,min(yy)-260000,max(xx)+260000,max(yy)+260000]
    nx = 1450
    ny = round(nx*(bounds[3]-bounds[1])/(bounds[2]-bounds[0]))
    frame = from_bounds(*bounds,nx,ny)
    def local(array):
        out = np.zeros((ny,nx),dtype=array.dtype)
        reproject(array,out,src_transform=global_transform,src_crs="EPSG:4326",
            dst_transform=frame,dst_crs=CRS,resampling=Resampling.nearest)
        return out
    Image.fromarray(local(cover)).save(output/"cover.png")
    regional_ids = local(ids).astype("uint32")
    # A reversible permutation gives each region its own high-contrast RGB.
    colors = (regional_ids * 2654435761) & 0xFFFFFF
    Image.fromarray(np.stack([(colors>>16)&255,(colors>>8)&255,colors&255],axis=2).astype("uint8")).save(output/"provinces.png")
    legend = {f"{(int(i)*2654435761)&0xffffff:06X}":names[int(i)] for i in np.unique(regional_ids) if i}
    (output/"province-colors.json").write_text(json.dumps(legend,indent=2,ensure_ascii=False),encoding="utf-8")
    print("Sampling public Mapzen elevation tiles", flush=True)
    rows,cols = np.indices((ny,nx))
    lon,lat = Transformer.from_crs(CRS,4326,always_xy=True).transform(
        frame.c + (cols+.5)*frame.a,frame.f + (rows+.5)*frame.e)
    z = 4
    scale = 256 * 2**z
    mx = np.floor((lon+180)/360*scale).astype(int) % scale
    my = np.clip(np.floor((1-np.arcsinh(np.tan(np.radians(np.clip(lat,-85.0511,85.0511))))/np.pi)/2*scale).astype(int),0,scale-1)
    tile_id = (my//256) * 2**z + mx//256
    elev = np.full((ny,nx),-9999,dtype="float32")
    def tile(number):
        ty,tx = divmod(int(number),2**z)
        path=download(f"{TERRAIN}/{z}/{tx}/{ty}.png", cache/f"terrarium-{z}-{tx}-{ty}.png")
        rgb=np.asarray(Image.open(path).convert("RGB"),dtype="float32")
        heights=rgb[:,:,0]*256 + rgb[:,:,1] + rgb[:,:,2]/256 - 32768
        mask=tile_id==number
        elev[mask]=heights[my[mask]%256,mx[mask]%256]
    with ThreadPoolExecutor(max_workers=8) as pool:
        list(pool.map(tile,np.unique(tile_id)))
    elev[np.abs(lat)>85.0511]=-9999
    tiff("elevation-laea.tif",elev,CRS,frame,-9999)
    recipe={"Water":"water-wgs84.tif","Cover":"cover.png","Provinces":"provinces.png",
            "Elevation":"elevation-laea.tif","Columns":180,"LandProvincesOnly":True,
            "Terrain":{"RiverWaterStrength":80,"UseLocalRelief":True,"HillMetres":100,
                       "LowMountainMetres":350,"HighMountainMetres":900,"RidgeValleyContrast":3}}
    (output/"north-america.json").write_text(json.dumps(recipe,indent=2),encoding="utf-8")
    print(f"Input canvas {nx} x {ny}, projected bounds {bounds}, {len(legend)} source region colors",flush=True)

if __name__ == "__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("output",type=Path)
    parser.add_argument("--cache",type=Path,required=True)
    args=parser.parse_args()
    prepare(args.output,args.cache)
