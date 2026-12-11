using System.Numerics;
using System.Text.Json.Nodes;
using BtlCore.Fb;
using BtlCore.Front;
using BtlCore.Scripting;

namespace BtldMapEditor.Front;

[Flags]
public enum CellParts
{
    None = 0, Climate = 1, Decor = 2, Main = 4, Secondary = 8, Flags = 16,
    Units = 32, Buildings = 64, Forts = 128, State = 256, Points = 512, Province = 1024, Queues = 2048,
    Sea = 4096, Terrain = Climate | Sea | Decor | Main | Secondary | Flags,
    All = Terrain | Units | Buildings | Forts | State | Points | Province | Queues
}

/// <summary>独立的一格工作文档，坐标统一为 0。只携带该格拥有的记录，不遍历指向其他格的引用。</summary>
public sealed class CellSample
{
    const CellParts EventParts = CellParts.Buildings | CellParts.Forts | CellParts.State;
    const int DefaultTerrainWord = 9001;
    const int ClimateBits = 0x00ff, SeaBit = 0x0200, LayerBits = 0x1c00;
    static readonly (CellParts Part, int Bit)[] Layers =
        [(CellParts.Decor, 0x400), (CellParts.Main, 0x800), (CellParts.Secondary, 0x1000)];
    static readonly (int Table, int Field, CellParts Part)[] PointTables =
        [(3, 1, CellParts.Points), (8, 0, CellParts.Queues), (8, 5, CellParts.Queues)];

    public BtlFrontDocument Data { get; }
    public int? SourceCell { get; private set; }
    public CellSample(BtlFrontDocument data) => Data = data;

    // 剪贴板对外保留来源格号。调色板的单格文档和粘贴入口使用坐标 0。
    public CellSample WithRecordLocations(int cell)
    {
        var copy = BtlFrontJson.CloneDocument(Data);
        foreach (var unit in FrontNav.TableItems(FrontNav.Agents(copy)))
            SetUnitCell(FrontNav.ChildStruct(unit, 0), cell);
        foreach (var row in FrontNav.TableItems(FrontNav.Events(copy))) SetCell(row, cell, "u16");
        string indexType = WideCellBtl.IsEnabled(copy) ? "i32" : "i16";
        foreach (var (table, field, _) in PointTables)
            foreach (var row in FrontNav.TableItems(Vec(copy, table, field))) SetCell(row, cell, indexType);
        var exits = Vec(copy, 5, 1);
        for (int i = 0; i < (exits?.V.Count ?? 0); i++)
            FrontEdit.SetAt(exits, i, IndexValue(FrontNav.ToI64(exits.V[i]) < 0 ? ~cell : cell, indexType));
        var labels = Vec(copy, 5, 3);
        for (int i = 0; i < (labels?.V.Count ?? 0); i++) FrontEdit.SetAt(labels, i, IndexValue(cell, labels.Elem));
        return new CellSample(copy);
    }

    public string Readable(CellParts parts)
    {
        var named = JsonNode.Parse(StageJson.ToNamed(Data)).AsObject();
        var schema = Data.Context.Schema;
        string map = schema.FieldNameOrId(schema.RootType, 1);
        if ((parts & CellParts.Terrain) == 0) named.Remove(map);
        else if (named[map] is JsonObject terrain) terrain.Remove(schema.FieldNameOrId("MapTerrain", 0));
        return named.ToJsonString(BtlFrontJson.JsonOptions);
    }

    public bool HasContent(CellParts part) => part switch
    {
        CellParts.Sea => (TerrainSlot(Data, 0).Word & SeaBit) != 0,
        CellParts.Decor => (TerrainSlot(Data, 0).Word & 0x400) != 0,
        CellParts.Main => (TerrainSlot(Data, 0).Word & 0x800) != 0,
        CellParts.Secondary => (TerrainSlot(Data, 0).Word & 0x1000) != 0,
        CellParts.Units => FrontNav.Agents(Data)?.V.Count > 0,
        CellParts.Buildings or CellParts.Forts or CellParts.State =>
            Rows(FrontNav.Events(Data), 0).Any(r => r.F.Keys.Any(id => EventPart(id) == part)),
        CellParts.Points => Vec(Data, 5, 1)?.V.Count > 0 || Vec(Data, 3, 1)?.V.Count > 0,
        CellParts.Province => new StrategicMap(Data).At(0) >= 0 || Vec(Data, 5, 3)?.V.Count > 0,
        CellParts.Queues => Vec(Data, 8, 0)?.V.Count > 0 || Vec(Data, 8, 5)?.V.Count > 0,
        _ => true
    };

