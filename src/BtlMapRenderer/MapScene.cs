using BtlCore.Front;
using SkiaSharp;

namespace BtlMapRenderer;

public readonly record struct TerrainFeature(byte Id, byte Variant, sbyte Dx, sbyte Dy);
public readonly record struct MapBuilding(ushort Id, byte Variant, byte ClimateOverride, sbyte Dx, sbyte Dy);
public enum UnitSide { Neutral, Ally, Enemy, Player }
public readonly record struct MapUnit(ushort Type, UnitSide Side);
public readonly record struct MapTile(ushort Terrain, TerrainFeature Main = default, TerrainFeature Decor = default,
    TerrainFeature Secondary = default, MapBuilding Building = default, byte Fort = 0, bool FacesRight = false, MapUnit Unit = default)
{
    public int Climate => Terrain & 7;
    public bool Sea => (Terrain & 0x200) != 0;
}

/// <summary>Row-major rendering projection. Edit through ReplaceTile on the same thread as Draw.</summary>
public sealed class MapScene
{
    private readonly MapTile[] tiles;
    private readonly List<int>?[] unitsByRow;
    internal event Action<int>? Changed;
    public int Width { get; }
    public int Height { get; }
    public int DefaultClimate { get; }

    public MapScene(int width, int height, ReadOnlySpan<MapTile> tiles, int defaultClimate = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if ((long)width * height != tiles.Length) throw new ArgumentException("Expected one tile per cell.", nameof(tiles));
        Width = width;
        Height = height;
        DefaultClimate = defaultClimate;
        this.tiles = tiles.ToArray();
        unitsByRow = new List<int>?[height];
        for (int i = 0; i < tiles.Length; i++)
            if (tiles[i].Unit.Type != 0) (unitsByRow[i / width] ??= new()).Add(i);
    }

    public MapTile this[int index] => tiles[index];

    public void ReplaceTile(int index, MapTile tile)
    {
        var old = tiles[index];
        if (old == tile) return;
        tiles[index] = tile;
        if ((old.Unit.Type == 0) != (tile.Unit.Type == 0))
        {
            var row = unitsByRow[index / Width] ??= new();
            int pos = row.BinarySearch(index);
            if (pos >= 0) row.RemoveAt(pos);
            else row.Insert(~pos, index);
        }
        // Unit overlays are live. Only gun forts use direction in cached terrain.
        if ((old with { Unit = tile.Unit, FacesRight = tile.Fort >= 3 ? old.FacesRight : tile.FacesRight }) != tile)
            Changed?.Invoke(index);
    }

    internal IEnumerable<int> VisibleUnits(SKRect world)
    {
        int first = Math.Max(0, (int)MathF.Floor(world.Top / MapGeometry.RowStep) - 2);
        int last = Math.Min(Height - 1, (int)MathF.Ceiling(world.Bottom / MapGeometry.RowStep) + 1);
        for (int row = first; row <= last; row++)
            if (unitsByRow[row] is { } indices)
                foreach (int i in indices)
                {
                    var p = Center(i);
                    if (p.X + MapGeometry.Radius >= world.Left && p.X - MapGeometry.Radius <= world.Right)
                        yield return i;
                }
    }

    public SKPoint Center(int index)
    {
        if ((uint)index >= tiles.Length) throw new ArgumentOutOfRangeException(nameof(index));
        BattleHexGrid.CellCenter(index % Width, index / Width, out int x, out int y);
        return new(x * BattleHexGrid.Scale, y * BattleHexGrid.Scale);
    }

