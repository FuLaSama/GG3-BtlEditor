using System.Text.Json.Nodes;
using BtlCore.Fb;
using BtlCore.Scripting;
using Xunit;

namespace BtlCore.Front.Tests;

public class PayloadCodecIdentityTests
{
    const string Actions = """
        editor.format.schema { id='identity', definition=[[
          table Root { rows:[PayloadRow] (id:30); }
          table PayloadRow { payload:[ubyte] (id:0); }
        ]] }
        editor.action('seed',function()
          editor.data.ensure_vector('/30','table')
          for i=0,2 do
            editor.data.append('/30')
            editor.data.ensure_vector('/30['..i..']/0','u8')
            editor.data.fill('/30['..i..']/0','u8',{0})
          end
          editor.format.write('A','/30[0]/0',10)
          editor.format.write('B','/30[1]/0',20)
        end)
        editor.action('readA',{get=function(ctx) return editor.format.read('A',ctx.value) end})
        editor.action('readB',{get=function(ctx) return editor.format.read('B',ctx.value) end})
        editor.action('move',function() editor.data.move('/30',0,2) end)
        editor.action('copy_during_write',function()
          editor.format.write('A','/30[2]/0',30)
          editor.clipboard.copy('row',editor.data.row('/30',2))
          editor.clipboard.paste('/30','row')
        end)
        editor.action('mismatched_in_same_transaction',function()
          editor.format.write('A','/30[2]/0',30)
          editor.format.write('B','/30[2]/0',31)
        end)
        editor.action('failed_move',function()
          editor.data.move('/30',0,2)
          error('cancel')
        end)
        """;

    static ScriptHost Host(string revision = "1")
    {
        var host = new ScriptHost();
        host.Execute(Actions, "identity.lua");
        host.Execute("editor.format.codec {id='A',revision='" + revision
            + "',decode=function(b) return b[1] end,encode=function(v) return {v} end}", "A.lua");
        host.Execute("editor.format.codec {id='B',revision='1',decode=function(b) return b[1] end,encode=function(v) return {v} end}", "B.lua");
        return host;
    }

    static ScriptHost Seed()
    {
        var host = Host();
        var basis = new SchemaContext(FbsSchema.LoadFromText("table Root {} root_type Root;"));
        host.Load(new BtlFrontDocument { Root = BtlFrontJson.NewTable(), Context = host.CreateSchemaContext(basis) });
        host.Run("seed", null);
        host.Document.Editing.ResetHistory();
        return host;
    }

    static BtlVector Rows(BtlFrontDocument doc) => (BtlVector)doc.Root.F[30];
    static BtlVector Payload(BtlFrontDocument doc, int index) => (BtlVector)((BtlTable)Rows(doc).V[index]).F[0];
    static object Read(ScriptHost host, string codec, int index) => host.CallGet("read" + codec,
        new ScriptArgs { Value = "/30[" + index + "]/0" });
    static string[] Uses(BtlFrontDocument doc) => doc.PayloadCodecUses.Select(use => use.Path + "=" + use.CodecId).ToArray();

    [Fact]
    public void Move_tracks_payload_identity_and_version_checks_through_history()
    {
        var host = Seed();
        host.Run("move", null);
        Assert.Equal(new[] { "/30[0]/0=B", "/30[2]/0=A" }, Uses(host.Document));
        Assert.Equal(20d, Read(host, "B", 0));
        Assert.Equal(10d, Read(host, "A", 2));
        var changed = Host("2"); changed.Load(host.Document);
        Assert.Contains("版本不匹配", Assert.Throws<FrontEditException>(() => Read(changed, "A", 2)).Message);
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(new[] { "/30[0]/0=A", "/30[1]/0=B" }, Uses(host.Document));
        Assert.True(host.Document.Editing.Redo());
        Assert.Equal(new[] { "/30[0]/0=B", "/30[2]/0=A" }, Uses(host.Document));
    }

