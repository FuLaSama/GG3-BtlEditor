using BtlCore.Front;
using BtldMapEditor.Front;

namespace BtldMapEditor;

public partial class EditorMapCanvas
{
    internal int? ProvinceBrushAnchor { get; set; }
    readonly HashSet<int> _provinceStroke = new();

    internal void PreviewProvinceCell(int cell)
    {
        var grid = FrontNav.ChildVec(FrontNav.Triggers(Document), 2);
        if (ProvinceBrushAnchor is not int anchor || (uint)cell >= (grid?.V.Count ?? 0) ||
            Convert.ToInt32(grid.V[cell]) == anchor || !_provinceStroke.Add(cell)) return;
        // 边界由相邻两格共同绘制。只重绘这一带的缓存，鼠标抬起时一次写入 BTL。
        if (TryGetCellCenter(cell, out float x, out float y))
        {
            float margin = 2 * Math.Max(Radius, RowPitch) + 4;
            for (int ty = Math.Max(0, (int)((y - margin) / OverlaySize)); ty <= (int)((y + margin) / OverlaySize); ty++)
            for (int tx = Math.Max(0, (int)((x - margin) / OverlaySize)); tx <= (int)((x + margin) / OverlaySize); tx++)
                if (_overlayTiles.Remove(new Point(tx, ty), out var tile))
                {
                    tile.Image.Dispose();
                    _overlayUsage.Remove(tile.Node);
                }
        }
        Invalidate();
    }

    internal int[] TakeProvinceStroke()
    {
        if (_provinceStroke.Count == 0) return [];
        var cells = _provinceStroke.ToArray();
        _provinceStroke.Clear();
        DropOverlayTiles();
        Invalidate();
        return cells;
    }

    bool showProvinces;
    public bool ShowProvinces
    {
        get => showProvinces;
        set { if (showProvinces != value) { showProvinces = value; Invalidate(); } }
    }
    bool highlightSelectedProvince;
    internal bool HighlightSelectedProvince
    {
        get => highlightSelectedProvince;
        set { if (highlightSelectedProvince != value) { highlightSelectedProvince = value; Invalidate(); } }
    }
    internal int HighlightedProvince
    {
        get
        {
            if (!ShowProvinces || !HighlightSelectedProvince || SelectedCellIndex < 0) return -1;
            if (ProvinceBrushAnchor is int anchor) return anchor;
            var state = FrontNav.Triggers(Document);
            var grid = FrontNav.ChildVec(state, 2);
            return FrontNav.ScalarI64(state, 5) != 0 && SelectedCellIndex < (grid?.V.Count ?? 0)
                ? Convert.ToInt32(grid.V[SelectedCellIndex]) : -1;
        }
    }
    sealed class ProvinceOverlay
    {
        readonly BtlVector grid;
        readonly Dictionary<int,int> owners = new();
        readonly Dictionary<int,Color> colors = new();
        readonly HashSet<int> labels;
        readonly int width, height, selected;
        readonly HashSet<int> stroke;
        readonly int? brushAnchor;
        static readonly int[] DeltaX = { 1, 0, -1, -1, 0, 1 };
        static readonly int[] EvenY = { 0, 1, 0, -1, -1, -1 }, OddY = { 1, 1, 1, 0, -1, 0 };

        public ProvinceOverlay(EditorMapCanvas canvas)
        {
            var doc = canvas._doc;
            selected = canvas.HighlightedProvince;
            stroke = canvas._provinceStroke;
            brushAnchor = canvas.ProvinceBrushAnchor;
            width = canvas.MapCols; height = canvas.MapRows;
            var trigger = FrontNav.Child(doc.Root, 5);
            grid = FrontNav.ChildVec(trigger, 2);
            labels = FrontNav.ChildVec(trigger, 3)?.V.Select(Convert.ToInt32).ToHashSet() ?? new();
            foreach (var row in FrontNav.TableItems(FrontNav.ChildVec(trigger, 6)))
                owners[(int)FrontNav.ScalarI64(row, 0)] = (int)FrontNav.ScalarI64(row, 1);
            foreach (var row in FrontNav.TableItems(FrontNav.FactionList(doc)))
            {
                var info = FrontNav.ChildStruct(row, 0);
                uint rgba = FrontNav.MemberU32(info, 11);
                colors[FrontNav.MemberU16(info, 0)] = Color.FromArgb(96, (byte)rgba, (byte)(rgba >> 8), (byte)(rgba >> 16));
            }
        }
        int At(int cell) => brushAnchor is int target && stroke.Contains(cell) ? target
            : (uint)cell < (grid?.V.Count ?? 0) ? Convert.ToInt32(grid.V[cell]) : -1;

        public void Draw(Graphics g, int cell, PointF[] hex, Func<Color,SolidBrush> brush, Pen province, Pen border, Pen selection)
        {
            int anchor = At(cell);
            if (anchor < 0) return;
            int owner = owners.GetValueOrDefault(anchor, -1);
            g.FillPolygon(brush(colors.GetValueOrDefault(owner, Color.FromArgb(70, 125, 126, 120))), hex);
            if (anchor == selected) g.FillPolygon(brush(Color.FromArgb(105, 32, 219, 190)), hex);
            int x = cell % width, y = cell / width;
            var dy = (x & 1) == 0 ? EvenY : OddY;
            for (int j = 0; j < 6; j++)
            {
                int nx = x + DeltaX[j], ny = y + dy[j];
                int neighbor = nx < 0 || ny < 0 || nx >= width || ny >= height ? -1 : At(ny * width + nx);
                if (neighbor == anchor) continue;
                bool sameOwner = neighbor >= 0 && owners.GetValueOrDefault(neighbor, -1) == owner;
                var edge = sameOwner ? province : border;
                g.DrawLine(anchor == selected ? selection : edge, hex[j], hex[(j + 1) % 6]);
            }
            if (cell == anchor) g.FillEllipse(Brushes.White, hex[4].X, hex[4].Y + 2, 5, 5);
            if (labels.Contains(cell)) g.FillRectangle(Brushes.Gold, hex[5].X - 4, hex[5].Y + 2, 5, 5);
        }
    }
}