    /// <summary>World units are HD atlas pixels. Shared edges resolve to the first column, then row.</summary>
    public int HitTest(SKPoint world)
    {
        if (!float.IsFinite(world.X) || !float.IsFinite(world.Y)) return -1;
        int guess = (int)MathF.Floor(world.X / MapGeometry.ColumnStep);
        for (int col = Math.Max(0, guess - 1); col <= Math.Min(Width - 1, guess + 1); col++)
        {
            int rowGuess = (int)MathF.Floor((world.Y - (col & 1) * MapGeometry.HalfHeight) / MapGeometry.RowStep);
            for (int row = Math.Max(0, rowGuess - 1); row <= Math.Min(Height - 1, rowGuess + 1); row++)
            {
                int index = row * Width + col;
                var center = Center(index);
                float dx = Math.Abs(world.X - center.X), dy = Math.Abs(world.Y - center.Y);
                if (dy <= MapGeometry.HalfHeight && dx <= MapGeometry.Radius * (1 - dy / (2 * MapGeometry.HalfHeight)))
                    return index;
            }
        }
        return -1;
    }

    public static MapScene FromDocument(BtlFrontDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var map = Child<BtlTable>(doc.Root, 1);
        var size = Child<BtlStruct>(map, 0);
        int width = Member(size, 0), height = Member(size, 1);
        if (width <= 0 || height <= 0 || (long)width * height > int.MaxValue)
            throw new InvalidDataException("Invalid battle map dimensions.");
        var tiles = TerrainEdits.Project(doc).Select(cell => new MapTile(cell.Terrain,
            Feature(cell.Main), Feature(cell.Decor), Feature(cell.Secondary))).ToArray();

        var camps = new Dictionary<int, int>();
        int player = -1, playerCamp = -1;
        if (Child<BtlVector>(Child<BtlTable>(doc.Root, 4), 0) is { } factions)
            foreach (var faction in factions.V.OfType<BtlTable>())
                if (Child<BtlStruct>(faction, 0) is { } info)
                {
                    int id = Member(info, 0), camp = Member(info, 2);
                    camps[id] = camp;
                    if (player < 0 && Member(info, 3) == 0) { player = id; playerCamp = camp; }
                }
        var units = UnitEdits.Project(doc, tiles.Length);
        for (int i = 0; i < units.Count; i++)
        {
            if (Child<BtlStruct>(units[i], 0) is not { } info) continue;
            int faction = Member(info, 1), camp = camps.GetValueOrDefault(faction);
            var side = faction == 0 || camp == 0 ? UnitSide.Neutral : faction == player ? UnitSide.Player :
                camp == playerCamp ? UnitSide.Ally : UnitSide.Enemy;
            // Legacy UnitInfo packs formation and direction into two u16 fields.
            int facing = info.V.Count == 12 ? Member(info, 6) : Member(info, 5);
            tiles[i] = tiles[i] with { FacesRight = (byte)facing != 0, Unit = new((ushort)Member(info, 3), side) };
        }
        var events = Child<BtlVector>(Child<BtlTable>(doc.Root, 5), 0);
        if (events != null)
            foreach (var item in events.V.OfType<BtlTable>())
            {
                int index = Scalar(item, 0);
                if ((uint)index >= tiles.Length) continue;
                if (Child<BtlStruct>(Child<BtlTable>(item, 3), 0) is { } data)
                    tiles[index] = tiles[index] with { Building = new((ushort)Member(data, 1), (byte)Member(data, 3),
                        (byte)Member(data, 2), (sbyte)Member(data, 4), (sbyte)Member(data, 5)) };
                if (Child<BtlTable>(item, 4) is { } fort)
                    tiles[index] = tiles[index] with { Fort = (byte)Scalar(fort, 0) };
            }
        return new(width, height, tiles, Scalar(map, 1));
    }

    private static T? Child<T>(BtlTable? table, int id) where T : BtlNode => table?.F.GetValueOrDefault(id) as T;
    private static int Number(object? value) => Convert.ToInt32(value is BtlScalar scalar ? scalar.V : value);
    private static int Scalar(BtlTable? table, int id) => Number(Child<BtlScalar>(table, id));
    private static int Member(BtlStruct? data, int i) => data != null && i < data.V.Count ? Number(data.V[i]) : 0;
    private static TerrainFeature Feature(BtlStruct? data) => new((byte)Member(data, 0), (byte)Member(data, 1),
        (sbyte)Member(data, 2), (sbyte)Member(data, 3));
}
