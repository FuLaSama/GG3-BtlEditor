using BtlCore.Fb;
using BtlCore.Scripting;
using System.Text.Json.Nodes;
using Xunit;

namespace BtlCore.Front.Tests;

public class SemanticNamesTests
{
    static SchemaContext Context(bool editor)
    {
        var basis = new SchemaContext(FbsSchema.LoadFile(Path.Combine(EditorScripts.Root(), "schema", "battle.fbs")));
        if (!editor) return basis;
        var host = new ScriptHost();
        EditorScripts.Load(host);
        return host.CreateSchemaContext(basis);
    }

    [Fact]
    public void Prior_work_document_accepts_the_same_custom_overlay_only()
    {
        const string overlay = "table AIAgent { annotation:string (id:40); }";
        var basis = Context(true);
        var schema = basis.Schema.WithOverlays(new[] { overlay });
        var current = new SchemaContext(schema);
        var doc = StageJson.LoadJson("""{"format_version":1}""", context: current);
        var oldForms = JsonNode.Parse(File.ReadAllText(Path.Combine(EditorScripts.Root(), "schema", "legacy-names.json")));
        var sources = oldForms["previousSourceHashes"].AsObject().Select(pair => (string)pair.Value);
        static string Sha(string text) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(text)));
        string previous = Sha(string.Join("\n", sources.Append(Sha(overlay))));
        string json = BtlFrontJson.Serialize(doc).Replace(current.Fingerprint, previous);
        Assert.Equal(StageJson.ToNamed(doc), StageJson.ToNamed(BtlFrontJson.Parse(json, current)));
        var changed = new SchemaContext(basis.Schema.WithOverlays(new[] { overlay.Replace("string", "ushort") }));
        Assert.Throws<InvalidDataException>(() => BtlFrontJson.Parse(json, changed));
    }

    [Fact]
    public void Conflicting_packed_and_split_names_are_rejected()
    {
        const string input = """{"unit_roster":{"units":[{"info":{"level_and_formation":770,"unit_level":1}}]}}""";
        Assert.Throws<InvalidDataException>(() => StageJson.LoadJson(input, context: Context(true)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Named_and_numbered_documents_preserve_both_bytes_of_each_unit_word(bool editor)
    {
        var context = Context(editor);
        const string legacy = """{"version":1,"ai_info":{"agents":[{"agent_info":INFO}]}, "battle_info":{"reinforce_points":[{"faction_id":5}]}}""";
        const string current = """{"format_version":1,"unit_roster":{"units":[{"info":{"unit_uid":73,"unit_level":2,"formation_size_id":3,"facing":1,"move_points":8}}]},"deployment":{"deployment_points":[{"spawn_facing":5}]}}""";
        string[] inputs = {
            current,
            current.Replace("\"unit_roster\"", "\"ai_info\""),
            legacy.Replace("INFO", """{"agent_id":73,"stack_count":2,"unit_level":3,"val5":1,"move_points":8}"""),
            legacy.Replace("INFO", """{"agent_id":73,"stack_count":770,"val5":2049}""")
        };
        foreach (string input in inputs)
        {
            var notes = new List<string>();
            var doc = StageJson.LoadJson(input, notes: notes, context: context);
            Assert.Empty(notes);
            var rebuilt = FrontToBtl.Build(doc);
            Assert.True(rebuilt.Ok, string.Join("\n", rebuilt.Issues));
            var binary = BtlToFront.FromBytes(rebuilt.Bytes, context);
            Assert.False(binary.HasUnresolvedData);
            var numeric = StageJson.LoadJson(StageJson.ToFieldIds(doc), context: context);
            foreach (var result in new[] { doc, numeric, binary.Document })
            {
                var root = JsonNode.Parse(StageJson.ToNamed(result));
                var info = root["unit_roster"]["units"][0]["info"];
                Assert.Equal(1, (int)root["format_version"]);
                Assert.Equal(5, (int)root["deployment"]["deployment_points"][0]["spawn_facing"]);
                Assert.Equal(73, (int)info["unit_uid"]);
                Assert.Equal(2, (int)info["unit_level"]);
                Assert.Equal(3, (int)info["formation_size_id"]);
                Assert.Equal(1, (int)info["facing"]);
                Assert.Equal(8, (int)info["move_points"]);
            }
        }
    }

    [Theory]
    [InlineData(false, "4603728E599DDC55DF891B32422B806850CC4527FAD394D337A2D882E43513C5")]
    [InlineData(true, "A2F4732286D11985544F4A9CDDB1D37A7D7FE860BD34CD6BE8D171A4E90950E0")]
    public void Prior_builtin_front_fingerprints_require_the_corresponding_layout(bool editor, string old)
    {
        var ctx = Context(editor);
        var doc = StageJson.LoadJson("""{"format_version":1}""", context: ctx);
        var json = BtlFrontJson.Serialize(doc).Replace(ctx.Fingerprint, old);
        Assert.Contains(old, json);
        Assert.Equal(StageJson.ToNamed(doc), StageJson.ToNamed(BtlFrontJson.Parse(json, ctx)));
        Assert.Throws<InvalidDataException>(() => BtlFrontJson.Parse(json, Context(!editor)));
        Assert.Throws<InvalidDataException>(() => BtlFrontJson.Parse(json.Replace(old, new string('0', 64)), ctx));
    }
}