    public static CellParts PartForLayer(PaletteTarget target) => target switch
    {
        PaletteTarget.Climate => CellParts.Climate, PaletteTarget.Decor => CellParts.Decor,
        PaletteTarget.Secondary => CellParts.Secondary, _ => CellParts.Main
    };

    // 地质素材页同时提供地质、开阔海和「清除海洋」。
    public static CellParts PartForMaterial(PaletteTarget layer, PaletteItem item) =>
        layer == PaletteTarget.Climate && (item == null || item.Sea == true) ? CellParts.Sea : PartForLayer(layer);

    public void SetMaterial(PaletteTarget layer, PaletteItem item)
    {
        var material = Empty(Data.Context);
        var part = PartForMaterial(layer, item);
        int word = 0;
        if (part == CellParts.Sea)
            word = item?.Sea == true ? SeaBit : 0;
        else if (part == CellParts.Climate)
            word = ((item.T ?? TerrainSlot(Data, 0).Word) & 7) | ((item.Variant & 31) << 3);
        else if (item != null)
        {
            word = layer switch { PaletteTarget.Main => 0x800, PaletteTarget.Secondary => 0x1000, _ => 0x400 };
            Ensure(material.Data, 1, 3, "struct").V.Add(FrontNav.NewAttr(checked((byte)(item.TerrainId ?? 0)),
                checked((byte)item.Variant), checked((sbyte)item.Dx), checked((sbyte)item.Dy)));
        }
        FrontEdit.SetAt(FrontNav.Tiles(material.Data), 0, (ushort)word);
        material.Apply(Data, 0, part);
    }

    public void SetProvince(int anchor, bool label)
    {
        Data.Editing.Execute(() =>
        {
            var state = FrontEdit.EnsureTable(Data.Root, 5);
            var map = new StrategicMap(Data);
            FrontEdit.Fill(FrontEdit.EnsureVec(state, 2, map.IndexType), [map.IndexValue(anchor)]);
            FrontEdit.Fill(FrontEdit.EnsureVec(state, 3, map.IndexType), label ? [map.IndexValue(0)] : []);
        });
    }

    public static CellSample Empty(SchemaContext context)
    {
        var data = new BtlFrontDocument { Context = context, Root = BtlFrontJson.NewTable() };
        var map = FrontEdit.EnsureTable(data.Root, 1);
        FrontEdit.SetField(map, 0, FrontEdit.StructFromFbs(context, "Size", 1, 1, 0, 0, 1, 1));
        // 空白素材样本从无水开始。读取地图上缺少的格子时仍使用游戏的默认地形值。
        FrontEdit.EnsureVec(map, 2, "u16").V.Add((ushort)(DefaultTerrainWord & ~SeaBit));
        return new CellSample(data);
    }

    public static CellSample Capture(BtlFrontDocument source, int cell, CellParts parts = CellParts.All)
    {
        CheckCell(source, cell);
        var sample = Empty(source.Context);
        sample.SourceCell = cell;
        Transfer(source, cell, sample.Data, 0, parts, capture: true);
        return sample;
    }

    public void Apply(BtlFrontDocument target, int cell, CellParts parts)
    {
        CheckCell(target, cell);
        if (parts == CellParts.None) return;
        target.Editing.Execute(() => Transfer(Data, 0, target, cell, parts, capture: false));
    }

    static void CheckCell(BtlFrontDocument doc, int cell)
    {
        if (cell < 0 || cell >= (long)FrontNav.MapWidth(doc) * FrontNav.MapHeight(doc))
            throw new FrontEditException("请先在地图上选择有效格子。");
    }

    static BtlVector Vec(BtlFrontDocument doc, int table, int field) =>
        FrontNav.ChildVec(FrontNav.Child(doc.Root, table), field);
    static BtlVector Ensure(BtlFrontDocument doc, int table, int field, string type) =>
        FrontEdit.EnsureVec(FrontEdit.EnsureTable(doc.Root, table), field, type);

