/*
 * Dump 命令行：按 battle.fbs 把一份 .btl 读成带字段名的 JSON。
 *
 *   Dump <stage.btl> [out.json] [--btl out.btl] [--fbs battle.fbs]
 *
 * 加 --btl 时：dump JSON → SchemaDumpToFront → FrontToBtl，用来把「读到的值」
 * 按我们的算法写回，再丢进游戏看能不能跑。不保证和原文件逐字节相同。
 */
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using BtlCore.Fb;
using BtlCore.Front;

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    Console.WriteLine("用法: Dump <stage.btl> [out.json] [--btl out.btl] [--fbs battle.fbs]");
    Console.WriteLine("按 battle.fbs 读出字段；加 --btl 则把读到的数据编回 .btl。");
    return 1;
}

string btlPath = null;
string outPath = null;
string fbsPath = null;
string writeBtl = null;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--fbs" && i + 1 < args.Length)
    {
        fbsPath = args[++i];
        continue;
    }
    if (args[i] == "--btl" && i + 1 < args.Length)
    {
        writeBtl = args[++i];
        continue;
    }
    if (btlPath == null) btlPath = args[i];
    else if (outPath == null) outPath = args[i];
}

if (string.IsNullOrEmpty(btlPath) || !File.Exists(btlPath))
{
    Console.Error.WriteLine("找不到 btl: " + btlPath);
    return 2;
}

fbsPath = ResolveFbs(fbsPath);
if (fbsPath == null)
{
    Console.Error.WriteLine("找不到 battle.fbs（可用 --fbs 指定）");
    return 3;
}

var schema = FbsSchema.LoadFile(fbsPath);
var result = BtlSchemaReader.FromFile(btlPath, schema);
if (!result.Ok)
{
    foreach (var n in result.Notes) Console.Error.WriteLine(n);
    return 4;
}

outPath ??= Path.Combine(Directory.GetCurrentDirectory(),
    Path.GetFileNameWithoutExtension(btlPath) + ".schema.json");
var jsonOpts = new JsonSerializerOptions(BtlFrontJson.JsonOptions)
{
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
};
File.WriteAllText(outPath, result.Document.ToJsonString(jsonOpts));

Console.WriteLine($"file={Path.GetFileName(btlPath)} size={result.Document["size"]} fbs={Path.GetFileName(fbsPath)}");
PrintSummary(result.Document["root"] as JsonObject);
Console.WriteLine($"notes={result.Notes.Count}");
foreach (var n in result.Notes.Take(40))
    Console.WriteLine("  " + n);
Console.WriteLine("wrote " + outPath);

if (!string.IsNullOrEmpty(writeBtl))
{
    var convNotes = new List<string>();
    var front = SchemaDumpToFront.ToFront(result.Document, schema, convNotes);
    var built = FrontToBtl.Build(front);
    Console.WriteLine($"rewrite Ok={built.Ok} bytes={built.Bytes?.Length ?? 0} issues={built.Issues.Count} convNotes={convNotes.Count}");
    foreach (var n in convNotes.Take(20))
        Console.WriteLine("  conv " + n);
    foreach (var i in built.Issues.Where(x => x.Severity != IssueSeverity.Info).Take(30))
        Console.WriteLine("  " + i);
    if (!built.Ok)
        return 5;
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(writeBtl)) ?? ".");
    File.WriteAllBytes(writeBtl, built.Bytes);
    Console.WriteLine("wrote-btl " + writeBtl);
}
return 0;

static string ResolveFbs(string given)
{
    if (!string.IsNullOrEmpty(given) && File.Exists(given))
        return Path.GetFullPath(given);
    return File.Exists(FbsSchema.ProgramSchemaPath) ? FbsSchema.ProgramSchemaPath : null;
}

static void PrintSummary(JsonObject root)
{
    if (root == null) return;
    Console.WriteLine("format_version=" + AsText(root["format_version"]));

    if (root["terrain"] is JsonObject map)
    {
        var size = map["bounds"] as JsonObject;
        Console.WriteLine(
            $"map {AsText(size?["width"])}x{AsText(size?["height"])} " +
            $"playable={AsText(size?["playable_width"])}x{AsText(size?["playable_height"])} " +
            $"cell_terrain_bits={Count(map["cell_terrain_bits"])} terrain_layers={Count(map["terrain_layers"])} default_ground_type={AsText(map["default_ground_type"])} full_visibility={AsText(map["full_visibility"])}");
    }

    if (root["mission"] is JsonObject meta)
        Console.WriteLine($"metadata turn_limit={AsText(meta["turn_limit"])} objectives={Count(meta["objectives"])}");

    if (root["deployment"] is JsonObject battle)
        Console.WriteLine($"deployment unknown_0={AsText(battle["unknown_0"])} deployment_points={Count(battle["deployment_points"])}");

    if (root["faction_roster"] is JsonObject fac)
        Console.WriteLine($"factions={Count(fac["factions"])}");

    if (root["map_state"] is JsonObject trig)
        Console.WriteLine($"triggers events={Count(trig["cell_states"])} unlock_rects={Count(trig["unlock_rects"])} provinces={Count(trig["provinces"])}");

    if (root["unit_roster"] is JsonObject ai)
        Console.WriteLine($"ai units={Count(ai["units"])} script_unit_groups={Count(ai["script_unit_groups"])} province_garrisons={Count(ai["province_garrisons"])} next_unit_uid={AsText(ai["next_unit_uid"])}");

    if (root["script_state"] is JsonObject region)
        Console.WriteLine($"region name={AsText(region["script_path"])} trigger_groups={Count(region["trigger_groups"])} events_bytes={Count(region["registered_events"])} pending_action_bytes={Count(region["pending_actions"])}");

    Console.WriteLine($"reinforcement_state={(root["reinforcement_state"] is JsonObject sc ? sc["_type"]?.ToString() + " fields" : AsText(root["reinforcement_state"]))}");
    Console.WriteLine($"weather_schedule={Describe(root["weather_schedule"])} player_general_roster={Describe(root["player_general_roster"])}");

    var rle = root["behavior_tree_library"];
    if (rle is JsonObject pack)
        Console.WriteLine($"rle_metadata bytes={Count(pack["bytes"])} packed_json={Count(pack["packed_json"])}");
    else
        Console.WriteLine($"behavior_tree_library={Describe(rle)}");
}

static int Count(JsonNode n) => n switch
{
    JsonArray a => a.Count,
    JsonObject o when o["bytes"] is JsonArray b => b.Count,
    JsonObject o when o["packed_json"] is JsonArray p => p.Count,
    _ => n == null || n.GetValueKind() == JsonValueKind.Null ? 0 : 1
};

static string AsText(JsonNode n)
{
    if (n == null || n.GetValueKind() == JsonValueKind.Null) return "null";
    if (n is JsonValue v) return v.ToString();
    return n.GetValueKind().ToString();
}

static string Describe(JsonNode n)
{
    if (n == null || n.GetValueKind() == JsonValueKind.Null) return "null";
    if (n is JsonObject o)
    {
        if (o["_error"] != null) return $"error:{o["_error"]}@0x{o["_ptr"]}";
        if (o["_type"] is JsonValue t) return t.ToString();
    }
    return AsText(n);
}
