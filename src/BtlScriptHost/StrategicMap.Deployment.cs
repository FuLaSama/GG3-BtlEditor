using BtlCore.Front;

namespace BtlCore.Scripting;

public sealed partial class StrategicMap
{
    static int UnitId(BtlStruct info) => Convert.ToInt32(info.V[2]);
    static int UnitCell(BtlStruct info) => Convert.ToInt32(info.V[0]);
    static void SetDeploymentCell(BtlStruct info, int cell)
    {
        if (cell < 0 || cell >= ushort.MaxValue || info.Layout[0] == "i16" && cell > short.MaxValue)
            throw new FrontEditException($"格 {cell} 超出这支部队的位置字段可保存的范围。");
        object position = info.Layout[0] == "i16" ? (object)checked((short)cell) : checked((ushort)cell);
        FrontEdit.SetMember(info, 0, position);
    }
    IEnumerable<BtlStruct> UnitInfos() => Rows("/6/0").Select(row => row.F.GetValueOrDefault(0))
        .OfType<BtlStruct>().Where(info => info.V.Count > 2);
    static IEnumerable<int> MembersOf(BtlTable group) =>
        group?.F.GetValueOrDefault(1) is BtlVector members ? members.V.Select(Convert.ToInt32) : Enumerable.Empty<int>();
    public int[] GarrisonMembers(int anchor) => MembersOf(Unique("/6/3", anchor)).ToArray();
    public void MoveUnit(int uid, int from, int to)
    {
        RequireEnabled();
        CheckCell(to, false);
        var matches = UnitInfos().Where(info => UnitId(info) == uid).Take(2).ToArray();
        if (matches.Length != 1 || UnitCell(matches[0]) != from)
            throw new FrontEditException($"格 {from} 上找不到唯一的部队 UID {uid}。");
        SetDeploymentCell(matches[0], to);
    }

    public int[] DeploymentCells(int anchor)
    {
        CheckCell(anchor, true);
        int width = Width, height = Height;
        var cells = new List<int>(7) { anchor };
        for (int direction = 0; direction < 6; direction++)
        {
            int cell = BattleHexGrid.NeighborIndex(width, height, anchor, direction);
            if (cell >= 0) cells.Add(cell);
        }
        return cells.ToArray();
    }

    Dictionary<int, int> Membership()
    {
        var owners = new Dictionary<int, int>();
        foreach (var group in Rows("/6/3"))
            foreach (int uid in MembersOf(group))
                owners.TryAdd(uid, Key(group));
        return owners;
    }

    // 新开局或编辑驻军时才摆兵。读取旧图时，名单与原文件中的部署格分别显示。
    public void DeployGarrison(int anchor, IEnumerable<int> order)
    {
        RequireEnabled();
        CheckAnchor(anchor);
        int[] cells = DeploymentCells(anchor);
        var units = UnitInfos().ToLookup(UnitId);
        var occupants = UnitInfos().ToLookup(UnitCell);
        var owners = Membership();
        var ordered = order.ToList();
        var included = ordered.ToHashSet();
        foreach (int cell in cells)
            foreach (var unit in occupants[cell])
            {
                int uid = UnitId(unit);
                if (!owners.ContainsKey(uid) && included.Add(uid)) ordered.Add(uid);
            }
        if (ordered.Count > cells.Length)
            throw new FrontEditException($"省份 {anchor} 有 {cells.Length} 个可用部署格，无法驻扎 {ordered.Count} 支部队。");
        for (int i = 0; i < ordered.Count; i++)
            foreach (var occupant in occupants[cells[i]])
                if (owners.TryGetValue(UnitId(occupant), out int other) && other != anchor)
                    throw new FrontEditException($"部署格 {cells[i]} 已有省份 {other} 的驻军。");

        SetGarrison(anchor, ordered); // 同时校验 UID 唯一、存在，且只编入一省。
        for (int i = 0; i < ordered.Count; i++)
        {
            var info = units[ordered[i]].Single();
            if (UnitCell(info) == cells[i]) continue;
            SetDeploymentCell(info, cells[i]);
        }
    }

