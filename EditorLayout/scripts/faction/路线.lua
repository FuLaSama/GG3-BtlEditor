local function form_input(ctx) return editor.modules.objects.form_input("group",ctx.input) end
-- 路线对象自动处理格子数组的类型。
local function write(route,input) route.group_id=input.group_id; route.member_unit_uids=input.member_unit_uids end
editor.action("add_route",function(ctx) write(game.script_unit_groups.create(),form_input(ctx)) end)
editor.action("set_route",function(ctx)
  local route=game.script_unit_groups.get(ctx.index); if route then write(route,form_input(ctx)) end
end)
editor.action("delete_route",function(ctx) game.script_unit_groups.remove(ctx.index) end)
