using BtlCore.Front;

namespace BtlCore.Fb;

/// <summary>FlatBuffers file identifier for editor maps with full-size province cell indices.</summary>
public static class WideMapBtl
{
    public const string Identifier = "LM32";
    public static bool Needed(int columns, int rows) => (long)columns * rows > short.MaxValue;
    internal static bool HasIdentifier(byte[] data) => data is { Length: >= 8 } && data.AsSpan(4, 4).SequenceEqual("LM32"u8);
    internal static FbsSchema SchemaFor(byte[] data, FbsSchema schema) =>
        schema != null && HasIdentifier(data) && schema.TryGetField("MapState", 2, out var index) && index.Type != "vector_int"
            ? schema.WithOverlays([ProvinceLayout]) : schema;
    internal static int MapVectorStride(string path) => path switch
    {
        "/1/2" or "/terrain/cell_terrain_bits" => 2,
        "/1/3" or "/terrain/terrain_layers" or "/5/2" or "/map_state/province_anchor_by_cell" or
        "/5/3" or "/map_state/legion_label_cells" or "/5/6" or "/map_state/provinces" or
        "/6/3" or "/unit_roster/province_garrisons" => 4,
        _ => 0
    };
    internal static bool Needed(BtlTable root) =>
        root.F.GetValueOrDefault(1) is BtlTable map && map.F.GetValueOrDefault(0) is BtlStruct bounds &&
        Needed(Convert.ToInt32(bounds.V[0]), Convert.ToInt32(bounds.V[1]));

    internal const string ProvinceLayout = """
        table MapState {
          province_anchor_by_cell:[int] (id: 2);
          legion_label_cells:[int] (id: 3);
        }
        table StrategicProvince { anchor_cell_index:int (id: 0); }
        table ProvinceGarrison { province_anchor_cell_index:int (id: 0); }
        """;

    internal static bool IsProvinceIndex(string table, int field) =>
        table == "MapState" && field is 2 or 3 ||
        field == 0 && table is "StrategicProvince" or "ProvinceGarrison";
}
