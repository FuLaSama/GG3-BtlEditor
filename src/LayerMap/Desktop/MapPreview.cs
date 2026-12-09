using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;
using LayerMap.Core;

namespace LayerMap.Desktop;

internal static class MapPreview
{
    const int Ocean = 0xa8cddd;
    const int Land = 0xcdc89f;
    static readonly int[] Ground = [0xc4b692, 0xbcc99a, 0xe4c78e, 0xf0f4f2, 0xb7a69a];
    static readonly int[] Relief = [0xb09e80, 0x96846f, 0x826e61, 0x9faa82, 0x899478, 0x727e6a,
        0xd8dfd9, 0xc0cbc6, 0xa4b2b0, 0xd9b87d, 0xc6a575, 0xb29570];

    public static Bitmap RenderFile(string path)
    {
        var read = BtlToFront.FromFile(path);
        if (!read.Ok || read.HasUnresolvedData) throw new InvalidDataException(string.Join(Environment.NewLine, read.Issues));
        return Render(read.Document);
    }

    static int Id(BtlStruct? value) => value == null ? 0 : Convert.ToInt32(value.V[0]);
    static Color ColorOf(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | rgb);

    static int TerrainColor(int ground, int feature)
    {
        if (feature is >= 21 and <= 24) return ground == 3 ? 0x99b6a6 : 0x799c79;
        if (feature == 25) return 0xb3a06a;
        if (feature is >= 11 and <= 14) return 0x93b7a4;
        if (feature is >= 31 and <= 42) return Relief[feature - 31];
        if (feature == 44) return 0xa79888;
        if (feature == 52) return 0xe4b871;
        return ground < Ground.Length ? Ground[ground] : Land;
    }

    public static Bitmap Render(BtlFrontDocument document, CancellationToken cancel = default)
    {
        cancel.ThrowIfCancellationRequested();
        var size = (BtlStruct)((BtlTable)document.Root.F[1]).F[0];
        int cols = Convert.ToInt32(size.V[0]), rows = Convert.ToInt32(size.V[1]);
        double worldWidth = (cols - 1) * BattleHexGrid.ColW + 2 * BattleHexGrid.OriginX;
        double worldHeight = rows * BattleHexGrid.RowH + (cols > 1 ? BattleHexGrid.OddRowShift : 0);
        const int margin = 5;
        double scale = Math.Min(12 / 69d, 1420 / Math.Max(worldWidth, worldHeight));
        var bitmap = new Bitmap((int)Math.Ceiling(worldWidth * scale) + 2 * margin,
                                (int)Math.Ceiling(worldHeight * scale) + 2 * margin);
        try
        {
            // The BTL preview is a pixel map; the monitor DPI should not affect the exported rendering.
            bitmap.SetResolution(96, 96);
            Draw(document, bitmap, cols, rows, scale, margin, cancel);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    static void Draw(BtlFrontDocument document, Bitmap bitmap, int cols, int rows, double scale, int margin, CancellationToken cancel)
    {
        var tiles = TerrainEdits.Project(document);
        var territory = new StrategicMap(document).Territory?.V;
        int Province(int i) => territory != null && i < territory.Count ? Convert.ToInt32(territory[i]) : -1;
        using var g = Graphics.FromImage(bitmap);
        g.Clear(ColorOf(0xf8f8f3));
        var vertices = new PointF[6];
        var brushes = new Dictionary<int, SolidBrush>();
        var attrs = tiles.Select(c => c.Main ?? c.Secondary ?? c.Decor).ToArray();
        var features = attrs.Select(Id).ToArray();
        bool IsSea(int i) => (tiles[i].Terrain & 0x200) != 0;
        void Position(int index, out PointF centre)
        {
            BattleHexGrid.CellCenter(index % cols, index / cols, out int x, out int y);
            centre = new PointF((float)(x * scale + margin), (float)(y * scale + margin));
            for (int v = 0; v < 6; v++)
                vertices[v] = new PointF((float)((x + BattleHexGrid.HexFill[v * 2]) * scale + margin),
                                        (float)((y + BattleHexGrid.HexFill[v * 2 + 1]) * scale + margin));
        }
        try
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                if (i % cols == 0) cancel.ThrowIfCancellationRequested();
                int color = IsSea(i) ? Ocean : TerrainColor(tiles[i].Terrain & 7, features[i]);
                if (!brushes.TryGetValue(color, out var brush)) brushes[color] = brush = new SolidBrush(ColorOf(color));
                Position(i, out _);
                g.FillPolygon(brush, vertices);
            }
        }
        finally { foreach (var brush in brushes.Values) brush.Dispose(); }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var boundary = new Pen(Color.FromArgb(135, 106, 79, 65), Math.Max(.65f, (float)(scale * 7)));
        using var shore = new Pen(Color.FromArgb(140, 80, 128, 140), .75f);
        using var river = new Pen(ColorOf(0x438cad), Math.Max(1, (float)(scale * 13))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 0; i < tiles.Count; i++)
        {
            if (i % cols == 0) cancel.ThrowIfCancellationRequested();
            if (IsSea(i)) continue;
            Position(i, out var centre);
            int edges = features[i] is >= 46 and <= 48
                ? RiverNetwork.Edges(features[i], Convert.ToInt32(attrs[i].V[1])) : 0;
            for (int d = 0; d < 6; d++)
            {
                int j = BattleHexGrid.NeighborIndex(cols, rows, i, d);
                var a = vertices[(d + 2) % 6]; var b = vertices[(d + 3) % 6];
                if (j >= 0 && IsSea(j)) g.DrawLine(shore, a, b);
                else if (j > i && Province(i) != Province(j)) g.DrawLine(boundary, a, b);
                if ((edges & (1 << d)) != 0)
                    g.DrawLine(river, centre, new PointF((a.X + b.X) / 2, (a.Y + b.Y) / 2));
            }
        }
        using var inlet = new SolidBrush(ColorOf(0x438cad));
        var flare = new PointF[4];
        for (int i = 0; i < tiles.Count; i++)
        {
            if (i % cols == 0) cancel.ThrowIfCancellationRequested();
            var decor = tiles[i].Decor;
            if (Id(decor) != RiverMouths.TerrainId) continue;
            int facing = Convert.ToInt32(decor.V[1]);
            if ((uint)facing >= 6) continue;
            Position(i, out var centre);
            var a = vertices[(facing + 2) % 6];
            var b = vertices[(facing + 3) % 6];
            float nx = (a.X + b.X) / 2 - centre.X, ny = (a.Y + b.Y) / 2 - centre.Y;
            centre.X += (float)(Convert.ToInt32(decor.V[2]) * scale);
            centre.Y += (float)(Convert.ToInt32(decor.V[3]) * scale);
            // At the shared edge the inlet is as wide as the river. It opens
            // into the water, centred on the stored (possibly shifted) sprite.
            PointF Point(float depth, float side) => new(centre.X + nx * depth - ny * side,
                centre.Y + ny * depth + nx * side);
            flare[0] = Point(1.02f, -.16f);
            flare[1] = Point(1.02f, .16f);
            flare[2] = Point(.46f, .32f);
            flare[3] = Point(.46f, -.32f);
            g.FillPolygon(inlet, flare);
        }
    }

