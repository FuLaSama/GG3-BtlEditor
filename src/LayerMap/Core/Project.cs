using System.Text.Json;
using System.Text.Json.Serialization;

namespace LayerMap.Core;

public enum Layer { Water, Ground, Features, Provinces, Elevation, Cover }

public sealed record MapArea(double Left = 0, double Top = 0, double Right = 1, double Bottom = 1)
{
    public void Validate()
    {
        if (!(Left >= 0 && Top >= 0 && Right <= 1 && Bottom <= 1 && Left < Right && Top < Bottom))
            throw new ArgumentException("选区需要在完整底图范围内，且具有宽度和高度。");
    }
}

public sealed record MapProject
{
    public string? Water { get; init; }
    public string? Ground { get; init; }
    public string? Features { get; init; }
    public string? Provinces { get; init; }
    public string? Elevation { get; init; }
    public string? Cover { get; init; }
    public Layer? Reference { get; init; }
    public MapArea Area { get; init; } = new();
    public int Columns { get; init; } = 140;
    public int? Rows { get; init; }
    public int ScalePercent { get; init; } = 100;
    public bool LandProvincesOnly { get; init; }
    public double PngMinMetres { get; init; } = 0;
    public double PngMaxMetres { get; init; } = 6000;
    public TerrainSettings Terrain { get; init; } = new();

    public MapProject() { }

    // Recipes saved before terrain controls existed reproduce their original BTL.
    [JsonConstructor]
    public MapProject(TerrainSettings? terrain) => Terrain = terrain ?? TerrainSettings.Legacy;

    public string? PathFor(Layer layer) => layer switch
    {
        Layer.Water => Water,
        Layer.Ground => Ground,
        Layer.Features => Features,
        Layer.Provinces => Provinces,
        Layer.Elevation => Elevation,
        Layer.Cover => Cover,
        _ => throw new ArgumentOutOfRangeException(nameof(layer))
    };

    public MapProject WithPath(Layer layer, string? path) => layer switch
    {
        Layer.Water => this with { Water = path },
        Layer.Ground => this with { Ground = path },
        Layer.Features => this with { Features = path },
        Layer.Provinces => this with { Provinces = path },
        Layer.Elevation => this with { Elevation = path },
        Layer.Cover => this with { Cover = path },
        _ => throw new ArgumentOutOfRangeException(nameof(layer))
    };

    public static MapProject Load(string filename)
    {
        var value = JsonSerializer.Deserialize<MapProject>(File.ReadAllText(filename), JsonOptions)
            ?? throw new InvalidDataException("图层工程为空。");
        string dir = Path.GetDirectoryName(Path.GetFullPath(filename))!;
        foreach (var layer in Enum.GetValues<Layer>())
            if (value.PathFor(layer) is { Length: > 0 } name)
                value = value.WithPath(layer, Path.GetFullPath(name, dir));
        return value;
    }

    public void Save(string filename)
    {
        Terrain.Validate();
        var copy = this;
        string dir = Path.GetDirectoryName(Path.GetFullPath(filename))!;
        foreach (var layer in Enum.GetValues<Layer>())
            if (PathFor(layer) is { Length: > 0 } name)
                copy = copy.WithPath(layer, Path.GetRelativePath(dir, name));
        File.WriteAllText(filename, JsonSerializer.Serialize(copy, JsonOptions));
    }

    internal void Validate()
    {
        Area.Validate();
        Terrain.Validate();
        if (Columns < 1 || Rows is < 1)
            throw new ArgumentException("地图的列数和行数必须为正数。");
        if (ScalePercent is < 1 or > 50000)
            throw new ArgumentException("地图比例尺须在 1% 到 50000% 之间。");
        if (!(double.IsFinite(PngMinMetres) && double.IsFinite(PngMaxMetres) && PngMaxMetres > PngMinMetres))
            throw new ArgumentException("高度 PNG 的最大高程须大于最小高程。");
        if (!Enum.GetValues<Layer>().Any(k => !string.IsNullOrWhiteSpace(PathFor(k))))
            throw new ArgumentException("请至少导入一张图层。");
    }

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}
