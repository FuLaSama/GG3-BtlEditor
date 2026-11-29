using BtlCore.Front;
using BtldMapEditor.Front;

namespace BtldMapEditor;

public partial class EditorMapCanvas
{
    bool showProvinces;
    public bool ShowProvinces
    {
        get => showProvinces;
        set { if (showProvinces != value) { showProvinces = value; Invalidate(); } }
    }
    internal readonly HashSet<int> ProvinceStroke = new();
    internal int ProvinceInk;

    internal void ClearProvinceStroke()
    {
        ProvinceStroke.Clear();
        DropOverlayTiles();
    }

    sealed class ProvinceOverlay
    {
        readonly BtlVector grid;
        readonly Dictionary<int,int> owners = new();
        readonly Dictionary<int,Color> colors = new();
        readonly HashSet<int> labels;
        readonly EditorMapCanvas canvas;
        readonly int width, height;
        static readonly int[] DeltaX = { 1, 0, -1, -1, 0, 1 };
        static readonly int[] EvenY = { 0, 1, 0, -1, -1, -1 }, OddY = { 1, 1, 1, 0, -1, 0 };

        public ProvinceOverlay(EditorMapCanvas canvas)
        {
            this.canvas = canvas;
            var doc = canvas._doc;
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
        int At(int cell) => canvas.ProvinceStroke.Contains(cell) ? canvas.ProvinceInk :
            cell < (grid?.V.Count ?? 0) ? Convert.ToInt32(grid.V[cell]) : -1;

        public void Draw(Graphics g, int cell, PointF[] hex, Func<Color,SolidBrush> brush, Pen province, Pen border)
        {
            int anchor = At(cell);
            if (anchor < 0) return;
            int owner = owners.GetValueOrDefault(anchor, -1);
            g.FillPolygon(brush(colors.GetValueOrDefault(owner, Color.FromArgb(70, 125, 126, 120))), hex);
            int x = cell % width, y = cell / width;
            var dy = (x & 1) == 0 ? EvenY : OddY;
            for (int j = 0; j < 6; j++)
            {
                int nx = x + DeltaX[j], ny = y + dy[j];
                int neighbor = nx < 0 || ny < 0 || nx >= width || ny >= height ? -1 : At(ny * width + nx);
                if (neighbor != anchor)
                    g.DrawLine(neighbor >= 0 && owners.GetValueOrDefault(neighbor, -1) == owner ? province : border, hex[j], hex[(j + 1) % 6]);
            }
            if (cell == anchor) g.FillEllipse(Brushes.White, hex[4].X, hex[4].Y + 2, 5, 5);
            if (labels.Contains(cell)) g.FillRectangle(Brushes.Gold, hex[5].X - 4, hex[5].Y + 2, 5, 5);
        }
    }
}
