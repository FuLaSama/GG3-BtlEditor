using BtlCore.Front;
using SkiaSharp;

namespace BtlMapRenderer;

internal static class MapGeometry
{
    public const int ColumnStep = BattleHexGrid.ColW * BattleHexGrid.Scale;
    public const int RowStep = BattleHexGrid.RowH * BattleHexGrid.Scale;
    public const int HalfHeight = RowStep / 2;
    public const int Radius = BattleHexGrid.OriginX * BattleHexGrid.Scale;

    public static SKPath Hexagon()
    {
        var path = new SKPath();
        var points = BattleHexGrid.HexFill;
        path.MoveTo(points[0] * BattleHexGrid.Scale, points[1] * BattleHexGrid.Scale);
        for (int i = 2; i < points.Length; i += 2)
            path.LineTo(points[i] * BattleHexGrid.Scale, points[i + 1] * BattleHexGrid.Scale);
        path.Close();
        return path;
    }
}

public sealed class MapCamera
{
    public float Zoom { get; }
    public SKPoint Offset { get; }

    public MapCamera(float zoom = 1, SKPoint offset = default)
    {
        if (!float.IsFinite(zoom) || zoom <= 0) throw new ArgumentOutOfRangeException(nameof(zoom));
        if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y)) throw new ArgumentOutOfRangeException(nameof(offset));
        Zoom = zoom;
        Offset = offset;
    }

    public SKPoint ToScreen(SKPoint world) => new(world.X * Zoom + Offset.X, world.Y * Zoom + Offset.Y);
    public SKPoint ToWorld(SKPoint screen) => new((screen.X - Offset.X) / Zoom, (screen.Y - Offset.Y) / Zoom);
    public MapCamera Pan(float dx, float dy) => new(Zoom, new(Offset.X + dx, Offset.Y + dy));
    public MapCamera ZoomAt(SKPoint screen, float newZoom)
    {
        var world = ToWorld(screen);
        return new(newZoom, new(screen.X - world.X * newZoom, screen.Y - world.Y * newZoom));
    }
}
