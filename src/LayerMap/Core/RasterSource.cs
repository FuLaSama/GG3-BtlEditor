using System.Globalization;
using MaxRev.Gdal.Core;
using OSGeo.GDAL;
using OSGeo.OSR;

namespace LayerMap.Core;

public sealed record RasterFrame(double West, double South, double East, double North,
    string Projection, bool Geographic, Layer Reference)
{
    public RasterFrame Crop(MapArea area) => this with
    {
        West = West + (East - West) * area.Left,
        East = West + (East - West) * area.Right,
        North = North - (North - South) * area.Top,
        South = North - (North - South) * area.Bottom
    };

    public double Aspect => (East - West) / (North - South) *
        (Geographic ? Math.Max(.01, Math.Cos((North + South) * Math.PI / 360)) : 1);

    public static RasterFrame Inspect(MapProject project)
    {
        RasterSource.Initialize();
        var order = new[] { Layer.Elevation, Layer.Water, Layer.Ground, Layer.Cover, Layer.Features, Layer.Provinces };
        RasterFrame? first = null;
        var candidates = project.Reference is { } chosen ? new[] { chosen }.Concat(order).Distinct() : order.AsEnumerable();
        foreach (var layer in candidates)
        {
            if (project.PathFor(layer) is not { Length: > 0 } path) continue;
            using var ds = RasterSource.Open(path);
            string srs = ds.GetProjectionRef();
            if (string.IsNullOrWhiteSpace(srs))
            {
                using var pixels = new SpatialReference("");
                pixels.ImportFromEPSG(3857);
                pixels.ExportToWkt(out string wkt, null);
                first ??= new RasterFrame(0, 0, ds.RasterXSize, ds.RasterYSize, wkt, false, layer);
                continue;
            }
            var gt = new double[6];
            ds.GetGeoTransform(gt);
            var xs = new List<double>();
            var ys = new List<double>();
            foreach (int u in new[] { 0, ds.RasterXSize })
                foreach (int v in new[] { 0, ds.RasterYSize })
                {
                    xs.Add(gt[0] + gt[1] * u + gt[2] * v);
                    ys.Add(gt[3] + gt[4] * u + gt[5] * v);
                }
            using var reference = new SpatialReference(srs);
            return new(xs.Min(), ys.Min(), xs.Max(), ys.Max(), srs, reference.IsGeographic() != 0, layer);
        }
        return first ?? throw new ArgumentException("没有可用的参考图层。");
    }
}

// -1 is transparent / outside the source. Other categorical samples are packed RGB.
// Height is an unsigned 16-bit PNG code; 0 is missing, 1 is the physical minimum.
public sealed record RasterPixels(int Width, int Height, int[] Values, double Minimum = 0, double Step = 1)
{
    public double Metres(int index) => Values[index] <= 0 ? double.NaN : Minimum + (Values[index] - 1) * Step;
}

public static class RasterSource
{
    static readonly Lazy<bool> Ready = new(() => { GdalBase.ConfigureAll(); Gdal.UseExceptions(); return true; });
    public static void Initialize() => _ = Ready.Value;

    internal static Dataset Open(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("找不到图层文件。", path);
        return Gdal.Open(path, Access.GA_ReadOnly) ?? throw new InvalidDataException("无法读取图层 " + path);
    }

