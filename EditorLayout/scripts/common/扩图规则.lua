-- 扩图中的实体保留、删除和坐标重映射规则；紧凑地形存储交给公共实现。
local function n0(value) return value or 0 end
editor.modules.map_resize=function(options)
  options=options or {}
  local left,right,up,down=n0(options.left),n0(options.right),n0(options.up),n0(options.down)
  for _,value in ipairs({left,right,up,down}) do
    assert(type(value)=="number" and value==value and value%1==0,"扩图边界需要整数")
  end
  if left==0 and right==0 and up==0 and down==0 then return end
  local old_w,old_h=n0(game.map.width),n0(game.map.height)
  if old_w<=0 or old_h<=0 then return end
  local new_w,new_h=old_w+left+right,old_h+up+down
  if not editor.internal.can_resize_terrain(new_w,new_h) then return end
  game.strategy.resize(old_w,old_h,left,up,new_w,new_h)
  editor.internal.resize_terrain(left,up,new_w,new_h)
  local old_total,new_total=old_w*old_h,new_w*new_h
  local function remap(index) return editor.remap_cell(index,old_w,left,up,new_w,new_h) end

  local maximum=editor.modules.objects.cell_maximum()
  local function mission_cell(index)
    if index<0 or index>=old_total then return index end
    local mapped=remap(index)
    if mapped and mapped>maximum then error("扩图后的战役目标或撤离点格号超过 "..maximum) end
    return mapped
  end
  local exits=game.mission.evacuation_cells
  if exits then
    local moved={}
    for _,raw in ipairs(exits) do
      local mapped=mission_cell(raw>=0 and raw or -raw-1)
      if mapped~=nil then moved[#moved+1]=raw>=0 and mapped or -mapped-1 end
    end
    game.mission.evacuation_cells=moved
  end
  for target in game.objectives.each() do
    if target.objective_type==1 or target.objective_type==9 or target.objective_type==11 then
      local index=n0(target.objective_value)
      local mapped=mission_cell(index)
      if mapped==nil then error("裁剪将移除任务目标格 "..index.."，请先调整关卡目标") end
      if mapped~=index then target.objective_value=mapped end
    end
  end

  game.units.ensure()
  local last_unit={}
  for unit in game.units.each() do
    local c=n0(unit.cell_index)
    if c>=0 and c<old_total then last_unit[c+1]=unit.index end
  end
  for index=game.units.count()-1,0,-1 do
    local unit=game.units.get(index)
    local c=n0(unit.cell_index)
    if c>=0 and c<old_total then
      local mapped=last_unit[c+1]==index and remap(c) or nil
      if mapped==nil then game.units.remove(unit) else unit.cell_index=mapped end
    elseif c>=0 and c<new_total then game.units.remove(unit) end
  end

  game.cell_states.ensure()
  local last_building,last_fort={},{}
  for event in game.cell_states.each() do
    local c=n0(event.cell_index)
    if c>=0 and c<old_total then
      if event:is_building() then last_building[c+1]=event.index end
      if event:is_fort() then last_fort[c+1]=event.index end
    end
  end
  for index=game.cell_states.count()-1,0,-1 do
    local event=game.cell_states.get(index)
    local c=n0(event.cell_index)
    if event:is_building() or event:is_fort() then
      local keep=c>=0 and c<old_total and (last_building[c+1]==index or last_fort[c+1]==index)
      local mapped=keep and remap(c) or nil
      if mapped==nil then game.cell_states.remove(event) else event.cell_index=mapped end
    else
      local mapped=remap(c)
      if mapped~=nil then event.cell_index=mapped
      elseif c>=0 and c<old_total and n0(event.objective_marker)~=0 then game.cell_states.remove(event) end
    end
  end
  for index=game.deployment_points.count()-1,0,-1 do
    local point=game.deployment_points.get(index)
    local mapped=remap(n0(point.cell_index))
    if mapped==nil then game.deployment_points.remove(point) else point.cell_index=mapped end
  end
end
