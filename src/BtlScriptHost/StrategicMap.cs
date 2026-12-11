using BtlCore.Front;
using BtlCore.Fb;

namespace BtlCore.Scripting;

/// <summary>集团军 BTL 的省份、领土、名牌与驻军共用格号。调用方在文档事务中修改。</summary>
public sealed partial class StrategicMap(BtlFrontDocument doc)
{
    BtlVector Vector(string path) => NsPath.NodeAt(doc, path) as BtlVector;
    int Number(string path) => Convert.ToInt32(NsPath.Get(doc, path));
    int Width => Number("/1/0.0");
    int Height => Number("/1/0.1");
    bool WideIndices => doc.Context.WideProvinceIndices || WideCellBtl.IsEnabled(doc);
    public string IndexType => WideIndices ? "i32" : "i16";
    public object IndexValue(int cell) => WideIndices ? (object)cell : checked((short)cell);
    public bool Enabled => Convert.ToBoolean(NsPath.Get(doc, "/5/5"));
    public BtlVector Territory => Vector("/5/2");
    static int Key(BtlTable row, int slot = 0) => row.F.TryGetValue(slot, out var node)
        ? Convert.ToInt32(((BtlScalar)node).V) : 0;
    IEnumerable<BtlTable> Rows(string path) => Vector(path)?.V.Cast<BtlTable>() ?? Enumerable.Empty<BtlTable>();
    BtlTable Unique(string path, int key)
    {
        BtlTable match = null;
        foreach (var row in Rows(path).Where(r => Key(r) == key))
        {
            if (match != null) throw new FrontEditException($"锚点 {key} 在 {path} 中重复，请先修正记录。");
            match = row;
        }
        return match;
    }
    void CheckCell(int cell, bool signed)
    {
        if (cell < 0 || cell >= (long)Width * Height ||
            (signed && !WideIndices && cell > short.MaxValue))
            throw new FrontEditException($"格号 {cell} 超出地图或字段可保存的范围。");
    }
    BtlVector EnsureVector(string path, string type)
    {
        NsPath.Ensure(doc, path, type, null);
        return Vector(path);
    }
    public void Enable(bool on)
    {
        if (on)
        {
            int total = Width * Height;
            if (total <= 0) throw new FrontEditException("需要有效地图尺寸。");
            var grid = EnsureVector("/5/2", IndexType);
            if (grid.V.Count == 0) grid.V.AddRange(Enumerable.Repeat(IndexValue(-1), total));
            if (grid.V.Count != total) throw new FrontEditException("已有省份划分的长度与地图尺寸不符。");
            EnsureVector("/5/3", IndexType);
            EnsureVector("/5/6", "table");
            EnsureVector("/6/3", "table");
        }
        if (Enabled != on) NsPath.Set(doc, "/5/5", "bool", on);
    }
    void RequireEnabled()
    {
        if (!Enabled) throw new FrontEditException("请先启用集团军战略区域。");
        if (Territory?.V.Count != Width * Height) throw new FrontEditException("省份划分的长度与地图尺寸不符。");
    }
    public int At(int cell) => cell >= 0 && cell < (Territory?.V.Count ?? 0)
        ? Convert.ToInt32(Territory.V[cell]) : -1;
    public BtlTable Province(int anchor) => anchor < 0 ? null : Unique("/5/6", anchor);