    static string Number(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    public static RasterPixels Read(MapProject project, Layer layer, RasterFrame reference,
        MapArea area, int width, int height) => Read(project, layer, reference, area, width, height, CancellationToken.None);

    public static RasterPixels Read(MapProject project, Layer layer, RasterFrame reference,
        MapArea area, int width, int height, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        Initialize();
        string path = project.PathFor(layer) ?? throw new ArgumentException("图层路径为空。");
        using var ds = Open(path);
        bool rawPng = Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase);
        bool numeric = layer == Layer.Elevation;
        var frame = reference.Crop(area);
        // A VRT carries the full reference extent for an ordinary, unlocated image.
        using var vrtDriver = Gdal.GetDriverByName("VRT");
        using var source = vrtDriver.CreateCopy("", ds, 0, null, null, null);
        if (string.IsNullOrWhiteSpace(ds.GetProjectionRef()))
        {
            source.SetProjection(reference.Projection);
            source.SetGeoTransform(new[] { reference.West, (reference.East-reference.West)/ds.RasterXSize,
                0, reference.North, 0, (reference.South-reference.North)/ds.RasterYSize });
        }
        using var band = ds.GetRasterBand(1);
        if (numeric && ds.RasterCount > 2)
            throw new InvalidDataException("高程图请使用有实际数值的单波段 GeoTIFF 或灰度 PNG。");
        using var opts = new GDALWarpAppOptions(new[] { "-of","MEM","-t_srs",reference.Projection,
            "-te",Number(frame.West),Number(frame.South),Number(frame.East),Number(frame.North),
            "-ts",width.ToString(CultureInfo.InvariantCulture),height.ToString(CultureInfo.InvariantCulture),
            "-ot","Float32","-r",numeric ? "bilinear" : "near","-dstalpha","-wo","INIT_DEST=0" });
        using var warped = Warp(source, opts, cancel);
        int count = checked(width * height);
        float[] ReadBand(int number)
        {
            cancel.ThrowIfCancellationRequested();
            using var b = warped.GetRasterBand(number);
            var values = new float[count];
            Check(b.ReadRaster(0, 0, width, height, values, width, height, 0, 0));
            return values;
        }
        var a = ReadBand(warped.RasterCount);
        var first = ReadBand(1);
        using var mem = Gdal.GetDriverByName("MEM");
        using var normalized = mem.Create("", width, height, numeric ? 1 : 4,
            numeric ? DataType.GDT_UInt16 : DataType.GDT_Byte, null);
        double min = 0, step = 1;
        if (numeric)
        {
            band.GetScale(out double scale, out int hasScale);
            band.GetOffset(out double offset, out int hasOffset);
            if (hasScale == 0) scale = 1;
            if (hasOffset == 0) offset = 0;
            if (rawPng)
            {
                scale = (project.PngMaxMetres - project.PngMinMetres) /
                    (band.DataType == DataType.GDT_UInt16 ? 65535 : 255);
                offset = project.PngMinMetres;
            }
            else
            {
                double unit = (band.GetUnitType() ?? "").Trim().ToLowerInvariant() switch
                {
                    "ft" or "foot" or "feet" or "international foot" => .3048,
                    "us_survey_foot" or "us survey foot" or "ftus" => 1200d / 3937d,
                    _ => 1
                };
                scale *= unit;
                offset *= unit;
            }
            double max = double.NegativeInfinity;
            min = double.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                if (a[i] <= 0 || !float.IsFinite(first[i])) continue;
                double h = first[i] * scale + offset;
                min = Math.Min(min, h); max = Math.Max(max, h);
            }
            if (!double.IsFinite(min)) min = max = 0;
            step = max > min ? (max - min) / 65534d : 1;
            var codes = new int[count];
            for (int i = 0; i < count; i++)
                if (a[i] > 0 && float.IsFinite(first[i]))
                    codes[i] = 1 + Math.Clamp((int)Math.Round((first[i] * scale + offset - min) / step), 0, 65534);
            using var outBand = normalized.GetRasterBand(1);
            outBand.SetNoDataValue(0);
            Check(outBand.WriteRaster(0, 0, width, height, codes, width, height, 0, 0));
        }
        else
        {
            using var table = band.GetRasterColorTable();
            bool palette = table != null && (rawPng || layer == Layer.Provinces);
            var colors = new int[palette ? table!.GetCount() : 0];
            if (palette)
                for (int j = 0; j < colors.Length; j++)
                {
                    using var e = table!.GetColorEntry(j);
                    colors[j] = e.c4 == 0 ? -1 : ((byte)e.c1 << 16) | ((byte)e.c2 << 8) | (byte)e.c3;
                }
            bool rgb = warped.RasterCount >= 4;
            bool numberedProvince = layer == Layer.Provinces && !rgb && !palette && !rawPng && band.DataType != DataType.GDT_Byte;
            var green = rgb ? ReadBand(2) : first;
            var blue = rgb ? ReadBand(3) : first;
            var channels = new[] { new byte[count], new byte[count], new byte[count], new byte[count] };
            for (int i = 0; i < count; i++)
            {
                if (a[i] <= 0) continue;
                int r = (int)Math.Round(first[i]), g = (int)Math.Round(green[i]), b = (int)Math.Round(blue[i]);
                if (palette && !rgb)
                {
                    if ((uint)r >= colors.Length || colors[r] < 0) continue;
                    int c = colors[r]; r = c >> 16; g = (c >> 8) & 255; b = c & 255;
                }
                if (numberedProvince)
                {
                    if (r < 0 || r > 0xFFFFFF || first[i] != r)
                        throw new InvalidDataException("单波段省份编号须为 0 到 16777215 的整数。");
                    g = (r >> 8) & 255; b = r & 255; r >>= 16;
                }
                if ((uint)r > 255 || (uint)g > 255 || (uint)b > 255)
                    throw new InvalidDataException("分类图采用 8 位类别或 RGB 颜色，请按图例转换高位深分类值。");
                channels[0][i] = (byte)r; channels[1][i] = (byte)g; channels[2][i] = (byte)b; channels[3][i] = 255;
            }
            for (int j = 0; j < 4; j++)
            {
                using var outBand = normalized.GetRasterBand(j + 1);
                outBand.SetRasterColorInterpretation((ColorInterp)((int)ColorInterp.GCI_RedBand + j));
                Check(outBand.WriteRaster(0, 0, width, height, channels[j], width, height, 0, 0));
            }
        }