    int DeploymentProvince(int cell, int current, HashSet<int> anchors, int width, int height)
    {
        if ((uint)cell >= (long)width * height || cell == ushort.MaxValue) return -1;
        var candidates = new List<int>(2);
        if (anchors.Contains(cell)) candidates.Add(cell);
        for (int direction = 0; direction < 6; direction++)
        {
            int adjacent = BattleHexGrid.NeighborIndex(width, height, cell, direction);
            if (anchors.Contains(adjacent)) candidates.Add(adjacent);
        }
        if (candidates.Count == 1) return candidates[0];
        if (candidates.Contains(current)) return current;
        int local = At(cell);
        return candidates.Contains(local) ? local : -1;
    }

    public static IEditObserver ObserveUnitDeployment(BtlFrontDocument document)
    {
        var map = new StrategicMap(document);
        return map.Enabled ? new DeploymentEdit(map) : null;
    }

    // 保留真实部队记录的身份，区分原地换号（包括交换 UID）、移动和用新部队覆盖。
    sealed class DeploymentEdit(StrategicMap map) : IEditObserver
    {
        readonly Dictionary<BtlStruct, (int Id, int Cell)> original = map.UnitInfos()
            .ToDictionary(info => info, info => (UnitId(info), UnitCell(info)));
        readonly Dictionary<int, int> originalOwners = map.Membership();

        public void Remap(int oldWidth, int oldHeight, int left, int top, int width, int height)
        {
            int Project(int cell)
            {
                if (cell < 0 || cell >= oldWidth * oldHeight) return cell;
                int x = cell % oldWidth + left, y = cell / oldWidth + top;
                if (map.WideIndices) y += BattleHexGrid.ResizeRowShift(cell % oldWidth, left);
                return x >= 0 && x < width && y >= 0 && y < height ? y * width + x : -1;
            }
            foreach (var (info, pose) in original.ToArray())
            {
                int mapped = Project(pose.Cell);
                if (mapped < 0 && pose.Cell >= 0) original.Remove(info); // 裁掉的部队由扩图操作移出名单。
                else original[info] = (pose.Id, mapped);
            }
            foreach (int id in originalOwners.Keys.ToArray()) originalOwners[id] = Project(originalOwners[id]);
        }

        public void Reconcile()
        {
            if (!map.Enabled) return;
            var currentUnits = map.UnitInfos().ToArray();
            if (currentUnits.Length == original.Count &&
                currentUnits.All(u => original.TryGetValue(u, out var pose) && UnitCell(u) == pose.Cell)) return;
            var live = currentUnits.ToHashSet();
            var ids = live.Select(UnitId).ToHashSet();
            var oldById = original.Values.ToLookup(u => u.Id);
            var owners = map.Membership();
            int width = map.Width, height = map.Height;
            var anchors = map.Rows("/5/6").Select(row => Key(row)).Where(a => a >= 0 && a < (long)width * height).ToHashSet();
            var affected = new HashSet<int>();
            foreach (var (info, old) in original)
            {
                if (live.Contains(info) || ids.Contains(old.Id) || !originalOwners.TryGetValue(old.Id, out int owner)) continue;
                if (owners.ContainsKey(old.Id)) map.RelinkUnit(old.Id, -1);
                affected.Add(owner);
            }
            foreach (var unit in currentUnits)
            {
                int id = UnitId(unit), cell = UnitCell(unit);
                if (original.TryGetValue(unit, out var old) ? old.Cell == cell : oldById[id].Any(p => p.Cell == cell)) continue;
                int current = owners.GetValueOrDefault(id, -1);
                int target = map.DeploymentProvince(cell, current, anchors, width, height);
                if (current >= 0 && target != current)
                {
                    map.RelinkUnit(id, -1);
                    affected.Add(current);
                }
                if (target >= 0) affected.Add(target);
            }
            foreach (int anchor in affected.Where(anchors.Contains))
            {
                // 游戏读取旧名单时略过无对应部队的记录，顺位按实际成员计算。
                map.DeployGarrison(anchor, map.GarrisonMembers(anchor).Where(ids.Contains));
            }
        }
    }
}