    static void Transfer(BtlFrontDocument src, int from, BtlFrontDocument dst, int to, CellParts mask, bool capture)
    {
        if ((mask & CellParts.Terrain) != 0) CopyTerrain(src, from, dst, to, mask);
        if (mask.HasFlag(CellParts.Units)) CopyUnits(src, from, dst, to, capture);
        if ((mask & EventParts) != 0) CopyEvents(src, from, dst, to, mask & EventParts);
        string indexType = WideCellBtl.IsEnabled(dst) ? "i32" : "i16";
        foreach (var (table, field, part) in PointTables)
        {
            if (!mask.HasFlag(part)) continue;
            var rows = Rows(Vec(src, table, field), from).Select(row => AtCell(row, to, indexType)).ToList();
            Replace(dst, table, field, "table", item => TableAt(item, to), rows);
        }
        if (mask.HasFlag(CellParts.Points))
        {
            var exits = Values(Vec(src, 5, 1)).Where(v => ExitCell(v) == from)
                .Select(v => IndexValue(FrontNav.ToI64(v) < 0 ? ~to : to, indexType)).ToList();
            Replace(dst, 5, 1, indexType, v => ExitCell(v) == to, exits);
        }
        if (mask.HasFlag(CellParts.Province)) CopyProvince(src, from, dst, to, capture);
    }

    static IEnumerable<object> Values(BtlVector v) => v?.V.AsEnumerable() ?? Enumerable.Empty<object>();
    static int ExitCell(object value) { int n = (int)FrontNav.ToI64(value); return n < 0 ? ~n : n; }
    static bool TableAt(object value, int cell) => value is BtlTable row && FrontNav.ScalarI64(row, 0) == cell;
    static IEnumerable<BtlTable> Rows(BtlVector list, int cell) => Values(list).Where(v => TableAt(v, cell)).Cast<BtlTable>();
    static BtlTable AtCell(BtlTable source, int cell, string defaultType)
    {
        var copy = FrontEdit.CloneTable(source);
        SetCell(copy, cell, defaultType);
        return copy;
    }

    static object IndexValue(int cell, string type) => type switch
    {
        "i32" => (object)cell,
        "u16" => checked((ushort)cell),
        _ => checked((short)cell)
    };

    static void SetCell(BtlTable row, int cell, string type)
    {
        if (cell == 0 && !row.F.ContainsKey(0)) return;
        FrontEdit.SetScalar(row, 0, type, IndexValue(cell, type));
    }

    static void SetUnitCell(BtlStruct info, int cell)
    {
        if (info == null || cell < 0 || cell >= ushort.MaxValue) throw new FrontEditException("部队位置超出可部署范围。");
        object position = info.Layout.FirstOrDefault() == "i16" ? (object)checked((short)cell) : checked((ushort)cell);
        FrontEdit.SetMember(info, 0, position);
    }

    // 保持文件中其他记录的相对顺序。新增的同格记录紧随原来的最后一条。
    static void Replace<T>(BtlFrontDocument doc, int table, int field, string type, Predicate<object> matches, List<T> incoming)
    {
        var vector = Vec(doc, table, field);
        if (vector == null && incoming.Count == 0) return;
        vector ??= Ensure(doc, table, field, type);
        int used = 0, insertion = vector.V.Count;
        for (int i = 0; i < vector.V.Count; i++)
        {
            if (!matches(vector.V[i])) continue;
            if (used < incoming.Count) { FrontEdit.SetAt(vector, i, incoming[used++]); insertion = i + 1; }
            else FrontEdit.RemoveAt(vector, i--);
        }
        while (used < incoming.Count) FrontEdit.Insert(vector, insertion++, incoming[used++]);
    }

