local model,bridge,data=editor.modules.objects,editor.internal,editor.data
local scalar=model.scalar
local provinces=model.collection{path="/5/6",label="省份",fields={
  anchor_cell_index=scalar("/0","i16",true),owner_faction_slot=scalar("/1","u16"),is_active=scalar("/2","bool"),
  spy_block_turns_remaining=scalar("/3","u8"),misdirection_turns_remaining=scalar("/4","u8"),
}}
local garrisons=model.collection{path="/6/3",label="驻军",fields={province_anchor_cell_index=scalar("/0","i16",true),member_unit_uids=model.array("/1","u16")}}
local strategic_fields={legion_research_level=scalar("/7","u8"),strategy_group_id=scalar("/8","u16"),strategic_ai_style=scalar("/9","u8"),
  diplomacy_group_id=scalar("/4/7","u16"),legion_research_progress=scalar("/4/20","u16"),war_entry_notice_turn=scalar("/4/10","u16"),cards_played_this_strategic_turn=scalar("/4/1","u16")}
local function faction_settings(index,input)
  input=model.form_input("strategy_faction",input)
  local f=game.factions.get(index)
  if not f then model.fail("请选择一个军团") end
  local row=bridge.anchor(data.row("/4/0",index))
  if not bridge.exists(row,"/4") and input.diplomacy_group_id==nil and
      (input.legion_research_progress~=nil or input.war_entry_notice_turn~=nil or input.cards_played_this_strategic_turn~=nil) then
    model.fail("原图沿用外部军团配置的外交分组。首次建立势力状态时，请一并选择外交分组。")
  end
  for _,key in ipairs({"gold_balance","industry_balance","gold_income_multiplier","industry_income_multiplier"}) do
    if input[key]~=nil and f[key]~=input[key] then f[key]=input[key] end
  end
  for key,field in pairs(strategic_fields) do
    if field.get(row)~=input[key] then field.set(row,input[key]) end
  end
end
local function province(index)
  local row=provinces.get(index)
  if not row then model.fail("请选择一个省份") end
  return row
end
local function ensure_owner(id)
  if id and id~=0 and not game.factions.by_id(id) then model.fail("本关没有势力槽 "..id) end
end
local function write(p,input)
  input=model.form_input("province",input)
  if input.owner_faction_slot~=p.owner_faction_slot then ensure_owner(input.owner_faction_slot) end
  p.owner_faction_slot=input.owner_faction_slot; p.is_active=input.is_active
  p.spy_block_turns_remaining=input.spy_block_turns_remaining; p.misdirection_turns_remaining=input.misdirection_turns_remaining
end
game.strategy={
  prepare_uid=function(unit,id)
    local old=unit.unit_uid
    if id==old then return end
    for other in game.units.each() do
      if other.index~=unit.index and (other.unit_uid==id or other.unit_uid==old) then model.fail("部队 UID 重复，无法移交驻军引用") end
    end
    if old~=nil then bridge.strategy_relink_unit(old,id) end
    if id>=(data.get("/6/2") or 0) then data.set("/6/2","u16",id+1) end
  end,
  set_faction=faction_settings,
  enabled=function() return data.get("/5/5")==true end,
  enable=bridge.strategy_enable,
  at=bridge.strategy_at, assign=bridge.strategy_assign,
  has_label=bridge.strategy_has_label, set_label=bridge.strategy_label,
  set_garrison=bridge.strategy_garrison, resize=bridge.strategy_resize,
  add=function(anchor,input)
    bridge.strategy_add(anchor)
    if input then write(province(provinces.count()-1),input) end
  end,
  update=function(index,input)
    input=model.form_input("province",input)
    local p=province(index)
    if input.anchor_cell_index~=nil and input.anchor_cell_index~=(p.anchor_cell_index or 0) then bridge.strategy_rename(p.anchor_cell_index or 0,input.anchor_cell_index) end
    write(p,input)
  end,
  remove=function(index) bridge.strategy_remove(province(index).anchor_cell_index or 0) end,
  garrison_anchor=function(index)
    local group=garrisons.get(index)
    if group then return group.province_anchor_cell_index or 0 end
  end,
}
