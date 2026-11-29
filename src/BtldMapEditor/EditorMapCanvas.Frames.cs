using System.ComponentModel;
using System.Drawing.Imaging;
using BtlCore.Front;
using BtlMapRenderer;
using BtldMapEditor.Front;
using SkiaSharp;

namespace BtldMapEditor;

public partial class EditorMapCanvas
{
    readonly Dictionary<(float,FontStyle),Font> _paintFonts = new();
    Font PaintFont(float size, FontStyle style)
    {
        if (!_paintFonts.TryGetValue((size,style), out var font))
            _paintFonts[(size,style)] = font = new Font("Segoe UI",size,style);
        return font;
    }

    Win32MapSurface _windowSurface;
    MapScene _mapScene;
    MapAssets _mapAssets;
    MapRenderer _gpuMap, _rasterMap;
    bool _mapContentDirty = true, _paintingWindow, _gpuUnavailable;
    string _assetRoot, _externalRoot;
    readonly SKPath _markerHex = new();
    readonly SKPaint _marker = new() { IsAntialias = true };
    public string RenderingBackend { get; private set; }
    public event Action<string> RenderingBackendChanged;
    public FrameStats LastFrameStats { get; private set; }
    internal float RowPitch => _radius * (float)BattleHexGrid.RowH / BattleHexGrid.OriginX;

    MapCamera CameraAt(Point scroll)
    {
        float zoom = (float)_radius / (BattleHexGrid.OriginX * BattleHexGrid.Scale);
        return new(zoom, new(10 + scroll.X, 10 + scroll.Y - BattleHexGrid.OriginY * BattleHexGrid.Scale * zoom));
    }

    void SyncMapScene()
    {
        if (!_mapContentDirty) return;
        int width = MapCols, height = MapRows;
        int climate = (int)FrontNav.ScalarI64(FrontNav.Map(_doc), 1);
        if (width <= 0 || height <= 0 || (long)width * height != _cells.Count)
        {
            DisposeScene();
            return;
        }
        if (_mapScene == null || _mapScene.Width != width || _mapScene.Height != height || _mapScene.DefaultClimate != climate)
        {
            DisposeScene();
            var tiles = new MapTile[_cells.Count];
            for (int i = 0; i < tiles.Length; i++) tiles[i] = TerrainTile(_cells[i]);
            _mapScene = new(width, height, tiles, climate);
        }
        else
        {
            if (_gpuMap != null) _windowSurface.ActivateForRelease();
            for (int i = 0; i < _cells.Count; i++) _mapScene.ReplaceTile(i, TerrainTile(_cells[i]));
        }
        _mapContentDirty = false;
    }

    // MapCell is also the desktop's in-progress brush/history projection.
    // The desktop draws its own unit badges (including general stars).
    static MapTile TerrainTile(MapCell cell)
    {
        var b = FrontNav.BuildingData(cell.TriggerBldg);
        var building = b == null ? default : new MapBuilding(FrontNav.MemberU16(b,1), (byte)FrontNav.MemberI64(b,3),
            (byte)FrontNav.MemberI64(b,2), (sbyte)FrontNav.MemberI64(b,4), (sbyte)FrontNav.MemberI64(b,5));
        var info = FrontNav.ChildStruct(cell.Unit,0);
        bool right = info != null && (byte)FrontNav.MemberI64(info,info.V.Count == 12 ? 6 : 5) != 0;
        return new(cell.Terrain, Feature(0x800,cell.AttrA2), Feature(0x400,cell.Attr), Feature(0x1000,cell.AttrA3),
            building, (byte)FrontNav.ScalarI64(FrontNav.FortDetail(cell.TriggerFort),0), right);
        TerrainFeature Feature(int flag, BtlStruct attr) => (cell.Terrain & flag) == 0 || attr == null ? default :
            new(FrontNav.AttrU8(attr,0), FrontNav.AttrU8(attr,1), FrontNav.AttrI8(attr,2), FrontNav.AttrI8(attr,3));
    }