    static void CopyUnits(BtlFrontDocument src, int from, BtlFrontDocument dst, int to, bool capture)
    {
        bool Matches(object value, int index) => value is BtlTable row && FrontNav.DeployedCell(row) == index;
        var units = Values(FrontNav.Agents(src)).Where(v => Matches(v, from))
            .Cast<BtlTable>().Select(FrontEdit.CloneTable).ToList();
        var existing = Values(FrontNav.Agents(dst)).OfType<BtlTable>().ToList();
        int next = 1;
        if (!capture && units.Count > 0)
        {
            next = Math.Max(existing.Select(u => (int)FrontNav.AgentU16(u, 2)).DefaultIfEmpty().Max() + 1,
                (int)FrontNav.ScalarI64(FrontNav.Ai(dst), 2, 1));
            if ((long)next + units.Count > ushort.MaxValue) throw new FrontEditException("没有足够的空闲部队 UID。");
        }
        var originalIds = units.Select(u => FrontNav.AgentU16N(u, 2)).ToArray();
        var newIds = new Dictionary<ushort, ushort>();
        for (int i = 0; i < units.Count; i++)
        {
            var info = FrontNav.ChildStruct(units[i], 0);
            if (info?.Layout.Count > 0 && WideCellBtl.IsEnabled(dst)) info.Layout[0] = "u16";
            SetUnitCell(info, to);
            if (capture) continue;
            ushort uid = (ushort)next++;
            FrontEdit.SetMember(info, 2, uid);
            if (originalIds[i] is ushort old && old != 0 && originalIds.Count(id => id == old) == 1) newIds[old] = uid;
        }
        if (!capture)
        {
            foreach (var unit in units)
            {
                var ai = FrontNav.Child(unit, 3);
                if (FrontNav.ScalarI64N(ai, 5) is long old && newIds.TryGetValue((ushort)old, out ushort replacement))
                    FrontEdit.SetScalar(ai, 5, "u16", replacement);
            }
            if (Vec(dst, 6, 3)?.V.Count > 0)
            {
                var strategy = new StrategicMap(dst);
                foreach (var unit in existing.Where(u => Matches(u, to)))
                    if (FrontNav.AgentU16N(unit, 2) is ushort id) strategy.RelinkUnit(id, -1);
            }
            if (units.Count > 0) FrontEdit.SetScalar(FrontEdit.EnsureTable(dst.Root, 6), 2, "u16", (ushort)next);
        }
        Replace(dst, 6, 0, "table", v => Matches(v, to), units);
    }

    static CellParts EventPart(int id) => id switch { 0 => CellParts.None, 3 => CellParts.Buildings, 4 => CellParts.Forts, _ => CellParts.State };
    static void CopyEvents(BtlFrontDocument src, int from, BtlFrontDocument dst, int to, CellParts parts)
    {
        var incoming = Rows(FrontNav.Events(src), from).Select(r => AtCell(r, to, "u16")).ToList();
        if (parts == EventParts)
        {
            Replace(dst, 5, 0, "table", v => TableAt(v, to), incoming);
            return;
        }
        bool Owned(int id) => (EventPart(id) & parts) != 0;
        foreach (var row in incoming)
            foreach (int id in row.F.Keys.Where(id => id != 0 && !Owned(id)).ToArray()) FrontEdit.SetField(row, id, null);
        incoming.RemoveAll(r => !r.F.Keys.Any(Owned));
        var vector = FrontNav.Events(dst);
        if (vector == null && incoming.Count == 0) return;
        vector ??= Ensure(dst, 5, 0, "table");
        var local = Rows(vector, to).ToArray();
        int extra = incoming.Count - local.Count(r => r.F.Keys.Any(Owned));
        var vacant = local.Where(r => !r.F.Keys.Any(Owned)).Take(Math.Max(0, extra)).ToHashSet();
        int used = 0, insertion = vector.V.Count;
        for (int i = 0; i < vector.V.Count; i++)
        {
            if (!TableAt(vector.V[i], to)) continue;
            var row = (BtlTable)vector.V[i];
            insertion = i + 1;
            if (!row.F.Keys.Any(Owned) && !vacant.Contains(row)) continue;
            foreach (int id in row.F.Keys.Where(Owned).ToArray()) FrontEdit.SetField(row, id, null);
            if (used < incoming.Count)
                foreach (var (id, value) in incoming[used++].F.Where(p => Owned(p.Key))) FrontEdit.SetField(row, id, value);
            if (!row.F.Keys.Any(id => id != 0)) { FrontEdit.RemoveAt(vector, i--); insertion--; }
        }
        while (used < incoming.Count) FrontEdit.Insert(vector, insertion++, incoming[used++]);
    }

