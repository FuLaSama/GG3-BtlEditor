using System.Drawing.Drawing2D;
using LayerMap.Core;

namespace LayerMap.Desktop;

internal sealed class CropCanvas : Control
{
    Bitmap? image;
    PointF? start;
    MapArea area = new();
    public Action<MapArea>? AreaChanged { get; set; }

    public CropCanvas()
    {
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        BackColor = Color.FromArgb(242, 244, 241);
        Cursor = Cursors.Cross;
        ResizeRedraw = true;
    }

    public void SetSource(Bitmap? next, MapArea selection)
    {
        var old = image;
        image = next;
        old?.Dispose();
        SetArea(selection);
    }

    public void SetArea(MapArea selection)
    {
        area = selection;
        Invalidate();
    }

    RectangleF Picture()
    {
        if (image == null || Width <= 16 || Height <= 16) return RectangleF.Empty;
        float scale = Math.Min((Width - 16f) / image.Width, (Height - 16f) / image.Height);
        float w = image.Width * scale, h = image.Height * scale;
        return new((Width - w) / 2, (Height - h) / 2, w, h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var frame = Picture();
        if (image == null || frame.IsEmpty)
        {
            TextRenderer.DrawText(e.Graphics, "导入一张图层，或打开北美示例", Font, ClientRectangle,
                ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        var g = e.Graphics;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.DrawImage(image, frame);
        var selected = RectangleF.FromLTRB((float)(frame.Left + area.Left * frame.Width),
            (float)(frame.Top + area.Top * frame.Height), (float)(frame.Left + area.Right * frame.Width),
            (float)(frame.Top + area.Bottom * frame.Height));
        using var mask = new Region(frame);
        mask.Exclude(selected);
        using var shade = new SolidBrush(Color.FromArgb(115, 32, 43, 47));
        g.FillRegion(shade, mask);
        using var line = new Pen(Color.FromArgb(19, 86, 109), 2) { DashStyle = DashStyle.Dash };
        g.DrawRectangle(line, selected.X, selected.Y, selected.Width, selected.Height);
    }

    PointF Relative(Point point)
    {
        var frame = Picture();
        return new PointF(Math.Clamp((point.X - frame.X) / frame.Width, 0, 1), Math.Clamp((point.Y - frame.Y) / frame.Height, 0, 1));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Picture().Contains(e.Location)) return;
        start = Relative(e.Location);
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (start is not { } from || !Capture) return;
        var to = Relative(e.Location);
        if (Math.Abs(from.X - to.X) < .003 || Math.Abs(from.Y - to.Y) < .003) return;
        var next = new MapArea(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y), Math.Max(from.X, to.X), Math.Max(from.Y, to.Y));
        SetArea(next);
        AreaChanged?.Invoke(next);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        start = null;
        Capture = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) image?.Dispose();
        base.Dispose(disposing);
    }
}