    public void EditProvince(int anchor, ushort? owner = null, bool? active = null, byte? spy = null, byte? misdirection = null)
    {
        RequireEnabled();
        var row = Province(anchor) ?? throw new FrontEditException($"省份 {anchor} 尚未登记。");
        if (owner.HasValue && owner != Key(row, 1))
        {
            if (owner != 0 && !Rows("/4/0").Any(f => f.F.GetValueOrDefault(0) is BtlStruct info &&
                info.V.Count > 0 && Convert.ToInt32(info.V[0]) == owner))
                throw new FrontEditException($"本关没有势力槽 {owner}。");
            FrontEdit.SetScalar(row, 1, "u16", owner.Value);
        }
        bool wasActive = !row.F.ContainsKey(2) || Key(row, 2) != 0;
        if (active.HasValue && active != wasActive) FrontEdit.SetScalar(row, 2, "bool", active.Value);
        if (spy.HasValue && spy != Key(row, 3)) FrontEdit.SetScalar(row, 3, "u8", spy.Value);
        if (misdirection.HasValue && misdirection != Key(row, 4)) FrontEdit.SetScalar(row, 4, "u8", misdirection.Value);
    }
    void CheckAnchor(int anchor)
    {
        CheckCell(anchor, true);
        if (Unique("/5/6", anchor) == null) throw new FrontEditException($"省份锚点 {anchor} 尚未登记。");
    }
    public void Assign(IEnumerable<int> cells, int anchor)
    {
        RequireEnabled();
        if (anchor != -1) CheckAnchor(anchor);
        var grid = Territory;
        var pending = cells.ToHashSet();
        object key = IndexValue(anchor);
        foreach (int cell in pending)
        {
            if (cell < 0 || cell >= grid.V.Count) throw new FrontEditException($"格号 {cell} 超出地图。");
            FrontEdit.SetAt(grid, cell, key);
        }
        if (anchor == -1) Vector("/5/3")?.V.RemoveAll(v => pending.Contains(Convert.ToInt32(v)));
    }
    public bool HasLabel(int cell) => Vector("/5/3")?.V.Any(v => Convert.ToInt32(v) == cell) == true;
    public void SetLabel(int cell, bool on)
    {
        RequireEnabled();
        CheckCell(cell, true);
        if (on && At(cell) < 0) throw new FrontEditException("名牌格需要先划入一个省份。");
        if (on == HasLabel(cell)) return;
        var labels = EnsureVector("/5/3", IndexType);
        if (on) labels.V.Add(IndexValue(cell));
        else labels.V.RemoveAll(v => Convert.ToInt32(v) == cell);
    }
    public void Add(int anchor)
    {
        RequireEnabled();
        CheckCell(anchor, true);
        if (Unique("/5/6", anchor) != null) throw new FrontEditException($"格 {anchor} 已经是省份锚点。");
        EnsureVector("/5/6", "table").V.Add(AnchorRecord(anchor));
        if (Unique("/6/3", anchor) == null)
            EnsureVector("/6/3", "table").V.Add(AnchorRecord(anchor, garrison: true));
        FrontEdit.SetAt(Territory, anchor, IndexValue(anchor));
    }

    BtlTable AnchorRecord(int anchor, bool garrison = false)
    {
        var row = BtlFrontJson.NewTable();
        FrontEdit.SetScalar(row, 0, IndexType, IndexValue(anchor));
        if (garrison) FrontEdit.EnsureVec(row, 1, "u16");
        return row;
    }

