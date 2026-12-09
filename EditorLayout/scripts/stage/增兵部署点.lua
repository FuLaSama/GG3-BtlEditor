local function form_input(ctx) return editor.modules.objects.form_input("point",ctx.input) end
-- 增援部署点：包括布尔值在内，未填写字段删槽，显式 false 保留槽位。
local function write(point,input)
  point.cell_index=input.cell_index; point.spawn_facing=input.spawn_facing; point.force_navy_only=input.force_navy_only; point.allowed_unit_branch=input.allowed_unit_branch
end
editor.action("add_reinforce",function(ctx) write(game.deployment_points.create(),form_input(ctx)) end)
editor.action("update_reinforce",function(ctx)
  local point=game.deployment_points.get(ctx.index); if point then write(point,form_input(ctx)) end
end)
editor.action("delete_reinforce",function(ctx) game.deployment_points.remove(ctx.index) end)
editor.action("add_cell_point",function(ctx)
  local input=form_input(ctx); input.cell_index=ctx.cell_index
  write(game.deployment_points.create(),input)
end)
editor.action("update_cell_point",function(ctx)
  local point=game.deployment_points.get(ctx.index)
  if point and point.cell_index==ctx.cell_index then
    local input=form_input(ctx); input.cell_index=ctx.cell_index; write(point,input)
  end
end)
