local model,bridge,data=editor.modules.objects,editor.internal,editor.data
local named=model.named
local events
events=model.collection {
  path="/5/0",label="事件",
  fields={
    cell_index=named("cell_state.cell_index"),city_name_text_id=named("cell_state.city_name_text_id"),
    objective_marker=model.scalar("/2","u8"),
    building=model.optional("building","建筑",{
      owner_faction_slot=named("building.owner_faction_slot"),building_type_id=named("building.building_type_id"),sprite_mode=named("building.sprite_mode"),
      sprite_variant=named("building.sprite_variant"),offset_x=named("building.offset_x"),offset_y=named("building.offset_y"),spawn_facing=named("building.spawn_facing"),
      capture_reward=model.optional("building.capture_reward","占领奖励",{
        reward_code=named("building.capture_reward.reward_code"),amount=named("building.capture_reward.amount"),
      }),
    },function(a) bridge.field_set(a,"building.info",true) end),
    fortification=model.optional("fortification","工事",{fort_type_id=named("fortification.fort_type_id"),sprite_facing=named("fortification.sprite_facing")}),
  },
  methods={
    prepare_building=function(event)
      local anchor=bridge.anchor(data.row("/5/0",event.index))
      local path=bridge.field_path("building")
      bridge.ensure(anchor,path.."/2"); bridge.ensure(anchor,path.."/4")
    end,
    -- 保留原扩图识别条件，通过目录属性取得位置；空配置组仍按脚本事件处理。
    is_building=function(event) local b=event.building; return b~=nil and b.flag~=nil end,
    is_fort=function(event) local f=event.fortification; return f~=nil and (f.fort_type_id~=nil or f.sprite_facing~=nil) end,
  },
  api={
    index_at_cell=function(cell,kind,last)
      if kind=="building" then return bridge.index_at_cell("/5/0",bridge.field_path("cell_state.cell_index"),cell,last,bridge.field_path("building"),nil,0) end
      if kind=="fortification" or kind=="fort" then return bridge.index_at_cell("/5/0",bridge.field_path("cell_state.cell_index"),cell,last,bridge.field_path("fortification"),nil,0) end
      if kind==nil then return bridge.index_at_cell("/5/0",bridge.field_path("cell_state.cell_index"),cell,last,nil,nil,0) end
    end,
    for_new_landmark=function(cell,kind)
      if cell==nil then model.fail("请先选择放置地标的格子") end
      if events.index_at_cell(cell,kind,true)~=nil then model.fail("此格已有同类地标，请使用「保存选中修改」") end
      return events.get(events.index_at_cell(cell,nil,true)) or events.create {cell_index=cell}
    end,
    remove_component=function(index,kind)
      local event=events.get(index)
      if not event then return end
      event:clear(kind)
      local anchor=bridge.anchor(data.row("/5/0",index))
      if bridge.row_empty_except(anchor,bridge.field_path("cell_state.cell_index")) then events.remove(index) end
    end,
    remove_landmarks=function(cell)
      return events.remove_where(function(event) return event.cell_index==cell and (event.building~=nil or event.fortification~=nil) end)
    end,
  },
}
game.cell_states=events

-- 旧工具仍可使用原集合名。
game.events=game.cell_states
