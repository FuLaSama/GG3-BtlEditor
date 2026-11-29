local function form_input(ctx) return editor.modules.objects.form_input("building",ctx.input) end
-- 建筑的字段布局与类型由事件对象负责。
editor.resolve("building",function(ctx) return game.cell_states.index_at_cell(ctx.cell_index,"building",true) end)
local function write(event,input,place)
  event.building={owner_faction_slot=input.owner_faction_slot or 0,building_type_id=input.building_type_id or 0,sprite_mode=input.sprite_mode or 0,
    sprite_variant=input.sprite_variant or 0,offset_x=input.offset_x or 0,offset_y=input.offset_y or 0}
  if place then event:prepare_building() end
  if not place or input.spawn_facing~=nil then event.building.spawn_facing=input.spawn_facing end
  local changed=input.__changed or {}
  if changed.city_name_text_id or input.city_name_text_id~=nil then event.city_name_text_id=input.city_name_text_id end
  if input.capture_reward and (place or not input.__changed or changed.capture_reward or changed.reward_code or changed.amount) then
    if input.reward_code==nil or input.amount==nil then error("请填写占领奖励的类型和数量") end
    event.building.capture_reward={reward_code=input.reward_code,amount=input.amount}
  elseif not input.capture_reward and (changed.capture_reward or input.capture_reward==false and not input.__changed) then
    event.building:clear("capture_reward")
  end
end
editor.action("apply_building",function(ctx)
  local event=game.cell_states.get(ctx.index); if event then write(event,form_input(ctx),false) end
end)
editor.action("place_building",function(ctx)
  local event=game.cell_states.for_new_landmark(ctx.cell_index or form_input(ctx).cell_index,"building")
  write(event,form_input(ctx),true)
end)
editor.action("delete_building",function(ctx) game.cell_states.remove_component(ctx.index,"building") end)