    /// <summary>从一整张按颜色分组的底图初始化空白省份划分。每个省的锚点必须是该省的一个地块。</summary>
    public void InitializePartition(IReadOnlyDictionary<int, int[]> partition)
    {
        RequireEnabled();
        var grid = Territory;
        var provinces = Vector("/5/6");
        var garrisons = Vector("/6/3");
        if (provinces.V.Count != 0 || garrisons.V.Count != 0 || grid.V.Any(v => Convert.ToInt32(v) != -1))
            throw new FrontEditException("只能在空白省份划分上导入完整地图。");
        var assigned = new System.Collections.BitArray(grid.V.Count);
        foreach (var (anchor, cells) in partition)
        {
            CheckCell(anchor, true);
            if (!cells.Contains(anchor)) throw new FrontEditException($"锚点 {anchor} 不在本省内。");
            foreach (int cell in cells)
            {
                if ((uint)cell >= assigned.Length || assigned[cell])
                    throw new FrontEditException($"省份划分包含越界或重复的格号 {cell}。");
                assigned[cell] = true;
            }
        }
        foreach (var (anchor, cells) in partition)
        {
            provinces.V.Add(AnchorRecord(anchor));
            garrisons.V.Add(AnchorRecord(anchor, garrison: true));
            object key = IndexValue(anchor);
            foreach (int cell in cells) grid.V[cell] = key;
        }
    }
    public void ChangeAnchor(int old, int next)
    {
        RequireEnabled();
        CheckAnchor(old);
        if (next == old) return;
        CheckCell(next, true);
        if (Unique("/5/6", next) != null || Unique("/6/3", next) != null)
            throw new FrontEditException($"格 {next} 已被另一个省份或驻军使用。");
        var group = Unique("/6/3", old);
        var province = Unique("/5/6", old);
        var newKey = IndexValue(next);
        FrontEdit.SetScalar(province, 0, IndexType, newKey);
        if (group != null) FrontEdit.SetScalar(group, 0, IndexType, newKey);
        var grid = Territory.V;
        for (int i = 0; i < grid.Count; i++)
            if (Convert.ToInt32(grid[i]) == old) grid[i] = newKey;
        grid[next] = newKey;
    }
    public void Remove(int anchor)
    {
        RequireEnabled();
        CheckAnchor(anchor);
        var group = Unique("/6/3", anchor);
        Vector("/5/3")?.V.RemoveAll(v => At(Convert.ToInt32(v)) == anchor);
        var grid = Territory.V;
        for (int i = 0; i < grid.Count; i++)
            if (Convert.ToInt32(grid[i]) == anchor) grid[i] = IndexValue(-1);
        Vector("/5/6").V.Remove(Unique("/5/6", anchor));
        if (group != null) Vector("/6/3").V.Remove(group);
    }
    public void SetGarrison(int anchor, IEnumerable<int> members)
    {
        RequireEnabled();
        CheckAnchor(anchor);
        var group = Unique("/6/3", anchor);
        var ids = members.ToArray();
        if (ids.Distinct().Count() != ids.Length) throw new FrontEditException("驻军名单中有重复 UID。");
        var units = Rows("/6/0").Where(r => r.F.ContainsKey(0)).Select(r => (BtlStruct)r.F[0])
            .ToLookup(s => Convert.ToInt32(s.V[2]));
        var assigned = Rows("/6/3").Where(g => g != group && g.F.ContainsKey(1))
            .SelectMany(g => ((BtlVector)g.F[1]).V).Select(Convert.ToInt32).ToHashSet();
        foreach (int id in ids)
        {
            if (units[id].Count() != 1) throw new FrontEditException($"找不到唯一的部队 UID {id}。");
            if (assigned.Contains(id)) throw new FrontEditException($"UID {id} 已驻扎在另一省，请先移出原名单。");
        }
        if (group == null)
        {
            group = BtlFrontJson.NewTable();
            FrontEdit.SetScalar(group, 0, IndexType, IndexValue(anchor));
            EnsureVector("/6/3", "table").V.Add(group);
        }
        FrontEdit.Fill(FrontEdit.EnsureVec(group, 1, "u16"), ids.Select(id => (object)checked((ushort)id)).ToList());
    }
    public void RelinkUnit(int previous, int next)
    {
        foreach (var row in Rows("/6/3"))
        {
            if (!row.F.TryGetValue(1, out var value) || value is not BtlVector members) continue;
            for (int i = members.V.Count - 1; i >= 0; i--)
            {
                if (Convert.ToInt32(members.V[i]) != previous) continue;
                if (next < 0) FrontEdit.RemoveAt(members, i);
                else FrontEdit.SetAt(members, i, checked((ushort)next));
            }
        }
    }
    public void Resize(int oldWidth, int oldHeight, int left, int top, int width, int height)
    {
        var grid = Territory;
        if (grid == null && !Rows("/5/6").Any() && !Rows("/6/3").Any() && (Vector("/5/3")?.V.Count ?? 0) == 0) return;
        if (doc.Context.WideProvinceIndices)
        {
            ResizeDraft(oldWidth, oldHeight, left, top, width, height);
            return;
        }
        int Move(int cell)
        {
            if (cell < 0) return cell;
            if (cell >= oldWidth * oldHeight) throw new FrontEditException($"战略格号 {cell} 超出原地图。");
            int x = cell % oldWidth + left, y = cell / oldWidth + top;
            if (x < 0 || x >= width || y < 0 || y >= height ||
                y * width + x > (WideIndices ? WideCellBtl.MaxCellIndex : short.MaxValue))
                throw new FrontEditException($"扩图后无法保存战略锚点或名牌格 {cell}。");
            return y * width + x;
        }
        if (grid != null && grid.V.Count != 0)
        {
            if (grid.V.Count != oldWidth * oldHeight) throw new FrontEditException("原省份划分长度与地图尺寸不符。");
            var next = Enumerable.Repeat(IndexValue(-1), width * height).ToList();
            for (int i = 0; i < grid.V.Count; i++)
            {
                int x = i % oldWidth + left, y = i / oldWidth + top;
                if (x >= 0 && x < width && y >= 0 && y < height)
                    next[y * width + x] = IndexValue(Move(Convert.ToInt32(grid.V[i])));
            }
            FrontEdit.Fill(grid, next);
        }
        foreach (var row in Rows("/5/6").Concat(Rows("/6/3")))
        {
            int old = Key(row), mapped = Move(old);
            if (old != mapped) FrontEdit.SetScalar(row, 0, IndexType, IndexValue(mapped));
        }
        if (Vector("/5/3") is { } labels)
            for (int i = 0; i < labels.V.Count; i++) labels.V[i] = IndexValue(Move(Convert.ToInt32(labels.V[i])));
        if (doc.Editing.CurrentObserver is DeploymentEdit edit)
            edit.Remap(oldWidth, oldHeight, left, top, width, height);
    }
}
