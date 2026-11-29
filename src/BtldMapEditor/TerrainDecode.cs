/*
 * TerrainDecode.cs
 *
 * 贴图绘制用的几何，不是关卡文档：
 *   TerrainSlot     一格上的地表/装饰（id、变种、像素偏移）
 *   TerrainCell     画布格：气候 T、海、海岸、A1/A2/A3
 *   DecodedTerrainMap  FrontTerrain.FromCells 的输出，给 TerrainSpriteRenderer
 *
 * 偶数列和奇数列各用一套邻居偏移。CellCenter 使用 ColW=69、RowH=80，高清贴图坐标再乘 Scale=2。
 * CellIsSnow：气候 T==3 或建筑 extraFlag==2 时走雪地切片名。
 */
using BtlCore.Front;

namespace BtldMapEditor
{
    /// <summary>地块属性槽：对应 TileAttr 四个成员。</summary>
    public readonly struct TerrainSlot
    {
        public readonly int TerrainId;
        public readonly int Variant;
        public readonly int Dx;
        public readonly int Dy;

        public TerrainSlot(int terrainId, int variant, int dx, int dy)
        {
            TerrainId = terrainId;
            Variant = variant;
            Dx = dx;
            Dy = dy;
        }

        public bool IsEmpty => TerrainId == 0 || Variant == 0xFF;
    }

    public sealed class TerrainCell
    {
        public int Col;
        public int Row;
        public int Index;
        public int X;
        public int Y;
        public int T;
        public int V;
        public bool Sea;
        public bool CoastB;
        public bool Blocked;
        public bool Playable = true;
        public TerrainSlot? A1;
        public TerrainSlot? A2;
        public TerrainSlot? A3;

        public int CoastMask(IReadOnlyList<TerrainCell> cells, int width, int height)
        {
            int bits = 0;
            for (int d = 0; d < 6; d++)
            {
                int n = TerrainGeometry.NeighborIndex(width, height, Index, d);
                if (n < 0 || cells[n].Sea)
                    bits |= 1 << d;
            }
            return bits;
        }

        public bool IsCoast(IReadOnlyList<TerrainCell> cells, int width, int height)
        {
            if (!Sea) return false;
            for (int d = 0; d < 6; d++)
            {
                int n = TerrainGeometry.NeighborIndex(width, height, Index, d);
                if (n >= 0 && !cells[n].Sea)
                    return true;
            }
            return false;
        }

        public bool ClimateDiffers(IReadOnlyList<TerrainCell> cells, int width, int height)
        {
            for (int d = 0; d < 6; d++)
            {
                int n = TerrainGeometry.NeighborIndex(width, height, Index, d);
                if (n >= 0 && cells[n].T != T)
                    return true;
            }
            return false;
        }
    }

    public sealed class TerrainMapBuilding
    {
        public int Index;
        public int BuildingId;
        public int Variant;
        public int Val1;
        public int Val2;
        public int Dx;
        public int Dy;
    }

    public sealed class TerrainMapFort
    {
        public int Index;
        public int FortId;
        public bool FaceLeft;
    }

    public sealed class DecodedTerrainMap
    {
        public int Width;
        public int Height;
        public int PlayableFlag;
        public List<TerrainCell> Cells = new List<TerrainCell>();
        public List<TerrainMapBuilding> Buildings = new List<TerrainMapBuilding>();
        public List<TerrainMapFort> Forts = new List<TerrainMapFort>();
    }

    /// <summary>保留桌面 API，坐标与跨平台渲染器使用同一套游戏几何。</summary>
    public static class TerrainGeometry
    {
        public const int ColW = BattleHexGrid.ColW, RowH = BattleHexGrid.RowH;
        public const int OriginX = BattleHexGrid.OriginX, OriginY = BattleHexGrid.OriginY;
        public const int OddRowShift = BattleHexGrid.OddRowShift, Scale = BattleHexGrid.Scale, Pad = BattleHexGrid.Pad;
        public static readonly int[] HexFill = BattleHexGrid.HexFill;
        public static readonly int[] HexVerts = BattleHexGrid.HexVerts;
        public static void CellCenter(int col, int row, out int x, out int y) => BattleHexGrid.CellCenter(col, row, out x, out y);
        public static int NeighborIndex(int width, int height, int index, int direction) => BattleHexGrid.NeighborIndex(width, height, index, direction);
        public static int CanvasWidth(int mapWidth) => BattleHexGrid.CanvasWidth(mapWidth);
        public static int CanvasHeight(int mapHeight) => BattleHexGrid.CanvasHeight(mapHeight);
    }

    public static class TerrainDecode
    {
        /// <summary>雪地切片：建筑 Val2==2 强制雪，否则看格子气候是否为 3。</summary>
        public static bool CellIsSnow(TerrainCell cell, int extraFlag = 0)
        {
            if (extraFlag == 2) return true;
            return cell != null && cell.T == 3;
        }
    }
}