    [Fact]
    public void Native_insert_remove_and_replacement_do_not_reuse_old_path_identity()
    {
        var host = Seed();
        host.Document.Editing.Execute(() => FrontEdit.Insert(Rows(host.Document), 0, BtlFrontJson.NewTable()));
        Assert.Equal(new[] { "/30[1]/0=A", "/30[2]/0=B" }, Uses(host.Document));
        host.Document.Editing.Execute(() => FrontEdit.RemoveAt(Rows(host.Document), 1));
        Assert.Equal(new[] { "/30[1]/0=B" }, Uses(host.Document));
        host.Document.Editing.Execute(() => ((BtlTable)Rows(host.Document).V[1]).F[0] = BtlFrontJson.NewVector("u8"));
        Assert.Empty(host.Document.PayloadCodecUses);
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(new[] { "/30[1]/0=B" }, Uses(host.Document));
    }

    [Fact]
    public void Clipboard_copy_in_same_transaction_keeps_codec_and_cannot_switch_codec()
    {
        var host = Seed();
        string before = BtlFrontJson.Serialize(host.Document);
        Assert.Throws<FrontEditException>(() => host.Run("mismatched_in_same_transaction", null));
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        host.Run("copy_during_write", null);
        Assert.Equal(4, host.Document.PayloadCodecUses.Count);
        Assert.Equal(30d, Read(host, "A", 3));
        var changed = Host("2"); changed.Load(host.Document);
        Assert.Throws<FrontEditException>(() => Read(changed, "A", 2));
        Assert.Throws<FrontEditException>(() => Read(changed, "A", 3));
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
    }

    [Fact]
    public void Working_json_and_document_clone_attach_legacy_paths_to_nodes()
    {
        var original = Seed();
        string json = BtlFrontJson.Serialize(original.Document);
        foreach (var doc in new[] { BtlFrontJson.CloneDocument(original.Document),
            BtlFrontJson.Parse(json, original.Document.Context) })
        {
            var host = Host(); host.Load(doc);
            host.Run("move", null);
            Assert.Equal(new[] { "/30[0]/0=B", "/30[2]/0=A" }, Uses(doc));
            Assert.Equal(20d, Read(host, "B", 0));
            var changed = Host("2"); changed.Load(doc);
            Assert.Throws<FrontEditException>(() => Read(changed, "A", 2));
            var built = FrontToBtl.Build(doc);
            Assert.True(built.Ok, string.Join(";", built.Issues));
            var withoutMetadata = BtlFrontJson.CloneDocument(doc);
            withoutMetadata.PayloadCodecUses = Array.Empty<PayloadCodecUse>();
            Assert.Equal(built.Bytes, FrontToBtl.Build(withoutMetadata).Bytes);
        }
        Assert.Equal(new[] { "/30[0]/0=A", "/30[1]/0=B" }, Uses(original.Document));
    }

    [Fact]
    public void Equal_bytes_with_different_codec_identities_are_not_a_history_no_op()
    {
        var host = Seed();
        FrontEdit.Fill(Payload(host.Document, 1), new object[] { (byte)10 });
        host.Document.Editing.ResetHistory();
        host.Document.Editing.Execute(() =>
        {
            var rows = Rows(host.Document);
            (rows.V[0], rows.V[1]) = (rows.V[1], rows.V[0]);
        });
        Assert.Equal(2, host.Document.Editing.HistoryCount);
        Assert.Equal(new[] { "/30[0]/0=B", "/30[1]/0=A" }, Uses(host.Document));
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(new[] { "/30[0]/0=A", "/30[1]/0=B" }, Uses(host.Document));
    }

    [Fact]
    public void Rollback_restores_identity_and_bad_legacy_metadata_is_rejected_without_partial_import()
    {
        var host = Seed();
        string before = BtlFrontJson.Serialize(host.Document);
        Assert.Throws<FrontEditException>(() => host.Run("failed_move", null));
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        var uses = host.Document.PayloadCodecUses.ToArray();
        Assert.Throws<InvalidDataException>(() => host.Document.PayloadCodecUses =
            new[] { uses[0], uses[1] with { Path = "/30[99]/0" } });
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        var json = JsonNode.Parse(before);
        json["interpretation"]["payload_codecs"][1]["Path"] = "/30[99]/0";
        Assert.Throws<InvalidDataException>(() => BtlFrontJson.Parse(json.ToJsonString(), host.Document.Context));
    }
}
