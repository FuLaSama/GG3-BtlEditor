using BtlCore.Fb;
using BtlCore.Scripting;
using Xunit;

namespace BtlCore.Front.Tests;

public class ObjectLifecycleTests
{
    static ScriptHost Host(string code)
    {
        var layout = LayoutLoader.Load(Path.Combine(EditorScripts.Root(), "EditorLayout"), null);
        Assert.True(layout.Ok, string.Join("; ", layout.Errors));
        var host = new ScriptHost();
        host.ConfigureFields(layout.Bundle.Fields);
        foreach (var script in layout.Bundle.Scripts) host.Execute(script.Text, script.Name);
        host.Execute(code, "object-lifecycle-tests.lua");
        // 保留旧版的 /4/1、/4/3 关系表定义，同时使用当前对象库的研究覆盖。
        host.Load(new BtlFrontDocument
        {
            Context = host.CreateSchemaContext(EditorScripts.LegacyContext),
            Root = BtlFrontJson.NewTable()
        });
        return host;
    }

    [Fact]
    public void Faction_rename_updates_known_references_and_preserves_non_faction_ids()
    {
        var host = Host("""
            editor.action('seed',function()
              game.factions.create(); game.factions.create()
              game.units.create {faction=0,type_id=101}
              game.units.create {faction=1,type_id=101}
              game.events.create {cell_index=0,building={flag=0,owner=0,type_id=7}}
              game.events.create {cell_index=1,building={flag=1}}
              for _,path in ipairs({'/4/0[1]/5[0]/0','/8/1[0]/0','/8/2[0]/0',
                  '/8/6[0]/0','/8/5[0]/1[0]/2','/8/6[0]/1[0]/2'}) do
                editor.data.set(path,'u16',0)
              end
              -- 这些相同数值分别表示格号、朝向、国家、未知数据，不是势力引用。
              editor.data.set('/8/0[0]/0','i16',0)
              editor.data.set('/8/5[0]/0','i16',0)
              editor.data.set('/8/5[0]/1[0]/1','i16',0)
              editor.data.set('/3/1[0]/1','u8',0)
              editor.data.set('/4/0[0]/0.1','u16',0)
              editor.data.set('/4/0[0]/99','u16',0)
            end)
            editor.action('rename',function() game.factions.get(0):set_id(9) end)
            editor.action('verify',{get=function()
              assert(game.factions.get(0).id==9 and game.factions.get(1).id==1)
              assert(game.units.get(0).faction==9 and game.units.get(1).faction==1)
              assert(game.events.get(0).building.flag==9 and game.events.get(0).building.owner==0)
              assert(game.events.get(1).building.flag==1)
              for _,path in ipairs({'/4/1[0]/0','/4/3[0]/0','/4/0[1]/5[0]/0','/8/1[0]/0',
                  '/8/2[0]/0','/8/6[0]/0','/8/5[0]/1[0]/2','/8/6[0]/1[0]/2'}) do
                assert(editor.data.get(path)==9,path)
              end
              for _,path in ipairs({'/8/0[0]/0','/8/5[0]/0','/8/5[0]/1[0]/1','/3/1[0]/1',
                  '/4/0[0]/0.1','/4/0[0]/99'}) do assert(editor.data.get(path)==0,path) end
              return true
            end})
            """);
        host.Run("seed", null);
        host.Document.Editing.ResetHistory();
        string before = BtlFrontJson.Serialize(host.Document);
        host.Run("rename", null);
        Assert.Equal(true, host.CallGet("verify"));
        string renamed = BtlFrontJson.Serialize(host.Document);
        Assert.Equal(2, host.Document.Editing.HistoryCount);
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        Assert.True(host.Document.Editing.Redo());
        Assert.Equal(renamed, BtlFrontJson.Serialize(host.Document));
        Assert.Equal(true, host.CallGet("verify"));
    }

