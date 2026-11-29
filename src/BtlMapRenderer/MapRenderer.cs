using SkiaSharp;

namespace BtlMapRenderer;

public enum MapStyle { Hexagons, Textures }
[Flags]
public enum MapLayers { Ground = 0, Buildings = 1, Forts = 2, Sites = Buildings | Forts, DecorationColors = 4 }
public readonly record struct FrameStats(int DrawnChunks, int BuiltChunks, int ResidentChunks);

/// <summary>Draw and dispose on the host's rendering thread. The host owns its canvas, context and assets.</summary>
public sealed class MapRenderer : IDisposable
{
    private const int ChunkPixels = 512;
    private readonly record struct Key(int X, int Y, int Step, MapStyle Style, MapLayers Layers)
    {
        public SKRect Bounds => SKRect.Create(X * (float)ChunkPixels * Step, Y * (float)ChunkPixels * Step,
            ChunkPixels * Step, ChunkPixels * Step);
    }

    private readonly MapScene scene;
    private readonly MapAssets? assets;
    private readonly int capacity;
    private readonly Dictionary<Key, (SKImage Image, LinkedListNode<Key> Node)> cache = new();
    private readonly LinkedList<Key> recent = new();
    private readonly SKPath hex = MapGeometry.Hexagon();
    private readonly SKPaint selection = new() { Style = SKPaintStyle.Stroke, Color = new(255, 197, 39), IsAntialias = true };
    private GRContext? lastContext;
    private bool disposed;

