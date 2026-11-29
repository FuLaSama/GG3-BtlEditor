using BtlCore.Fb;
using BtlMapRenderer;
using BtldMapEditor;
using BtldMapEditor.Front;
using SkiaSharp;

internal static class RendererReferenceChecks
{
    public static void Run(string root, string file)
    {
        string dist = Path.Combine(root, "dist");
        GameSettings.SetExternalDataDir(dist);
        GameSettings.LoadAllSettings();
        if (!TerrainSpriteRenderer.TryCreate(out var reference, out var error)) throw new Exception(error);
        using var oldRenderer = reference;
        var result = BtlToFront.FromFile(file);
        if (!result.Ok) throw new InvalidDataException(string.Join(Environment.NewLine, result.Issues));
        var doc = result.Document;
        var data = FrontTerrain.FromCells(doc, FrontNav.RebuildCells(doc));
        var scene = MapScene.FromDocument(doc);
        using var assets = new MapAssets(key =>
        {
            string path = Path.Combine(dist, "GameData", key);
            return File.Exists(path) ? File.OpenRead(path) : null;
        });
        using var renderer = new MapRenderer(scene, assets);
        int center = scene.Height / 2 * scene.Width + scene.Width / 2;
        var shores = data.Cells.Where(c => c.IsCoast(data.Cells, data.Width, data.Height));
        int coast = shores.MinBy(c => Math.Abs(c.Index - center))?.Index ?? center;
        foreach (int index in new[] { center, coast }.Distinct())
        {
            var point = scene.Center(index);
            int w = Math.Min(700, TerrainGeometry.CanvasWidth(scene.Width));
            int h = Math.Min(500, TerrainGeometry.CanvasHeight(scene.Height));
            int x = Math.Clamp((int)point.X - w / 2, -TerrainGeometry.Pad, TerrainGeometry.CanvasWidth(scene.Width) - TerrainGeometry.Pad - w);
            int y = Math.Clamp((int)point.Y - h / 2, -TerrainGeometry.Pad, TerrainGeometry.CanvasHeight(scene.Height) - TerrainGeometry.Pad - h);
            var region = new Rectangle(x + TerrainGeometry.Pad, y + TerrainGeometry.Pad, w, h);
            var expected = PixelBuffer.FromBitmap(reference.RenderRegion(data, true, true, region));
            using var surface = SKSurface.Create(new SKImageInfo(w, h));
            surface.Canvas.Clear(new SKColor(32, 34, 30));
            renderer.Draw(surface.Canvas, new(w, h), new(1, new(-x, -y)), MapStyle.Textures);
            using var snapshot = surface.Snapshot();
            using var actual = SKBitmap.FromImage(snapshot);
            int close = 0;
            for (int i = 0; i < w * h; i++)
            {
                int rgb = expected.Argb[i];
                var p = actual.GetPixel(i % w, i / w);
                if (Math.Abs(((rgb >> 16) & 255) - p.Red) <= 4 && Math.Abs(((rgb >> 8) & 255) - p.Green) <= 4
                    && Math.Abs((rgb & 255) - p.Blue) <= 4) close++;
            }
            Console.WriteLine($"cell {index}: {close}/{w*h} pixels within 4 levels per RGB channel ({100d * close / (w*h):F2}%)");
            if (close < .95 * w * h) throw new InvalidOperationException("Terrain differs from the desktop reference.");
        }
    }
}
