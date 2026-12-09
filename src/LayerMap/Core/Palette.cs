namespace LayerMap.Core;

public static class Palette
{
    public static readonly int[] GroundColors = [0xa77a50, 0x80b85b, 0xe4c477, 0xf1f4f5, 0x977e71];
    public static readonly IReadOnlyDictionary<int, int> FeatureColors = new Dictionary<int, int>
    {
        [0xffffff] = 0,
        [0x228b22] = 21,
        [0x008040] = 22,
        [0x16504a] = 23,
        [0x808000] = 25,
        [0xa88453] = 31,
        [0x946443] = 32,
        [0x78504a] = 33,
        [0xe6a844] = 52,
        [0x00ffff] = 46
    };
    static int Gray(int color) => (color >> 16) == ((color >> 8) & 255) && (color & 255) == (color >> 16)
        ? color & 255 : -1;

    public static int WaterClass(int color) => color switch
    {
        -1 => -1,
        0xffffff => 0,
        0x0077cc or 0x0000ff => 1,
        0x64c8ff => 2,
        0x00ffff => 3,
        _ => Gray(color) is >= 0 and <= 3 ? Gray(color) : -2
    };
    public static int GroundClass(int color)
    {
        if (color < 0) return -1;
        int gray = Gray(color);
        if (gray is >= 0 and <= 4) return gray;
        if (color == 0xffffff) return 3;
        int slot = Array.IndexOf(GroundColors, color);
        return slot >= 0 ? slot : -2;
    }
    public static int FeatureClass(int color)
    {
        if (color < 0) return -1;
        if (FeatureColors.TryGetValue(color, out int id)) return id;
        int g = Gray(color);
        return g is 0 or >= 11 and <= 14 or >= 21 and <= 25 or >= 31 and <= 42 or 44 or >= 46 and <= 48 or 52 ? g : -2;
    }
    public static IReadOnlyList<int> CoverCodes { get; } = Array.AsReadOnly(new[] { 10, 20, 30, 40, 50, 60, 70, 80, 90, 95, 100 });
    static readonly int[] CoverColors = [0x006400,0xffbb22,0xffff4c,0xf096ff,0xfa0000,0xb4b4b4,
        0xf0f0f0,0x0064c8,0x0096a0,0x00cf75,0xfae6a0];
    public static int CoverClass(int color)
    {
        if (color < 0 || color == 0) return -1;
        int g = Gray(color);
        if (CoverCodes.Contains(g)) return g;
        int i = Array.IndexOf(CoverColors, color);
        return i >= 0 ? CoverCodes[i] : -2;
    }

    public static string Title(Layer k) => k switch
    {
        Layer.Water => "海陆 / 水文",
        Layer.Ground => "陆地地质",
        Layer.Features => "地物",
        Layer.Provinces => "集团军省份",
        Layer.Elevation => "辅助高程",
        Layer.Cover => "辅助土地覆盖",
        _ => k.ToString()
    };
}
