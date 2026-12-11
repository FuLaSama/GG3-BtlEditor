local model,bridge=editor.modules.objects,editor.internal
local scalar=model.scalar
-- 条目存的是有符号的格号。修改一格时保留其他出口的位置和顺序。
local function cell_storage() return model.wide_cells() and "i32" or "i16" end
local exits=model.array("/5/1",cell_storage)
local function exit_cell(raw) return raw>=0 and raw or -raw-1 end
local function evacuation_at(cell)
  local values=exits.get(editor.root()) or {}
  for i=#values,1,-1 do
    local raw=values[i]
    if exit_cell(raw)==cell then return raw>=0 and 1 or 2 end
  end
  return 0
end
local function set_evacuation(cell,mode)
  model.integer(cell,model.cell_maximum(),"撤离格号")
  if cell>=(game.map.width or 0)*(game.map.height or 0) then model.fail("撤离格号超出地图") end
  model.integer(mode,2,"撤离标记")
  local root=editor.root()
  local values=exits.get(root) or {}
  local encoded=mode==1 and cell or -cell-1
  local found,changed=false,false
  local result={}
  for _,raw in ipairs(values) do
    if exit_cell(raw)~=cell then result[#result+1]=raw
    else
      if mode~=0 and not found then result[#result+1]=encoded end
      changed=changed or mode==0 or found or raw~=encoded
      found=true
    end
  end
  if not found and mode~=0 then result[#result+1]=encoded; changed=true end
  if changed then exits.set(root,result) end
end
game.mission=model.singleton("关卡",{
  turn_limit=scalar("/2/1","u16"),
  encoded_evacuation_cells=exits,
  full_visibility=scalar("/1/4","bool"),
  fog={get=function(a) local value=bridge.get(a,"/1/4"); return not (value==true or value==1) end,
    set=function(a,value)
      if type(value)~="boolean" then model.fail("fog 需要 true 或 false") end
      bridge.set(a,"/1/4","bool",not value)
    end},
},{evacuation_at=evacuation_at,set_evacuation=set_evacuation})
game.objectives=model.collection {path="/2/0",label="关卡目标",fields={
  objective_type=scalar("/0","u16"),objective_value=scalar("/1",cell_storage),deadline_turn=scalar("/2","u16"),name_text_id=scalar("/3","u16"),completion_status=scalar("/4","u8"),
}}
game.deployment_points=model.collection {path="/3/1",label="增援点",fields={
  cell_index=scalar("/0",cell_storage),spawn_facing=scalar("/1","u8"),force_navy_only=scalar("/2","bool"),allowed_unit_branch=scalar("/3","u8"),
}}
game.weather_periods=model.collection {path="/9/0",label="天气",fields={
  weather_type=scalar("/0","u8"),start_turn=scalar("/1","u16"),duration_turns=scalar("/2","u16"),
}}
game.script_unit_groups=model.collection {path="/6/1",label="路线",fields={group_id=scalar("/0","u16"),member_unit_uids=model.array("/1","u16")}}

-- 旧工具仍可使用原集合名。
game.stage=game.mission
game.targets=game.objectives
game.reinforcements=game.deployment_points
game.weather=game.weather_periods
game.routes=game.script_unit_groups
