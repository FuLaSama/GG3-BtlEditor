using System.Text.Json;
using System.Text.RegularExpressions;

namespace BtlCore.Fb;

/// <summary>Import vocabulary from earlier BTL schemas. Numeric IDs and inline offsets remain authoritative.</summary>
public static class BattleNames
{
    sealed record TypeNames(string Name, Dictionary<string,string> Fields);
    sealed record Vocabulary(Dictionary<string,TypeNames> Types, Dictionary<string,string> PreviousSourceHashes, Dictionary<string,string> FieldKeys);
    static readonly Vocabulary Names = Load();
    static readonly Dictionary<string,TypeNames> ByNewName = Names.Types.Values.ToDictionary(v => v.Name);
    static Vocabulary Load()
    {
        using var stream = typeof(BattleNames).Assembly.GetManifestResourceStream("BtlCore.LegacyNames.json");
        return JsonSerializer.Deserialize<Vocabulary>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive=true });
    }

    public static string TypeName(string name) =>
        name != null && Names.Types.TryGetValue(name, out var type) ? type.Name : name;

    public static string FieldName(string type, string name) =>
        type != null && ByNewName.TryGetValue(TypeName(type), out var entry) && entry.Fields.TryGetValue(name, out var field) ? field : name;

    public static string CatalogKey(string key) =>
        key != null && Names.FieldKeys.TryGetValue(key, out var current) ? current : key;

    internal static string PreviousSourceHash(string current) =>
        Names.PreviousSourceHashes.GetValueOrDefault(current, current);

    internal static string UpgradeDeclarations(string text)
    {
        text = Regex.Replace(text, @"\b(table|struct)\s+(\w+)\s*\{([^{}]*)\}", m =>
        {
            string owner = m.Groups[2].Value, body = m.Groups[3].Value;
            bool packed = owner == "AgentInfo" && Regex.IsMatch(body, @"\bstack_count\s*:\s*ushort");
            body = Regex.Replace(body, @"\b(\w+)(\s*:\s*\[?)([A-Za-z_]\w*)", f =>
            {
                string key = f.Groups[1].Value;
                // Canonical declarations in user overlays may already use unit_level for the low byte.
                string field = Names.Types.ContainsKey(owner) ? FieldName(owner, key) : key;
                if (packed && key == "stack_count") field = "level_and_formation";
                if (packed && key == "val5") field = "facing_and_move_points";
                return field + f.Groups[2].Value + TypeName(f.Groups[3].Value);
            });
            return m.Groups[1].Value + " " + TypeName(owner) + " {" + body + "}";
        });
        return Regex.Replace(text, @"\broot_type\s+Root\s*;", "root_type BattleData;");
    }
}
