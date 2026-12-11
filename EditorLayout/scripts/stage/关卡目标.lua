local function form_input(ctx) return editor.modules.objects.form_input("objective",ctx.input) end
-- 关卡目标：使用具名集合和对象，空值仍删除对应字段。
local function write(target,input)
  target.objective_type=input.objective_type; target.objective_value=input.objective_value; target.deadline_turn=input.deadline_turn
  target.name_text_id=input.name_text_id; target.completion_status=input.completion_status
end
editor.action("add_target",function(ctx) write(game.objectives.create(),form_input(ctx)) end)
editor.action("update_target",function(ctx)
  local target=game.objectives.get(ctx.index); if target then write(target,form_input(ctx)) end
end)
editor.action("delete_target",function(ctx) game.objectives.remove(ctx.index) end)
editor.action("move_target_up",function(ctx)
  if ctx.index and ctx.index>0 then game.objectives.move(ctx.index,ctx.index-1) end
end)
editor.action("move_target_down",function(ctx)
  if ctx.index and ctx.index+1<game.objectives.count() then game.objectives.move(ctx.index,ctx.index+1) end
end)

local function selected_cell(ctx)
  if not game.map.try_cell_at_index(ctx.cell_index) then error("请先点选一个地图格") end
  local model=editor.modules.objects
  return model.integer(ctx.cell_index,model.cell_maximum(),"目标或增援格号")
end
editor.action("campaign_selected_cell",{get=function(ctx) return ctx.cell_index end})
local function add_map_target(ctx,kind)
  local cell=selected_cell(ctx)
  if kind~=1 and game.objectives.count()==0 then error("请先添加主要目标，再添加占领或守住指定格的附加目标") end
  game.objectives.create {objective_type=kind,objective_value=cell}
end
editor.action("add_arrival_at_cell",function(ctx) add_map_target(ctx,1) end)
editor.action("add_capture_at_cell",function(ctx) add_map_target(ctx,9) end)
editor.action("add_hold_at_cell",function(ctx) add_map_target(ctx,11) end)
editor.action("add_deployment_at_cell",function(ctx)
  local cell=selected_cell(ctx)
  for point in game.deployment_points.each() do if (point.cell_index or 0)==cell then return end end
  game.deployment_points.create {cell_index=cell}
end)
