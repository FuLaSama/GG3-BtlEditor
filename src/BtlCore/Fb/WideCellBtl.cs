using BtlCore.Front;

namespace BtlCore.Fb;

/// <summary>Cell references used by the Windows wide-cell DLL and its version-2 BTL files.</summary>
public static class WideCellBtl
{
    public const ushort Version = 2;
    public const int MaxCells = ushort.MaxValue;
    public const int MaxCellIndex = MaxCells - 1;

    public static bool IsEnabled(BtlFrontDocument doc) =>
        doc?.Context.RootType == "BattleData" &&
        (doc.Context.WireCellContext != null || IsVersionTwo(doc.Root));

    internal static bool IsVersionTwo(BtlTable root) =>
        root?.F.GetValueOrDefault(0) is BtlScalar version && Convert.ToInt64(version.V) == Version;

    internal static IEnumerable<string> Layout(FbsSchema schema)
    {
        yield return """
            table MissionObjective { objective_value:int (id: 1); }
            table DeploymentPoint { cell_index:int (id: 0); }
            table SpawnedUnitAiTemplate { target_cell_index:int = -1 (id: 2); }
            table StrategicProvince { anchor_cell_index:int (id: 0); }
            table MapState {
              encoded_evacuation_cells:[int] (id: 1);
              province_anchor_by_cell:[int] (id: 2);
              legion_label_cells:[int] (id: 3);
            }
            table UnitAiBehavior { target_cell_index:int = -1 (id: 2); guard_cell_index:int = -1 (id: 6); }
            table UnitRuntimeState { redeploy_origin_cell_index:int = -1 (id: 7); }
            table ProvinceGarrison { province_anchor_cell_index:int (id: 0); }
            table CellReinforcementOrder { requested_cell_index:int (id: 0); }
            table CellReinforcementQueue { deployment_cell_index:int (id: 0); }
            table FactionReinforcementOrder { requested_cell_index:int (id: 0); }
            table AirfieldSupportOrder { airfield_cell_index:int (id: 1); }
            table AirfieldSupportQueue { airfield_cell_index:int (id: 0); }
            table FactionAirSupportOrder { airfield_cell_index:int (id: 1); }
            """;
        foreach (var (name, slot) in new[] { ("UnitInfo", 0), ("FactionProfile", 13) })
        {
            var members = schema.StructMembers(name);
            yield return $"struct {name} {{ " + string.Join(" ", members.Select((member, index) =>
                $"{member.Name}:{(index == slot ? "ushort" : member.Type)};")) + " }";
        }
    }

    internal static BtlTable Encode(BtlTable source, SchemaContext wireContext)
    {
        var root = (BtlTable)BtlFrontJson.Clone(source);
        root.F[0] = BtlFrontJson.Scalar("u16", Version);
        Transform(root, wireContext, true);
        return root;
    }

    internal static void Decode(BtlTable root, SchemaContext wireContext) => Transform(root, wireContext, false);

