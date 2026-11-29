local function form_input(ctx) return editor.modules.objects.form_input("unit",ctx.input) end
-- 页面的空值规则与局部修改工具不同：基础 struct 的空输入写为 0。
local forms=assert(editor.modules.unit_forms,"需要先加载 unit/配置表单.lua")
editor.resolve("unit",function(ctx) return game.units.index_at_cell(ctx.cell_index) end)
local function write(unit,input,cell)
  if cell~=nil then unit.cell_index=cell end
  unit:set_id(input.unit_uid or 0)
  unit:update {faction_slot=input.faction_slot or 0,unit_type_id=input.unit_type_id or 0,
    unit_level=input.unit_level or 0,formation_size_id=input.formation_size_id or 0,facing=input.facing or 0,move_points=input.move_points or 0,
    hp=input.hp or 0,max_hp=input.max_hp or 0,base_hp_percent=input.base_hp_percent or 0,upgrade_experience=input.upgrade_experience or 0}
  unit.objective_marker=input.objective_marker; unit.base_morale=input.base_morale; unit.morale_recovery_turns_remaining=input.morale_recovery_turns_remaining
  if input.can_evacuate~=nil then unit.can_evacuate=input.can_evacuate end
  if input.reinforcement_registration_turn~=nil or (input.__fields and input.__fields.reinforcement_turn) then
    unit.reinforcement_registration_turn=input.reinforcement_registration_turn
  end
end
editor.action("apply_unit",function(ctx)
  local unit=game.units.get(ctx.index); if not unit then return end
  if game.strategy.enabled() then game.strategy.prepare_uid(unit,form_input(ctx).unit_uid or 0) end
  write(unit,form_input(ctx))
  forms.write_all(unit,form_input(ctx))
end)
editor.action("place_unit",function(ctx)
  local input=form_input(ctx) or {}; local cell=ctx.cell_index or input.cell_index
  if cell==nil then return end
  input.unit_type_id=input.unit_type_id or 101
  local unit
  if game.strategy.enabled() or input.unit_uid==nil then
    unit=game.units.create_reserve()
    input.unit_uid=unit.unit_uid
  else unit=game.units.create() end
  write(unit,input,cell)
  forms.write_all(unit,input)
end)
editor.action("add_reserve_unit",function(ctx)
  local input=form_input(ctx) or {}
  local unit=game.units.create_reserve()
  input.unit_uid=unit.unit_uid
  input.unit_type_id=input.unit_type_id or 101
  input.max_hp=input.max_hp or input.hp or 100
  input.hp=input.hp or input.max_hp
  input.base_hp_percent=input.base_hp_percent or 100
  write(unit,input)
  forms.write_all(unit,input)
end)
editor.action("delete_unit",function(ctx)
  local index=ctx.index
  if index==nil and ctx.cell_index~=nil then index=game.units.index_at_cell(ctx.cell_index,true) end
  game.units.remove(index)
end)