    /// <param name="maxChunks">Each cached RGBA chunk uses about 1 MiB, excluding driver and atlas memory.</param>
    public MapRenderer(MapScene scene, MapAssets? assets = null, int maxChunks = 48)
    {
        this.scene = scene ?? throw new ArgumentNullException(nameof(scene));
        this.assets = assets;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxChunks);
        capacity = maxChunks;
        scene.Changed += InvalidateCell;
    }

    public FrameStats Draw(SKCanvas canvas, SKSizeI viewport, MapCamera camera, MapStyle style,
        int selectedIndex = -1, GRContext? gpu = null, bool showUnits = false)
        => Draw(canvas, viewport, camera, style, MapLayers.Sites, selectedIndex, gpu, showUnits);

    public FrameStats Draw(SKCanvas canvas, SKSizeI viewport, MapCamera camera, MapStyle style, MapLayers layers,
        int selectedIndex = -1, GRContext? gpu = null, bool showUnits = false)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(camera);
        using var state = new SKAutoCanvasRestore(canvas);
        canvas.ClipRect(SKRect.Create(viewport.Width, viewport.Height));
        canvas.Translate(camera.Offset);
        canvas.Scale(camera.Zoom);
        return VisitViewport(canvas, viewport, camera, style, gpu, selectedIndex, showUnits, int.MaxValue, layers);
    }

    /// <summary>Prepare a predicted pan or zoom on the render thread while idle. Returns the number of newly rendered chunks.</summary>
    public int Prepare(SKSizeI viewport, MapCamera camera, MapStyle style, int maxNewChunks = 1, GRContext? gpu = null)
        => Prepare(viewport, camera, style, MapLayers.Sites, maxNewChunks, gpu);

    public int Prepare(SKSizeI viewport, MapCamera camera, MapStyle style, MapLayers layers, int maxNewChunks = 1, GRContext? gpu = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxNewChunks);
        ArgumentNullException.ThrowIfNull(camera);
        return VisitViewport(null, viewport, camera, style, gpu, -1, false, maxNewChunks, layers).BuiltChunks;
    }

    private FrameStats VisitViewport(SKCanvas? canvas, SKSizeI viewport, MapCamera camera, MapStyle style,
        GRContext? gpu, int selectedIndex, bool showUnits, int budget, MapLayers layers)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!Enum.IsDefined(style)) throw new ArgumentOutOfRangeException(nameof(style));
        if (style == MapStyle.Textures && assets == null) throw new InvalidOperationException("Texture mode requires MapAssets.");
        if (!ReferenceEquals(gpu, lastContext)) { ReleaseCache(); lastContext = gpu; }
        if (viewport.Width <= 0 || viewport.Height <= 0 || budget == 0) return new(0, 0, cache.Count);
        int extent = style == MapStyle.Textures ? assets!.Reach : MapGeometry.Radius;
        var first = camera.ToWorld(default);
        var last = camera.ToWorld(new(viewport.Width, viewport.Height));
        var visible = SKRect.Intersect(new(first.X, first.Y, last.X, last.Y), new(-extent, -extent,
            scene.Width * (float)MapGeometry.ColumnStep + extent, scene.Height * (float)MapGeometry.RowStep + extent));
        if (visible.IsEmpty) return new(0, 0, cache.Count);

        // A zoomed-out tile covers more world pixels without allocating a larger texture.
        int step = 1;
        while (step < (1 << 20) && camera.Zoom * step <= 0.5f) step *= 2;
        float span = ChunkPixels * (float)step;
        int built = 0, drawn = 0;
        for (int y = (int)MathF.Floor(visible.Top / span); y < (int)MathF.Ceiling(visible.Bottom / span); y++)
        for (int x = (int)MathF.Floor(visible.Left / span); x < (int)MathF.Ceiling(visible.Right / span); x++)
        {
            var key = new Key(x, y, step, style, layers & (style == MapStyle.Hexagons ? MapLayers.DecorationColors : MapLayers.Sites));
            if (!cache.TryGetValue(key, out var entry))
            {
                var image = RenderChunk(key, gpu);
                if (cache.Count >= capacity) Evict(recent.Last!.Value);
                entry = (image, recent.AddFirst(key));
                cache.Add(key, entry);
                built++;
            }
            else
            {
                recent.Remove(entry.Node);
                recent.AddFirst(entry.Node);
            }
            canvas?.DrawImage(entry.Image, key.Bounds);
            drawn++;
            if (canvas == null && (built == budget || drawn == capacity)) return new(0, built, cache.Count);
        }
        if (canvas == null) return new(0, built, cache.Count);
        if (showUnits) new TerrainPainter(canvas, scene, hex, visible, assets).DrawUnits();
        if ((uint)selectedIndex < (long)scene.Width * scene.Height)
        {
            canvas.Translate(scene.Center(selectedIndex));
            selection.StrokeWidth = 2.5f / camera.Zoom;
            canvas.DrawPath(hex, selection);
        }
        return new(drawn, built, cache.Count);
    }

    private SKImage RenderChunk(Key key, GRContext? gpu)
    {
        var info = new SKImageInfo(ChunkPixels, ChunkPixels, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = (gpu == null ? SKSurface.Create(info) : SKSurface.Create(gpu, true, info))
            ?? throw new InvalidOperationException("Could not allocate map chunk surface.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(1f / key.Step);
        var bounds = key.Bounds;
        canvas.Translate(-bounds.Left, -bounds.Top);
        var painter = new TerrainPainter(canvas, scene, hex, bounds, assets);
        painter.Draw(key.Style, key.Layers);
        return surface.Snapshot();
    }

    private void InvalidateCell(int index)
    {
        var center = scene.Center(index);
        foreach (var key in cache.Keys.ToArray())
        {
            // Sea and climate determine the masks of the six adjacent cells as well.
            int reach = key.Style == MapStyle.Textures ? assets!.Reach + MapGeometry.RowStep : MapGeometry.Radius + 4;
            if (key.Bounds.IntersectsWith(new(center.X - reach, center.Y - reach, center.X + reach, center.Y + reach)))
                Evict(key);
        }
    }

    private void Evict(Key key)
    {
        var entry = cache[key];
        recent.Remove(entry.Node);
        cache.Remove(key);
        entry.Image.Dispose();
    }

    /// <summary>Call while the old GPU context is still valid, e.g. before a surface is torn down or on memory pressure.</summary>
    public void ReleaseCache()
    {
        foreach (var entry in cache.Values) entry.Image.Dispose();
        cache.Clear();
        recent.Clear();
        lastContext = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        scene.Changed -= InvalidateCell;
        ReleaseCache();
        hex.Dispose();
        selection.Dispose();
    }
}
