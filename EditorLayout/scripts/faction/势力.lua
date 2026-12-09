local function form_input(ctx)
  local input=ctx.input or {}
  if input.id~=nil or input.country~=nil then input.__legacy_color=true end
  return editor.modules.objects.form_input("faction",input)
end
-- 颜色、结构体、关系行的操作由公共对象层统一处理。
local fields={country_id=true,camp_id=true,survival_rule=true,skip_in_turn_order=true,
  gold_balance=true,industry_balance=true,gold_income_multiplier=true,industry_income_multiplier=true,unit_hp_multiplier=true,
  unknown_at_32=true,linked_cell_index_plus_one=true}
local optional_fields={legion_research_level=true,strategy_group_id=true,strategic_ai_style=true}
local function control_flag(value)
  return value==true and 1 or value or 0
end
local function patch(faction,input)
  for key in pairs(input.__changed) do
    if key=="faction_slot" then faction:set_id(input.faction_slot or 0)
    elseif key=="is_ai" then faction.control_flag=control_flag(input.is_ai)
    elseif key=="r" or key=="g" or key=="b" or key=="a" then faction.map_color_abgr[key]=input[key] or (key=="a" and 255 or 0)
    elseif optional_fields[key] then faction[key]=input[key]
    elseif fields[key] then
      local value=input[key]
      if value==nil then
        value=(key=="gold_income_multiplier" or key=="industry_income_multiplier" or key=="unit_hp_multiplier") and 1 or 0
      end
      faction[key]=value
    end
  end
end
local function write(faction,input)
  faction:set_id(input.faction_slot or 0)
  faction:update {country_id=input.country_id or 0,camp_id=input.camp_id or 0,control_flag=control_flag(input.is_ai),
    survival_rule=input.survival_rule or 0,skip_in_turn_order=input.skip_in_turn_order or 0,gold_balance=input.gold_balance or 0,industry_balance=input.industry_balance or 0,
    gold_income_multiplier=input.gold_income_multiplier or 1,industry_income_multiplier=input.industry_income_multiplier or 1,unit_hp_multiplier=input.unit_hp_multiplier or 1,
    unknown_at_32=input.unknown_at_32 or 0,linked_cell_index_plus_one=input.linked_cell_index_plus_one or 0}
  if input.r~=nil or input.g~=nil or input.b~=nil or input.a~=nil then
    faction[input.__legacy_color and "color" or "map_color_abgr"]={r=input.r or 0,g=input.g or 0,b=input.b or 0,a=input.a or 255}
  end
  faction.legion_research_level=input.legion_research_level; faction.strategy_group_id=input.strategy_group_id
  if input.strategic_ai_style~=nil then faction.strategic_ai_style=input.strategic_ai_style end
end
local function write_technology(faction,input)
  local keys={"infantry_level","armor_level","artillery_level","navy_level","air_level"}
  local levels=nil
  for i,key in ipairs(keys) do
    if (input.__changed and input.__changed[key]) or (not input.__changed and input[key]~=nil) then
      levels=levels or faction.branch_tech_levels or {}
      for j=#levels+1,5 do levels[j]=0 end
      levels[i]=input[key] or 0
    end
  end
  if levels then faction.branch_tech_levels=levels end
end
editor.action("apply_faction",function(ctx)
  local faction=game.factions.get(ctx.index)
  if not faction then return end
  local input=form_input(ctx)
  if input.__changed then patch(faction,input) else write(faction,input) end
  write_technology(faction,input)
end)
editor.action("add_faction",function() game.factions.create() end)
editor.action("delete_faction",function(ctx) game.factions.remove(ctx.index) end)
editor.action("move_faction",function(ctx) game.factions.move(form_input(ctx).from,form_input(ctx).to) end)
