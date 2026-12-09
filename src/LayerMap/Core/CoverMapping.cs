namespace LayerMap.Core;

public enum CoverFeature
{
    None, Marsh, Forest, TropicalForest, BorealForest, SnowPalm, Cactus, Dune, Hill, LowMountain, HighMountain, River
}

public readonly record struct CoverRule(int Ground, CoverFeature Feature = CoverFeature.None);

public sealed record CoverMapping
{
    public CoverRule Trees { get; init; } = new(1, CoverFeature.Forest);
    public CoverRule Shrubs { get; init; } = new(1);
    public CoverRule Grass { get; init; } = new(1);
    public CoverRule Crops { get; init; } = new(1);
    public CoverRule Built { get; init; }
    public CoverRule Bare { get; init; } = new(2);
    public CoverRule Ice { get; init; } = new(3);
    public CoverRule Water { get; init; }
    public CoverRule Wetland { get; init; } = new(1, CoverFeature.Marsh);
    public CoverRule Mangrove { get; init; } = new(1, CoverFeature.Forest);
    public CoverRule Moss { get; init; }

    public CoverRule For(int code) => code switch
    {
        10 => Trees, 20 => Shrubs, 30 => Grass, 40 => Crops, 50 => Built, 60 => Bare,
        70 => Ice, 80 => Water, 90 => Wetland, 95 => Mangrove, 100 => Moss, _ => default
    };

    public CoverMapping WithRule(int code, CoverRule rule) => code switch
    {
        10 => this with { Trees = rule }, 20 => this with { Shrubs = rule }, 30 => this with { Grass = rule },
        40 => this with { Crops = rule }, 50 => this with { Built = rule }, 60 => this with { Bare = rule },
        70 => this with { Ice = rule }, 80 => this with { Water = rule }, 90 => this with { Wetland = rule },
        95 => this with { Mangrove = rule }, 100 => this with { Moss = rule },
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };

    internal void Validate()
    {
        foreach (int code in Palette.CoverCodes)
        {
            var rule = For(code);
            if (rule.Ground is < 0 or > 4 || !Enum.IsDefined(rule.Feature))
                throw new ArgumentException($"覆盖类别 {code} 的地质或地物无效。");
        }
    }

    internal static bool IsForest(CoverFeature feature) => feature is >= CoverFeature.Forest and <= CoverFeature.SnowPalm;

    internal static int Mountain(int ground, int tier) => (ground switch { 1 => 34, 2 => 40, 3 => 37, _ => 31 }) + tier - 1;

    // The original automatic marsh uses the grass variant on grass and the earth variant elsewhere.
    internal static int TerrainId(CoverFeature feature, int ground) => feature switch
    {
        CoverFeature.Marsh => ground == 1 ? 12 : 11,
        CoverFeature.Forest => 21, CoverFeature.TropicalForest => 22, CoverFeature.BorealForest => 23,
        CoverFeature.SnowPalm => 24, CoverFeature.Cactus => 25, CoverFeature.Dune => 52,
        CoverFeature.Hill => Mountain(ground, 1), CoverFeature.LowMountain => Mountain(ground, 2),
        CoverFeature.HighMountain => Mountain(ground, 3), _ => 0
    };
}