    static void Transform(BtlTable root, SchemaContext wireContext, bool encode)
    {
        var terrain = Table(root, 1);
        if (terrain?.F.GetValueOrDefault(0) is not BtlStruct bounds || bounds.V.Count < 2 ||
            terrain.F.GetValueOrDefault(2) is not BtlVector tiles)
            throw new InvalidDataException("电脑版扩容关卡缺少地图尺寸或地形格数组。");

        long width = Convert.ToInt64(bounds.V[0]);
        long height = Convert.ToInt64(bounds.V[1]);
        long cells = width * height;
        if (width is < 1 or > ushort.MaxValue || height is < 1 or > ushort.MaxValue ||
            cells is < 1 or > MaxCells || tiles.V.Count != cells)
            throw new InvalidDataException($"电脑版扩容关卡最多 {MaxCells} 格，地形格数须等于地图宽×高。");

        int Cell(object value, string field, bool indexedPlusOne = false, bool allowUnset = true)
        {
            long number = Convert.ToInt64(value);
            if (!encode)
            {
                int raw = unchecked((ushort)number);
                return !indexedPlusOne && allowUnset && raw == ushort.MaxValue ? -1 : raw;
            }
            if (allowUnset && !indexedPlusOne && number == -1)
                return -1;
            if (number < 0 || number >= cells + (indexedPlusOne ? 1 : 0))
                throw new InvalidDataException($"{field} 的值 {number} 超出这张地图的格号范围。");
            return (int)number;
        }

        void Scalar(BtlTable table, int slot, string field, bool allowUnset = true)
        {
            if (table?.F.GetValueOrDefault(slot) is BtlScalar scalar)
            {
                int value = Cell(scalar.V, field, allowUnset: allowUnset);
                scalar.T = encode ? "i16" : "i32";
                scalar.V = encode ? (object)unchecked((short)value) : value;
            }
        }

        void StructMember(BtlTable parent, string name, int member, string field, bool plusOne)
        {
            if (parent.F.GetValueOrDefault(0) is not BtlStruct value || value.V.Count <= member)
                return;
            if (value.Layout.Count == 0 && wireContext.TryStructMembers(name, out var members))
                value.Layout.AddRange(members.Select(item => item.T));
            if (value.Layout.Count <= member)
                throw new InvalidDataException($"{field} 缺少内联结构的成员类型。");
            object current = value.V[member];
            if (encode && !plusOne && Convert.ToInt64(current) == ushort.MaxValue)
                current = -1;
            int index = Cell(current, field, indexedPlusOne: plusOne);
            bool useUnsigned = !encode;
            value.Layout[member] = useUnsigned ? "u16" : "i16";
            value.V[member] = useUnsigned ? (object)unchecked((ushort)index)
                : unchecked((short)index);
        }

        foreach (var unit in Rows(Table(root, 6), 0))
        {
            StructMember(unit, "UnitInfo", 0, "部队位置", false);
            Scalar(Table(unit, 3), 2, "AI 目标格");
            Scalar(Table(unit, 3), 6, "守卫中心格");
            Scalar(Table(unit, 8), 7, "重新部署原位格");
        }
        foreach (var faction in Rows(Table(root, 4), 0))
            StructMember(faction, "FactionProfile", 13, "势力关联格＋1", true);
        foreach (var deployment in Rows(Table(root, 3), 1))
            Scalar(deployment, 0, "部署点");
        foreach (var objective in Rows(Table(root, 2), 0))
        {
            if (objective.F.GetValueOrDefault(0) is BtlScalar type && Convert.ToInt32(type.V) is 1 or 9 or 11)
                Scalar(objective, 1, "任务目标格", false);
            else if (encode && objective.F.GetValueOrDefault(1) is BtlScalar value)
            {
                value.T = "i16";
                value.V = checked((short)Convert.ToInt64(value.V));
            }
        }

        var map = Table(root, 5);
        foreach (var state in Rows(map, 0))
        {
            if (encode && state.F.GetValueOrDefault(0) is BtlScalar position)
                Cell(position.V, "建筑、工事或地块状态位置", allowUnset: false);
            Scalar(Table(Table(state, 3), 2), 2, "建筑生成部队的 AI 目标格");
        }
        foreach (var province in Rows(map, 6))
            Scalar(province, 0, "省份锚点");
        foreach (var garrison in Rows(Table(root, 6), 3))
            Scalar(garrison, 0, "驻军所属锚点");

        foreach (int slot in new[] { 2, 3 })
        {
            if (map?.F.GetValueOrDefault(slot) is not BtlVector vector)
                continue;
            vector.Elem = encode ? "i16" : "i32";
            for (int i = 0; i < vector.V.Count; i++)
            {
                int value = Cell(vector.V[i], slot == 2 ? "逐格省份归属" : "集团军名牌格");
                vector.V[i] = encode ? (object)unchecked((short)value) : value;
            }
        }
        if (map?.F.GetValueOrDefault(1) is BtlVector evacuation)
            TransformEvacuation(evacuation, (int)cells, encode);

        var reinforcement = Table(root, 8);
        foreach (int slot in new[] { 0, 1, 5, 6 })
        {
            foreach (var queue in Rows(reinforcement, slot))
            {
                if (slot is 0 or 5)
                    Scalar(queue, 0, "固定增援或起飞机场格");
                foreach (var order in Rows(queue, 1))
                    Scalar(order, slot < 5 ? 0 : 1, slot < 5 ? "请求增援格" : "起飞机场格");
            }
        }
    }

    static void TransformEvacuation(BtlVector vector, int cells, bool encode)
    {
        int count = vector.V.Count;
        if (!encode && (count & 1) != 0)
            throw new InvalidDataException("撤离标记数据缺少一个 16 位字。");
        var entries = new List<object>(encode ? checked(count * 2) : count / 2);
        for (int i = 0; i < count; i += encode ? 1 : 2)
        {
            int value = encode ? Convert.ToInt32(vector.V[i])
                : unchecked((ushort)Convert.ToInt32(vector.V[i])) |
                  (unchecked((ushort)Convert.ToInt32(vector.V[i + 1])) << 16);
            int index = value >= 0 ? value : ~value;
            if (index >= cells)
                throw new InvalidDataException($"撤离标记格号 {index} 超出地图。");
            if (encode)
            {
                entries.Add(unchecked((short)value));
                entries.Add((short)(value >> 16));
            }
            else
            {
                entries.Add(value);
            }
        }
        vector.Elem = encode ? "i16" : "i32";
        vector.V.Clear();
        vector.V.AddRange(entries);
    }

    static BtlTable Table(BtlTable parent, int slot) => parent?.F.GetValueOrDefault(slot) as BtlTable;

    static IEnumerable<BtlTable> Rows(BtlTable parent, int slot) =>
        parent?.F.GetValueOrDefault(slot) is BtlVector vector ? vector.V.OfType<BtlTable>() : [];
}
