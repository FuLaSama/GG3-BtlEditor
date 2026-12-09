namespace BtlCore.Front
{
    /// <summary>游戏六角格像素公式。数值来自客户端，不要随手改，否则贴图对不齐。</summary>
    public static class BattleHexGrid
    {
        public const int ColW = 69;
        public const int RowH = 80;
        public const int OriginX = 46;
        public const int OriginY = 40;
        /// <summary>奇数列相对偶数列的垂直偏移（未缩放）。</summary>
        public const int OddRowShift = 40;
        public const int Scale = 2;
        /// <summary>画布四周留白，避免贴图画到负坐标被裁掉。</summary>
        public const int Pad = 256;

        public static readonly int[] HexFill = { -23, 40, -46, 0, -23, -40, 23, -40, 46, 0, 23, 40 };
        public static readonly int[] HexVerts = { -23, 39, -45, 0, -23, -39, 23, -39, 45, 0, 23, 39 };

        static readonly int[] EvenDelta = { 0, -1, 1, -1, 1, 0, 0, 1, -1, 0, -1, -1 };
        static readonly int[] OddDelta = { 0, -1, 1, 0, 1, 1, 0, 1, -1, 1, -1, 0 };

        public static void CellCenter(int col, int row, out int x, out int y)
        {
            x = col * ColW + OriginX;
            y = row * RowH + OriginY + ((col & 1) != 0 ? OddRowShift : 0);
        }

        // Preserve relative cell centres when a crop or extension changes column parity.
        public static int ResizeRowShift(int oldColumn, int left) =>
            ((oldColumn & 1) + left % 2 - ((oldColumn + left) & 1)) / 2;

        public static int NearestToCentroid(IReadOnlyList<int> cells, int width)
        {
            double x = cells.Average(i => i % width), y = cells.Average(i => i / width);
            return cells.MinBy(i => Math.Pow(i % width - x, 2) + Math.Pow(i / width - y, 2));
        }

        public static int NeighborIndex(int width, int height, int index, int direction)
        {
            int col = index % width;
            int row = index / width;
            int[] delta = (col & 1) != 0 ? OddDelta : EvenDelta;
            int nc = col + delta[direction * 2];
            int nr = row + delta[direction * 2 + 1];
            if (nc < 0 || nr < 0 || nc >= width || nr >= height)
                return -1;
            return nr * width + nc;
        }

        public static int CanvasWidth(int mapWidth)
        {
            return Pad * 2 + ((mapWidth - 1) * ColW + OriginX + 45) * Scale;
        }

        public static int CanvasHeight(int mapHeight)
        {
            return Pad * 2 + ((mapHeight - 1) * RowH + OriginY + OddRowShift + 39) * Scale;
        }
    }

}