    public static (Bitmap Image, RasterFrame Frame) Source(MapProject project, CancellationToken cancel = default)
    {
        var frame = RasterFrame.Inspect(project);
        var role = project.Water != null ? Layer.Water : frame.Reference;
        double aspect = frame.Aspect;
        int w = Math.Clamp((int)Math.Round(850 * Math.Min(1, aspect)), 1, 850);
        int h = Math.Clamp((int)Math.Round(850 * Math.Min(1, 1 / aspect)), 1, 850);
        var samples = RasterSource.Read(project, role, frame, new(), w, h, cancel);
        var pixel = samples.Values;
        for (int i = 0; i < pixel.Length; i++)
        {
            int c = pixel[i];
            int color = role switch
            {
                Layer.Water => Palette.WaterClass(c) switch { 0 => Land, 1 => Ocean, 2 => 0x82b6cc, 3 => 0x438cad, _ => 0xf5f5f3 },
                Layer.Ground => Palette.GroundClass(c) is var k && k >= 0 ? Ground[k] : 0xf5f5f3,
                Layer.Features => TerrainColor(0, Palette.FeatureClass(c)),
                Layer.Cover => Palette.CoverClass(c) switch { 10 or 95 => 0x799c79, 60 => Ground[2], 70 => Ground[3], 80 => Ocean, 90 => 0x93b7a4, > 0 => Ground[1], _ => 0xf5f5f3 },
                Layer.Elevation => HeightColor(samples.Metres(i)),
                _ => c < 0 ? 0xf5f5f3 : c
            };
            pixel[i] = unchecked((int)0xff000000) | color;
        }
        var image = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var buffer = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, image.PixelFormat);
        try { Marshal.Copy(pixel, 0, buffer.Scan0, pixel.Length); }
        finally { image.UnlockBits(buffer); }
        return (image, frame);
    }

    static int HeightColor(double z) => !double.IsFinite(z) ? 0xf5f5f3 :
        z < 0 ? Ocean : z < 200 ? 0xabc79d : z < 600 ? 0xc7c59a : z < 1500 ? 0xbba27e : z < 2600 ? 0x9b8470 : 0xe3e4db;
}
