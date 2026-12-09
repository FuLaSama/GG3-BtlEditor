-- XML 字段绑定只访问具名对象；读取缓存只保存普通值。
local function selected(ctx)
  local width,height=game.map.width or 0,game.map.height or 0
  if ctx.cell_index==nil or ctx.cell_index<0 or ctx.cell_index>=width*height then return nil end
  return game.map.cell_at_index(ctx.cell_index)
end
editor.resolve("cell",function(ctx) return selected(ctx) and ctx.cell_index or nil end)
editor.resolve("event",function(ctx) return game.cell_states.index_at_cell(ctx.cell_index) end)
editor.action("ui_evacuation",{
  get=function(ctx) if selected(ctx) then return game.mission.evacuation_at(ctx.cell_index) end end,
  set=function(ctx) if selected(ctx) then game.mission.set_evacuation(ctx.cell_index,ctx.value or 0) end end,
})
editor.action("ui_target_marker",{
  get=function(ctx)
    if not selected(ctx) then return nil end
    -- 游戏依次加载同格记录，最后一条决定任务标记。
    local event=game.cell_states.get(game.cell_states.index_at_cell(ctx.cell_index,nil,true))
    if event then return event.objective_marker end
  end,
  set=function(ctx)
    if not selected(ctx) then return end
    local event=game.cell_states.get(game.cell_states.index_at_cell(ctx.cell_index,nil,true))
    if not event then
      if (ctx.value or 0)==0 then return end
      event=game.cell_states.create {cell_index=ctx.cell_index}
    end
    event.objective_marker=ctx.value
  end,
})
-- 地块附加记录不限于建筑/工事；空地的起火等配置也放在这里。
-- 打开详情不写入，仅首次明确修改时创建最小记录。
editor.action("ensure_cell_event",function(ctx)
  local cell=selected(ctx)
  if not cell then error("请先在地图上选择有效地块") end
  if game.cell_states.index_at_cell(cell.index)==nil then game.cell_states.create {cell_index=cell.index} end
end)
local function object_action(name,object,property)
  editor.action(name,{
    get=function() return object[property] end,
    set=function(ctx) object[property]=ctx.value end,
  })
end
object_action("ui_fog",game.mission,"fog")
for _,property in ipairs({"left_margin","top_margin","play_width","play_height"}) do
  object_action("ui_"..property,game.map,property)
end
for _,property in ipairs({"playable","sea","climate","variant"}) do
  local key=property
  editor.action("ui_"..key,{
    get=function(ctx) local cell=selected(ctx); if cell then return cell[key] end end,
    set=function(ctx) local cell=selected(ctx); if cell then cell[key]=ctx.value end end,
  })
end
local function attributes(ctx)
  local cell=selected(ctx); if not cell then return {} end
  local cache_key="game.ui.attributes."..ctx.cell_index
  if ctx.cache[cache_key] then return ctx.cache[cache_key] end
  local values={}
  for _,name in ipairs({"main","secondary","decor"}) do
    local layer=cell[name]; local entry={}
    if layer.present then
      for _,property in ipairs({"id","variant","dx","dy"}) do entry[property]=layer[property] end
    end
    values[name]=entry
  end
  ctx.cache[cache_key]=values
  return values
end
for _,name in ipairs({"main","secondary","decor"}) do
  for _,property in ipairs({"id","variant","dx","dy"}) do
    local layer,key=name,property
    editor.action("ui_"..layer.."_"..key,{
      get=function(ctx) return (attributes(ctx)[layer] or {})[key] end,
      set=function(ctx)
        local cell=selected(ctx); if cell and cell[layer].present then cell[layer][key]=ctx.value or 0 end
      end,
    })
  end
end
editor.action("move_faction_up",function(ctx)
  if ctx.index~=nil and ctx.index>0 then game.factions.move(ctx.index,ctx.index-1) end
end)
editor.action("move_faction_down",function(ctx)
  if ctx.index~=nil and ctx.index<game.factions.count()-1 then game.factions.move(ctx.index,ctx.index+1) end
end)
