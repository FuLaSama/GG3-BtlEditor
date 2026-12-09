namespace LayerMap.Core;

public readonly record struct ElevationBand(int Elevation, int Relief)
{
    internal bool Matches(double elevation, double relief) => elevation >= Elevation && relief >= Relief;
}

public sealed record TerrainSettings
{
    public const int MaxThresholdMetres = 20000;
    public const int MinElevation = -20000, MaxElevation = 60000;
    public const decimal OriginalRiverPercent = 1.67m;
    public decimal WaterPercent { get; init; } = 50;
    public decimal RiverPercent { get; init; } = OriginalRiverPercent;
    public int SeaLevelMetres { get; init; }
    public int RiverWaterStrength { get; init; } = 50;
    public bool UseLocalRelief { get; init; } = true;
    public int HillMetres { get; init; } = 100;
    public int LowMountainMetres { get; init; } = 350;
    public int HighMountainMetres { get; init; } = 900;
    public decimal RidgeValleyContrast { get; init; } = 3m;
    public ElevationBand ElevationHill { get; init; } = new(200, 180);
    public ElevationBand ElevationLowMountain { get; init; } = new(650, 450);
    public ElevationBand ElevationHighMountain { get; init; } = new(1600, 900);
    public CoverMapping Mapping { get; init; } = new();
    public FeatureOrder Priority { get; init; } = new();
    public decimal? ForestPercent { get; init; }
    public int? SnowLineMetres { get; init; }
    public int DunePercent { get; init; }
    public int CactusPercent { get; init; }
    public int DesertSeed { get; init; }

    internal static TerrainSettings Legacy { get; } = new() { UseLocalRelief = false, RiverWaterStrength = 0 };

    public void Validate()
    {
        if (WaterPercent is < 0 or > 100 || RiverPercent is < 0 or > 100 || ForestPercent is < 0 or > 100)
            throw new ArgumentException("海湖、河流和成林占比须在 0% 至 100% 之间。");
        if (SeaLevelMetres is < MinElevation or > MaxElevation || SnowLineMetres is < MinElevation or > MaxElevation)
            throw new ArgumentException($"海平面和雪线须在 {MinElevation} 至 {MaxElevation} 米之间。");
        foreach (var band in new[] { ElevationHill, ElevationLowMountain, ElevationHighMountain })
            if (band.Elevation is < MinElevation or > MaxElevation || band.Relief is < 0 or > MaxThresholdMetres)
                throw new ArgumentException("海拔或格内最大高差门槛超出范围。");
        if (DunePercent is < 0 or > 100 || CactusPercent is < 0 or > 100 || DunePercent + CactusPercent > 100)
            throw new ArgumentException("沙丘和仙人掌出现率各为 0% 至 100%，合计最多 100%。");
        if (Mapping == null || Priority == null) throw new ArgumentException("覆盖映射与地物优先级不能为空。");
        Mapping.Validate();
        Priority.Validate();
        if (RiverWaterStrength is < 0 or > 100)
            throw new ArgumentException("宽河转水面强度须在 0 到 100 之间。");
        if (RidgeValleyContrast is < 0 or > 5)
            throw new ArgumentException("山脊与谷地对比须在 0 至 5 倍之间。");
        if (HillMetres is < 1 or > MaxThresholdMetres || LowMountainMetres is < 1 or > MaxThresholdMetres
            || HighMountainMetres is < 1 or > MaxThresholdMetres)
            throw new ArgumentException($"起伏门槛须在 1 至 {MaxThresholdMetres} 米之间。");
        if (UseLocalRelief && !(HillMetres < LowMountainMetres && LowMountainMetres < HighMountainMetres))
            throw new ArgumentException("起伏门槛需要逐级升高：丘陵 < 矮山 < 高山。");
    }

    internal bool ConvertRiver(int riverSamples, int totalSamples) =>
        RiverWaterStrength > 0 && riverSamples > 0 && 100 * riverSamples >= (100 - RiverWaterStrength) * totalSamples;

    internal bool IsWater(int wet, int valid) =>
        wet > 0 && (wet == valid || wet * 100 > WaterPercent * valid);

    internal int RiverThreshold(int samples) => RiverPercent == OriginalRiverPercent
        ? (samples + 59) / 60 : Math.Max(1, (int)decimal.Ceiling(samples * RiverPercent / 100));

    internal int LocalTier(double relief, double relativeHeight)
    {
        // Neighbour contrast can open a valley or emphasise a ridge. A level
        // plateau keeps zero relief, even if its neighbours are far below it.
        double adjustment = Math.Clamp((double)RidgeValleyContrast * relativeHeight, -relief, relief);
        double score = relief + adjustment;
        return score >= HighMountainMetres ? 3 : score >= LowMountainMetres ? 2 : score >= HillMetres ? 1 : 0;
    }

    internal int ElevationTier(double elevation, double relief) =>
        ElevationHighMountain.Matches(elevation, relief) ? 3 :
        ElevationLowMountain.Matches(elevation, relief) ? 2 : ElevationHill.Matches(elevation, relief) ? 1 : 0;

    internal int DesertFeature(int column, int row)
    {
        if (DunePercent + CactusPercent == 0) return 0;
        // A coordinate hash makes the draw repeatable even when other tiles change.
        uint hash;
        unchecked
        {
            hash = (uint)DesertSeed ^ (uint)column * 0x9e3779b9u ^ (uint)row * 0x85ebca6bu;
            hash ^= hash >> 16; hash *= 0x7feb352du;
            hash ^= hash >> 15; hash *= 0x846ca68bu;
            hash ^= hash >> 16;
        }
        double roll = hash * (100.0 / 4294967296.0);
        return roll < DunePercent ? 52 : roll < DunePercent + CactusPercent ? 25 : 0;
    }
}