    Stream OpenMapAsset(string key)
    {
        var path = Path.Combine(_assetRoot, key);
        if (key.StartsWith("Buildings/") && !Directory.Exists(Path.Combine(_assetRoot,"Buildings")))
            path = Path.Combine(_assetRoot,"Entities",key["Buildings/".Length..]);
        if (File.Exists(path)) return File.OpenRead(path);
        if (!key.Contains('/'))
        {
            string located = GameSettings.FindFile(key);
            if (located != null) return File.OpenRead(located);
        }
        if (!key.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
        string alternate = TerrainAtlas.ResolveTexture(Path.GetDirectoryName(path), Path.GetFileName(path));
        if (alternate == null) return null;
        if (!alternate.EndsWith(".pkm", StringComparison.OrdinalIgnoreCase)) return File.OpenRead(alternate);
        using var bitmap = TerrainAtlas.LoadSheet(alternate).ToBitmap();
        var encoded = new MemoryStream();
        try { bitmap.Save(encoded, ImageFormat.Png); encoded.Position = 0; return encoded; }
        catch { encoded.Dispose(); throw; }
    }

    void EnsureAssets()
    {
        if (_assetRoot != null && _externalRoot == GameSettings.ExternalDataDir && (_mapAssets != null || _spriteLoadError != null)) return;
        _externalRoot = GameSettings.ExternalDataDir;
        string root = GameSettings.GetGameDataRoot();
        if (root != _assetRoot)
        {
            DisposeRenderers();
            _mapAssets?.Dispose();
            _mapAssets = null;
            _spriteLoadError = null;
            _assetRoot = root;
        }
        if (_mapAssets != null || _spriteLoadError != null) return;
        try
        {
            _mapAssets = new MapAssets(OpenMapAsset);
            DisposeRenderers();
        }
        catch (Exception ex) when (IsAssetError(ex)) { _spriteLoadError = ex.Message; }
    }

    static bool IsAssetError(Exception ex) => ex is IOException or UnauthorizedAccessException or System.Xml.XmlException
        or System.Text.Json.JsonException or FormatException or InvalidDataException;

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!HasMap || _cells.Count == 0)
        {
            if (_paintingWindow) ReportBackend(null);
            e.Graphics.Clear(BackColor);
            DrawWelcomeText(e.Graphics);
        }
        else if (ClientSize.Width > 0 && ClientSize.Height > 0)
        {
            if (!_paintingWindow || _gpuUnavailable || !PaintGpu())
            {
                PaintRaster(e.Graphics);
                if (_paintingWindow) ReportBackend("Skia / CPU");
            }
        }
        base.OnPaint(e);
    }

    void ReportBackend(string backend)
    {
        if (backend == RenderingBackend) return;
        RenderingBackend = backend;
        RenderingBackendChanged?.Invoke(backend);
    }

    bool PaintGpu()
    {
        try
        {
            _windowSurface ??= new Win32MapSurface(Handle);
            var canvas = _windowSurface.BeginFrame(ClientSize);
            DrawEditorFrame(canvas, _windowSurface.Context);
            _windowSurface.Present();
            ReportBackend("Skia / OpenGL");
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or DllNotFoundException)
        {
            System.Diagnostics.Trace.WriteLine($"Map GPU initialization/presentation: {ex.Message}");
            ReleaseWindowSurface();
            _gpuUnavailable = true;
            return false;
        }
    }

    void PaintRaster(Graphics graphics)
    {
        using var pixels = new SKBitmap(new SKImageInfo(ClientSize.Width, ClientSize.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(pixels);
        DrawEditorFrame(canvas, null);
        using var bitmap = new Bitmap(pixels.Width, pixels.Height, pixels.RowBytes, PixelFormat.Format32bppRgb, pixels.GetPixels());
        graphics.DrawImageUnscaled(bitmap, 0, 0);
    }

    void DrawEditorFrame(SKCanvas canvas, GRContext gpu)
    {
        var size = new SKSizeI(ClientSize.Width, ClientSize.Height);
        canvas.Clear(new SKColor(BackColor.R, BackColor.G, BackColor.B));
        SyncMapScene();
        if (_mapScene == null) return;
        // Sketch colors also use the terrain definitions. Atlas pixels load on first draw.
        EnsureAssets();
        ref MapRenderer slot = ref (gpu == null ? ref _rasterMap : ref _gpuMap);
        var map = slot ??= new MapRenderer(_mapScene,_mapAssets);
        bool textures = _visualStyle == MapVisualStyle.Sprite && _spriteLoadError == null;
        var camera = CameraAt(AutoScrollPosition);
        var layers = _renderMode switch
        {
            MapRenderMode.All => MapLayers.Sites,
            MapRenderMode.BuildingsOnly => MapLayers.Buildings,
            MapRenderMode.FortificationsOnly => MapLayers.Forts,
            MapRenderMode.DecorationsOnly => MapLayers.DecorationColors,
            _ => MapLayers.Ground
        };
        try { LastFrameStats = map.Draw(canvas, size, camera, textures ? MapStyle.Textures : MapStyle.Hexagons, gpu: gpu, layers: layers); }
        catch (Exception ex) when (textures && IsAssetError(ex))
        {
            _spriteLoadError = ex.Message;
            textures = false;
            canvas.Clear(new SKColor(BackColor.R, BackColor.G, BackColor.B));
            LastFrameStats = map.Draw(canvas, size, camera, MapStyle.Hexagons, gpu: gpu, layers: layers);
        }
        DrawOverlayTiles(canvas, textures);
        DrawMarker(canvas, camera, _dropPreviewIndex, false);
        DrawMarker(canvas, camera, _selectedCellIndex, true);
        if (_visualStyle == MapVisualStyle.Sprite && !textures)
        {
            using var face = SKTypeface.FromFamilyName("Microsoft YaHei");
            using var font = new SKFont(face, 14);
            using var paint = new SKPaint { Color = SKColors.Firebrick, IsAntialias = true };
            canvas.DrawText("贴图加载失败，已显示六边形：" + _spriteLoadError, 12, 24, SKTextAlign.Left, font, paint);
        }
    }

    void DrawMarker(SKCanvas canvas, MapCamera camera, int index, bool selected)
    {
        if ((uint)index >= _cells.Count) return;
        var center = camera.ToScreen(_mapScene.Center(index));
        _markerHex.Rewind();
        _markerHex.MoveTo(center.X + _hexTemplate[0].X, center.Y + _hexTemplate[0].Y);
        for (int i = 1; i < 6; i++) _markerHex.LineTo(center.X + _hexTemplate[i].X, center.Y + _hexTemplate[i].Y);
        _markerHex.Close();
        _marker.Style = selected ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
        _marker.Color = selected ? new(20,184,166) : new(255,255,255,130);
        _marker.StrokeWidth = 3;
        canvas.DrawPath(_markerHex, _marker);
    }

    void DisposeGpuMap()
    {
        if (_gpuMap == null) return;
        _windowSurface.ActivateForRelease();
        _gpuMap.Dispose();
        _gpuMap = null;
    }

    void DisposeRenderers()
    {
        DisposeGpuMap();
        _rasterMap?.Dispose(); _rasterMap = null;
    }

    void DisposeScene()
    {
        DisposeRenderers();
        _mapScene = null;
        DropOverlayTiles();
    }

    void ReleaseWindowSurface()
    {
        DisposeGpuMap();
        _windowSurface?.Dispose(); _windowSurface = null;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        ReleaseWindowSurface();
        _gpuUnavailable = false;
        base.OnHandleDestroyed(e);
    }

    void DisposeMapDrawing()
    {
        ReleaseWindowSurface();
        DisposeScene();
        _mapAssets?.Dispose(); _mapAssets = null;
        _marker.Dispose();
        _markerHex.Dispose();
    }
}
