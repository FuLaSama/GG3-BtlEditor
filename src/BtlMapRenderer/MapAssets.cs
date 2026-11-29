using System.Globalization;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

namespace BtlMapRenderer;

internal sealed record Slice(string Sheet, SKRect Source, int AnchorX, int AnchorY);
internal sealed record FeatureDefinition(int Type, int Layer, string[] Images);

/// <summary>Stream keys are relative to GameData and always use '/'. Each successful open returns a fresh owned stream.</summary>
public sealed class MapAssets : IDisposable
{
    private readonly Func<string, Stream?> open;
    private readonly Dictionary<string, SKImage> images = new();
    private readonly Dictionary<int, SKShader> bases = new();
    private readonly Dictionary<MapUnit, SKImage?> unitIcons = new();
    private readonly Dictionary<int, FeatureDefinition> definitions = new();
    private readonly Dictionary<int, int> buildingTypes = new() { [109] = 4, [114] = 6 };
    internal Dictionary<string, Slice> Features { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, Slice> Masks { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, Slice> Coasts { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, Slice> CoastMasks { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, Slice> Buildings { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, Slice> Forts { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Dictionary<string, Slice> Guns { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal int Reach { get; private set; } = MapGeometry.Radius;
    private bool disposed;

    public MapAssets(Func<string, Stream?> open)
    {
        this.open = open ?? throw new ArgumentNullException(nameof(open));
        using var defs = Required("def_mapterrain.xml");
        foreach (var entry in XDocument.Load(defs).Descendants("terrain"))
        {
            int id = (int?)entry.Attribute("terrain") ?? 0;
            int type = (int?)entry.Attribute("type") ?? 0;
            int layer = type == 10 ? 3 : Flag("layerlowerdoodad") ? 0 :
                Flag("layerterrain", true) ? 1 : Flag("layerupperdoodad") ? 2 : 1;
            definitions[id] = new(type, layer, entry.Elements("tile").Select(t => ((string?)t.Attribute("image") ?? "").Trim()).ToArray());
            bool Flag(string key, bool fallback = false) => entry.Attribute(key) is { } a
                ? a.Value == "1" || string.Equals(a.Value, "true", StringComparison.OrdinalIgnoreCase) : fallback;
        }
        ReadAtlas("Terrain", "terrain", Features);
        ReadAtlas("Terrain", "mountain", Features);
        ReadAtlas("Terrain", "rivers", Features);
        ReadAtlas("Terrain", "mask", Masks);
        ReadAtlas("Terrain", "coast", Coasts);
        ReadAtlas("Terrain", "coastmask", CoastMasks);
        ReadAtlas("Buildings", "buildings", Buildings, optional: true);
        ReadAtlas("Buildings", "battleres", Forts, optional: true);
        ReadAtlas("Buildings", "unit_artillery", Guns, optional: true);
        using var settings = open("BuildingSettings.json");
        if (settings == null) return;
        using var json = JsonDocument.Parse(settings);
        foreach (var b in json.RootElement.EnumerateArray())
            if (b.TryGetProperty("Type", out var type) && type.GetInt32() > 0)
                buildingTypes[b.GetProperty("Id").GetInt32()] = type.GetInt32();
    }

    private Stream Required(string key) => open(key) ?? throw new FileNotFoundException("Missing map asset", key);

    private void ReadAtlas(string folder, string name, Dictionary<string, Slice> dest, bool optional = false)
    {
        string key = $"{folder}/{name}.xml";
        using var stream = optional ? open(key) : Required(key);
        if (stream == null) return;
        using var xml = XmlReader.Create(stream, new() { ConformanceLevel = ConformanceLevel.Fragment });
        string sheet = $"{folder}/{name}.png";
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.Name == "Texture" && xml.GetAttribute("name") is { } texture)
            {
                if (texture.Contains('/') || texture.Contains('\\') || texture.Contains(':') || texture == "..")
                    throw new InvalidDataException($"Invalid atlas page in {key}: {texture}");
                sheet = $"{folder}/{texture}";
            }
            if (xml.Name != "Image" || xml.GetAttribute("name") is not { } id) continue;
            int x = Attr("x"), y = Attr("y"), w = Attr("w"), h = Attr("h"), ax = Attr("refx"), ay = Attr("refy");
            if (x < 0 || y < 0 || w <= 0 || h <= 0) throw new InvalidDataException($"Invalid atlas rectangle: {id}");
            dest[id] = new(sheet, SKRect.Create(x, y, w, h), ax, ay);
            int extent = Math.Max(Math.Max(Math.Abs(ax), Math.Abs(w - ax)), Math.Max(Math.Abs(ay), Math.Abs(h - ay)));
            Reach = Math.Max(Reach, extent + 256);
            int Attr(string field) => (int)float.Parse(xml.GetAttribute(field) ?? "0", CultureInfo.InvariantCulture);
        }
    }

    internal (Slice? Slice, int Layer) FindFeature(TerrainFeature feature)
    {
        if (feature.Id == 0 || feature.Variant == 255 || !definitions.TryGetValue(feature.Id, out var def)) return default;
        for (int i = Math.Min(feature.Variant, def.Images.Length - 1); i >= 0; i--)
            if (def.Images[i].Length > 0) return (Features.GetValueOrDefault(def.Images[i]), def.Layer);
        return default;
    }

    internal int? TerrainType(byte id) => definitions.GetValueOrDefault(id)?.Type;

    internal Slice? FindBuilding(MapBuilding b, bool snow)
    {
        int variants = buildingTypes.GetValueOrDefault(b.Id);
        string suffix = variants is 4 or 6 ? $"_{b.Variant % variants + 1}.png" : ".png";
        return (snow ? Buildings.GetValueOrDefault($"b_{b.Id}s{suffix}") : null)
            ?? Buildings.GetValueOrDefault($"b_{b.Id}{suffix}");
    }

    internal SKImage Image(string sheet)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (images.TryGetValue(sheet, out var image)) return image;
        using var stream = Required(sheet);
        // Decode once per used page. Large lazy PNG images can otherwise be decoded
        // repeatedly by Skia when a raster canvas samples several atlas shaders.
        using var bitmap = SKBitmap.Decode(stream) ?? throw new InvalidDataException($"Invalid map image: {sheet}");
        bitmap.SetImmutable();
        image = SKImage.FromBitmap(bitmap);
        images.Add(sheet, image);
        return image;
    }

    internal SKImage? UnitIcon(MapUnit unit)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (unitIcons.TryGetValue(unit, out var image)) return image;
        int side = unit.Side == UnitSide.Player ? 1 : (int)unit.Side;
        string[] keys = { $"Units/Player/icon_army_player_{unit.Type}.png", $"Units/icon_army_{side}_{unit.Type}.png",
            $"Units/icon_army_0_{unit.Type}.png", "Units/icon_army_0_unknow.png" };
        for (int i = unit.Side == UnitSide.Player ? 0 : 1; i < keys.Length; i++)
        {
            if (images.TryGetValue(keys[i], out image)) break;
            using var stream = open(keys[i]);
            if (stream == null) continue;
            image = SKImage.FromEncodedData(stream) ?? throw new InvalidDataException($"Invalid unit icon: {keys[i]}");
            images.Add(keys[i], image);
            break;
        }
        unitIcons.Add(unit, image);
        return image;
    }

    internal SKShader Base(int type)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bases.TryGetValue(type, out var shader)) return shader;
        string stem = type == 5 ? "map_sea" : $"map_pt{type + 1}";
        using var stream = open($"Terrain/{stem}_hd.png") ?? Required($"Terrain/{stem}.png");
        using var bitmap = SKBitmap.Decode(stream) ?? throw new InvalidDataException($"Invalid base tile: {stem}");
        if (type < 5) TintGray(bitmap, type);
        bitmap.SetImmutable();
        shader = bitmap.ToShader(SKShaderTileMode.Repeat, SKShaderTileMode.Repeat);
        bases.Add(type, shader);
        return shader;
    }

    private static readonly SKColor[] Tints = { new(160,163,118), new(130,150,95), new(200,177,151), new(183,187,181), new(168,158,120) };
    private static void TintGray(SKBitmap bitmap, int type)
    {
        var pixels = bitmap.Pixels;
        long difference = 0, sum = 0;
        foreach (var p in pixels) { difference += Math.Abs(p.Red - p.Green); sum += p.Red; }
        if (difference >= pixels.Length) return;
        double mean = Math.Max(1, (double)sum / pixels.Length);
        var tint = Tints[type];
        for (int i = 0; i < pixels.Length; i++)
        {
            double lum = pixels[i].Red / mean;
            pixels[i] = new((byte)Math.Min(255, lum * tint.Red), (byte)Math.Min(255, lum * tint.Green), (byte)Math.Min(255, lum * tint.Blue));
        }
        bitmap.Pixels = pixels;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var shader in bases.Values) shader.Dispose();
        foreach (var image in images.Values) image.Dispose();
        bases.Clear();
        images.Clear();
        unitIcons.Clear();
    }
}