    static void CopyProvince(BtlFrontDocument src, int from, BtlFrontDocument dst, int to, bool capture)
    {
        var strategy = new StrategicMap(dst);
        var territory = Vec(src, 5, 2);
        int anchor = from < (territory?.V.Count ?? 0) ? Convert.ToInt32(territory.V[from]) : -1;
        var labels = Values(Vec(src, 5, 3)).Where(v => FrontNav.ToI64(v) == from)
            .Select(_ => strategy.IndexValue(to)).ToList();
        if (capture)
        {
            if (territory != null) Ensure(dst, 5, 2, strategy.IndexType).V.Add(strategy.IndexValue(anchor));
        }
        else
        {
            if (!strategy.Enabled)
            {
                if (anchor >= 0 || labels.Count > 0) throw new FrontEditException("这张地图尚未启用省份。");
                if (Vec(dst, 5, 2) == null && Vec(dst, 5, 3) == null) return;
            }
            if (anchor >= 0 && !Rows(Vec(dst, 5, 6), anchor).Any()) throw new FrontEditException($"目标地图没有锚点为 {anchor} 的省份。");
            if (labels.Count > 0 && anchor < 0) throw new FrontEditException("样本的集团军名牌需要所属省份。");
            var grid = Vec(dst, 5, 2);
            if (grid != null && to < grid.V.Count) FrontEdit.SetAt(grid, to, strategy.IndexValue(anchor));
            else if (anchor >= 0) throw new FrontEditException("目标地图缺少此格的省份归属记录。");
        }
        Replace(dst, 5, 3, strategy.IndexType, v => FrontNav.ToI64(v) == to, labels);
    }

    static (int Word, int Offset) TerrainSlot(BtlFrontDocument doc, int index)
    {
        var tiles = FrontNav.Tiles(doc);
        int count = tiles?.V.Count ?? 0, offset = 0;
        for (int i = 0; i < Math.Min(index, count); i++)
            offset += BitOperations.PopCount((uint)FrontNav.ToI64(tiles.V[i]) & LayerBits);
        return (index < count ? (ushort)FrontNav.ToI64(tiles.V[index]) : DefaultTerrainWord, offset);
    }

    static void CopyTerrain(BtlFrontDocument src, int from, BtlFrontDocument dst, int to, CellParts parts)
    {
        var (sourceWord, sourceOffset) = TerrainSlot(src, from);
        var (targetWord, targetOffset) = TerrainSlot(dst, to);
        int bits = 0;
        if (parts.HasFlag(CellParts.Climate)) bits |= ClimateBits;
        if (parts.HasFlag(CellParts.Sea)) bits |= SeaBit;
        if (parts.HasFlag(CellParts.Flags)) bits |= 0xffff & ~(ClimateBits | SeaBit | LayerBits);
        var sourceAttrs = FrontNav.Attrs(src);
        var targetAttrs = FrontNav.Attrs(dst);
        foreach (var (part, bit) in Layers)
        {
            bool hasSource = (sourceWord & bit) != 0, hasTarget = (targetWord & bit) != 0;
            if (parts.HasFlag(part))
            {
                bits |= bit;
                if (hasSource)
                {
                    var attr = sourceOffset < (sourceAttrs?.V.Count ?? 0) ? sourceAttrs.V[sourceOffset] as BtlStruct : null;
                    var copy = FrontEdit.CloneStruct(attr) ?? FrontNav.NewAttr(0, 0, 0, 0);
                    targetAttrs ??= Ensure(dst, 1, 3, "struct");
                    if (targetAttrs.StructLayout.Count == 0 && sourceAttrs?.StructLayout.Count > 0)
                        targetAttrs.StructLayout.AddRange(sourceAttrs.StructLayout);
                    while (targetAttrs.V.Count < targetOffset) targetAttrs.V.Add(FrontNav.NewAttr(0, 0, 0, 0));
                    if (hasTarget && targetOffset < targetAttrs.V.Count) FrontEdit.SetAt(targetAttrs, targetOffset, copy);
                    else FrontEdit.Insert(targetAttrs, targetOffset, copy);
                }
                else if (hasTarget && targetOffset < (targetAttrs?.V.Count ?? 0)) FrontEdit.RemoveAt(targetAttrs, targetOffset);
                if (hasSource) targetOffset++;
            }
            else if (hasTarget) targetOffset++;
            if (hasSource) sourceOffset++;
        }
        int word = (targetWord & ~bits) | (sourceWord & bits);
        if (word == targetWord) return;
        var tiles = Ensure(dst, 1, 2, "u16");
        while (tiles.V.Count <= to) tiles.V.Add((ushort)DefaultTerrainWord);
        FrontEdit.SetAt(tiles, to, (ushort)word);
    }
}
