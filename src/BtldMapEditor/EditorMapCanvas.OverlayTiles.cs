using System.Drawing.Imaging;
using System.Drawing.Text;
using SkiaSharp;

namespace BtldMapEditor;

public partial class EditorMapCanvas
{
    // Desktop annotations use existing GDI fonts, icons and editing rules. Only newly
    // exposed tiles are rasterized; ordinary pan composites the retained images on the GPU.
    const int OverlaySize = 256;
    const int OverlayCapacity = 128;
    readonly Dictionary<Point, (SKImage Image, LinkedListNode<Point> Node)> _overlayTiles = new();
    readonly LinkedList<Point> _overlayUsage = new();
    (int Radius, int Dpi, MapRenderMode Mode, bool Textures, bool Ids, bool Coords, bool Offsets,
        bool Provinces, int Ink, int StrokeCount) _overlaySettings;

    void DrawOverlayTiles(SKCanvas canvas, bool textures)
    {
        var settings = (Radius, DeviceDpi, RenderMode, textures, ShowCellIds, ShowCellCoordinates,
            ShowCellOffsets, ShowProvinces, ProvinceInk, ProvinceStroke.Count);
        if (_overlaySettings != settings)
        {
            DropOverlayTiles();
            _overlaySettings = settings;
        }
        var offset = AutoScrollPosition;
        int left = -offset.X / OverlaySize, top = -offset.Y / OverlaySize;
        int right = (ClientSize.Width - 1 - offset.X) / OverlaySize;
        int bottom = (ClientSize.Height - 1 - offset.Y) / OverlaySize;
        for (int y = top; y <= bottom; y++)
        for (int x = left; x <= right; x++)
        {
            var key = new Point(x,y);
            if (!_overlayTiles.TryGetValue(key, out var tile))
            {
                var image = MakeOverlayTile(x * OverlaySize, y * OverlaySize, textures);
                if (_overlayTiles.Count >= OverlayCapacity)
                {
                    var last = _overlayUsage.Last;
                    _overlayTiles[last.Value].Image.Dispose();
                    _overlayTiles.Remove(last.Value);
                    _overlayUsage.RemoveLast();
                }
                tile = (image, _overlayUsage.AddFirst(key));
                _overlayTiles.Add(key, tile);
            }
            else
            {
                _overlayUsage.Remove(tile.Node);
                _overlayUsage.AddFirst(tile.Node);
            }
            canvas.DrawImage(tile.Image, x * OverlaySize + offset.X, y * OverlaySize + offset.Y);
        }
    }

    SKImage MakeOverlayTile(int left, int top, bool textures)
    {
        using var pixels = new SKBitmap(new SKImageInfo(OverlaySize, OverlaySize, SKColorType.Bgra8888, SKAlphaType.Premul));
        pixels.Erase(SKColors.Transparent);
        using (var bitmap = new Bitmap(OverlaySize, OverlaySize, pixels.RowBytes, PixelFormat.Format32bppPArgb, pixels.GetPixels()))
        {
            bitmap.SetResolution(DeviceDpi, DeviceDpi);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.TranslateTransform(-left, -top);
            var clip = new Rectangle(left, top, OverlaySize, OverlaySize);
            // At minimum zoom a label can extend well beyond the hexagon that owns it.
            clip.Inflate(80 * DeviceDpi / 96, 20 * DeviceDpi / 96);
            PaintEditorOverlays(graphics, clip, textures);
        }
        pixels.SetImmutable();
        return SKImage.FromBitmap(pixels);
    }

    void DropOverlayTiles()
    {
        foreach (var tile in _overlayTiles.Values) tile.Image.Dispose();
        _overlayTiles.Clear();
        _overlayUsage.Clear();
    }
}
