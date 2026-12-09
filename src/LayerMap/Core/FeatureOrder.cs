namespace LayerMap.Core;

public enum FeatureSource { River, Painted, Mountains, Hills, LandCover }

public sealed record FeatureOrder(
    FeatureSource First = FeatureSource.River, FeatureSource Second = FeatureSource.Painted,
    FeatureSource Third = FeatureSource.Mountains, FeatureSource Fourth = FeatureSource.Hills,
    FeatureSource Fifth = FeatureSource.LandCover)
{
    public FeatureSource[] InOrder() => [First, Second, Third, Fourth, Fifth];

    public static FeatureOrder ForestFirst { get; } = new(Third: FeatureSource.LandCover, Fourth: FeatureSource.Mountains, Fifth: FeatureSource.Hills);
    public static FeatureOrder ForestOnHills { get; } = new(Fourth: FeatureSource.LandCover, Fifth: FeatureSource.Hills);

    internal void Validate()
    {
        var order = InOrder();
        if (order.Any(s => !Enum.IsDefined(s)) || order.Distinct().Count() != order.Length)
            throw new ArgumentException("地物优先级中的每种来源都须出现一次。");
    }
}