    [Fact]
    public void Faction_rename_then_move_and_remove_cleans_its_related_rows()
    {
        var host = Host("""
            editor.action('seed',function() for i=1,3 do game.factions.create() end end)
            editor.action('edit',function()
              local faction=game.factions.get(0)
              faction:set_id(9)
              game.factions.move(faction.index,2)
              assert(faction.index==2 and faction.id==9)
              game.factions.remove(faction)
              for _,path in ipairs({'/4/1','/4/3'}) do
                assert(editor.data.count(path)==2)
                for i=0,1 do assert(editor.data.get(editor.data.row(path,i)..'/0')==i+1) end
              end
            end)
            """);
        host.Run("seed", null);
        string before = BtlFrontJson.Serialize(host.Document);
        host.Run("edit", null);
        Assert.Equal(2, host.Count("/4/0"));
        var built = FrontToBtl.Build(host.Document);
        Assert.True(built.Ok, string.Join("; ", built.Issues));
        var read = BtlToFront.FromBytes(built.Bytes, host.Document.Context);
        Assert.False(read.HasUnresolvedData);
        Assert.True(BtlFrontJson.ContentEquals(host.Document, read.Document));
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
    }

    [Fact]
    public void Faction_creation_does_not_rename_zero_references_and_conflicts_roll_back()
    {
        var host = Host("""
            editor.action('seed',function()
              game.factions.create()
              game.units.create {faction=0,type_id=101}
              game.events.create {cell_index=0,building={flag=0}}
              game.factions.create()
              assert(game.units.get(0).faction==0 and game.events.get(0).building.flag==0)
              assert(editor.data.get('/4/1[0]/0')==0 and editor.data.get('/4/1[1]/0')==1)
            end)
            editor.action('conflict',function()
              game.factions.get(0).gold=987
              game.factions.get(0):set_id(1)
            end)
            editor.action('ambiguous',function()
              editor.data.set('/4/0[1]/0.0','u16',0)
              game.factions.get(0):set_id(9)
            end)
            editor.action('invalid',function() game.factions.get(0):set_id(65536) end)
            editor.action('noop',function() game.factions.get(0):set_id(0) end)
            """);
        host.Run("seed", null);
        host.Document.Editing.ResetHistory();
        string before = BtlFrontJson.Serialize(host.Document);
        Assert.Contains("已存在", Assert.Throws<FrontEditException>(() => host.Run("conflict", null)).Message);
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        Assert.Contains("多行共用", Assert.Throws<FrontEditException>(() => host.Run("ambiguous", null)).Message);
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        Assert.Throws<FrontEditException>(() => host.Run("invalid", null));
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        host.Run("noop", null);
        Assert.Equal(1, host.Document.Editing.HistoryCount);
    }

    [Theory]
    [InlineData("all_units", 4)]
    [InlineData("faction_units", 2)]
    public void Unit_bulk_delete_uses_initial_targets_and_is_one_undo(string target, int removed)
    {
        var host = Host("""
            editor.action('seed',function()
              for i=0,3 do game.units.create {type_id=101,faction=i%2} end
            end)
            """ + "editor.tool {id='delete',title='delete',target='" + target + "',run=function(unit) game.units.remove(unit) end}");
        host.Run("seed", null);
        host.Document.Editing.ResetHistory();
        string before = BtlFrontJson.Serialize(host.Document);
        var args = target == "faction_units" ? new ScriptArgs { Input = new() { ["faction"] = 0 } } : null;
        Assert.Equal(removed, host.RunTool("delete", args));
        Assert.Equal(4 - removed, host.Count("/6/0"));
        Assert.Equal(2, host.Document.Editing.HistoryCount);
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        Assert.True(host.Document.Editing.Redo());
        Assert.Equal(4 - removed, host.Count("/6/0"));
    }