        // Materialize the common PNG representation. /vsimem is private to this operation.
        cancel.ThrowIfCancellationRequested();
        string name = "/vsimem/layermap-" + Guid.NewGuid().ToString("N") + ".png";
        try
        {
            using var driver = Gdal.GetDriverByName("PNG");
            using (var encoded = driver.CreateCopy(name, normalized, 0, new[] { "ZLEVEL=1" }, null, null)) { }
            using var png = Gdal.Open(name, Access.GA_ReadOnly);
            var values = new int[count];
            if (numeric)
            {
                using var h = png.GetRasterBand(1);
                Check(h.ReadRaster(0, 0, width, height, values, width, height, 0, 0));
            }
            else
            {
                var buffer = new byte[count];
                for (int j = 1; j <= 4; j++)
                {
                    cancel.ThrowIfCancellationRequested();
                    using var c = png.GetRasterBand(j);
                    Check(c.ReadRaster(0, 0, width, height, buffer, width, height, 0, 0));
                    for (int i = 0; i < count; i++)
                        if (j <= 3) values[i] = (values[i] << 8) | buffer[i];
                        else if (buffer[i] == 0) values[i] = -1;
                }
            }
            return new(width, height, values, min, step);
        }
        finally { Gdal.Unlink(name); Gdal.Unlink(name + ".aux.xml"); }
    }

    static Dataset Warp(Dataset source, GDALWarpAppOptions options, CancellationToken cancel)
    {
        Gdal.GDALProgressFuncDelegate? progress = cancel.CanBeCanceled
            ? (_, _, _) => cancel.IsCancellationRequested ? 0 : 1 : null;
        try
        {
            return Gdal.Warp("", new[] { source }, options, progress, null)
                ?? throw new InvalidDataException("图层坐标转换失败。");
        }
        catch (Exception) when (cancel.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancel);
        }
    }

    static void Check(CPLErr error)
    {
        if (error != CPLErr.CE_None) throw new IOException(Gdal.GetLastErrorMsg());
    }
}
