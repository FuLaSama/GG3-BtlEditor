using System.Text;
using BtlMapRenderer;
using SkiaSharp;

internal static class Fixtures
{
    internal static readonly SKColor Land = new(65, 103, 28), Sea = new(35, 69, 180), Snow = new(180, 211, 239),
        Tree = new(11, 147, 24), Town = new(227, 52, 40), Rock = new(112, 82, 58), Unit = new(252, 206, 61);

    internal static MapScene Scene()
    {
        var tiles = new MapTile[48 * 32];
        tiles[0] = new(0, Unit: new(101, UnitSide.Ally));
        tiles[1] = new(0, new(21, 0, 0, 0));
        tiles[2] = new(0, new(21, 0, 0, 0), new(31, 0, 26, 0), Building: new(101, 0, 0, 0, 0));
        tiles[3] = new(512);
        tiles[48] = new(3);
        return new(48, 32, tiles);
    }

    internal static MapAssets Assets()
    {
        var files = new Dictionary<string, byte[]>();
        void Text(string key, string xml) => files[key] = Encoding.UTF8.GetBytes(xml);
        void Png(string key, int w, int h, SKColor color, bool split = false)
        {
            using var bitmap = new SKBitmap(w, h);
            bitmap.Erase(color);
            if (split) bitmap.Erase(Rock, new SKRectI(w / 2, 0, w, h));
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            files[key] = data.ToArray();
        }
        string Slice(string name, int x, int w, int h, int ax, int ay) =>
            $"<Image name='{name}.png' x='{x}' y='0' w='{w}' h='{h}' refx='{ax}' refy='{ay}'/>";
        void Atlas(string key, string slices) => Text($"{key}.xml", $"<Texture name='{Path.GetFileName(key)}.png'/><Images>{slices}</Images>");
        Text("def_mapterrain.xml", """
            <mapterrain><terrain terrain="21" type="6"><tile image="tree.png"/></terrain>
            <terrain terrain="31" type="7"><tile image="rock.png"/></terrain></mapterrain>
            """);
        for (int i = 1; i <= 5; i++) Png($"Terrain/map_pt{i}.png", 8, 8, i == 4 ? Snow : Land);
        Png("Terrain/map_sea.png", 8, 8, Sea);
        Atlas("Terrain/terrain", Slice("tree", 0, 16, 16, 8, 8) + Slice("rock", 16, 16, 16, 8, 8));
        Png("Terrain/terrain.png", 32, 16, Tree, split: true);
        Atlas("Terrain/mountain", "");
        Atlas("Terrain/rivers", "");
        Atlas("Terrain/mask", Slice("mask01", 0, 210, 3, 0, 0));
        Png("Terrain/mask.png", 210, 3, SKColors.Red);
        string shores = string.Concat(Enumerable.Range(1, 63).Select(i => Slice($"A{i:000}", 0, 186, 162, 0, 0)));
        Atlas("Terrain/coast", shores);
        Png("Terrain/coast.png", 186, 162, SKColors.Black);
        Atlas("Terrain/coastmask", shores);
        Png("Terrain/coastmask.png", 186, 162, SKColors.Yellow);
        Atlas("Buildings/buildings", Slice("b_101", 0, 16, 16, 8, 8));
        Png("Buildings/buildings.png", 16, 16, Town);
        Png("Units/icon_army_1_101.png", 16, 16, Unit);
        return new(key => files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes, writable: false) : null);
    }
}