    [Fact]
    public void Faction_bulk_delete_cleans_all_initial_related_rows()
    {
        var host = Host("""
            editor.action('seed',function() for i=1,4 do game.factions.create() end end)
            editor.tool {id='delete',title='delete',target='all_factions',run=function(f) game.factions.remove(f) end}
            """);
        host.Run("seed", null);
        string before = BtlFrontJson.Serialize(host.Document);
        Assert.Equal(4, host.RunTool("delete"));
        foreach (string path in new[] { "/4/0", "/4/1", "/4/3" }) Assert.Equal(0, host.Count(path));
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
    }

    [Fact]
    public void Bulk_targets_survive_moves_skip_deleted_rows_and_ignore_new_rows()
    {
        var host = Host("""
            editor.action('seed',function()
              for i=1,4 do local u=game.units.create {type_id=101}; u:set_id(i) end
            end)
            editor.tool {id='mutate',title='mutate',target='all_units',run=function(unit)
              assert(unit.hp==0,'a target was visited twice')
              unit.hp=unit.agent_id*10
              if unit.agent_id==1 then
                game.units.remove(1) -- 初始第二个目标已经删除，应跳过。
                game.units.create {type_id=101} -- 新目标不加入本批次。
                game.units.move(0,3) -- 当前目标移到末尾，也不能重复访问。
              end
            end}
            editor.action('verify',{get=function()
              assert(game.units.count()==4)
              assert(game.units.get(0).agent_id==3 and game.units.get(0).hp==30)
              assert(game.units.get(1).agent_id==4 and game.units.get(1).hp==40)
              assert(game.units.get(2).agent_id==5 and game.units.get(2).hp==0)
              assert(game.units.get(3).agent_id==1 and game.units.get(3).hp==10)
              return true
            end})
            """);
        host.Run("seed", null);
        string before = BtlFrontJson.Serialize(host.Document);
        Assert.Equal(3, host.RunTool("mutate"));
        Assert.Equal(true, host.CallGet("verify"));
        Assert.True(host.Document.Editing.Undo());
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
    }

    [Fact]
    public void Filtered_batch_keeps_initial_members_even_if_earlier_callback_changes_faction()
    {
        var host = Host("""
            editor.action('seed',function()
              for i=0,2 do local u=game.units.create {type_id=101,faction=i==2 and 2 or 1}; u:set_id(i+1) end
            end)
            editor.tool {id='visit',title='visit',target='faction_units',run=function(unit)
              if unit.agent_id==1 then
                game.units.get(1).faction=2
                game.units.get(2).faction=1
              end
              unit.hp=77
            end}
            editor.action('verify',{get=function()
              assert(game.units.get(0).hp==77 and game.units.get(1).hp==77 and game.units.get(2).hp==0)
              return true
            end})
            """);
        host.Run("seed", null);
        Assert.Equal(2, host.RunTool("visit", new ScriptArgs { Input = new() { ["faction"] = 1 } }));
        Assert.Equal(true, host.CallGet("verify"));
    }

    [Fact]
    public void Snapshot_iterator_cannot_escape_the_call_and_failed_batch_restores_all_changes()
    {
        var host = Host("""
            local saved
            editor.action('seed',function()
              for i=1,3 do local unit=game.units.create {type_id=101}; unit:set_id(i) end
            end)
            editor.action('capture',function() saved=game.units.each_snapshot() end)
            editor.action('expired',function() saved() end)
            editor.tool {id='fail',title='fail',target='all_units',run=function(unit)
              if unit.agent_id==1 then
                game.units.remove(unit)
                game.units.create {type_id=102}
              else error('cancel batch') end
            end}
            """);
        host.Run("seed", null);
        host.Document.Editing.ResetHistory();
        string before = BtlFrontJson.Serialize(host.Document);
        host.Run("capture", null);
        Assert.Contains("失效", Assert.Throws<FrontEditException>(() => host.Run("expired", null)).Message);
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        Assert.Contains("cancel batch", Assert.Throws<FrontEditException>(() => host.RunTool("fail")).Message);
        Assert.Equal(before, BtlFrontJson.Serialize(host.Document));
        Assert.Equal(1, host.Document.Editing.HistoryCount);
    }
}
