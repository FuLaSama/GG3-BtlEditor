local model,bridge,data=editor.modules.objects,editor.internal,editor.data
local named=model.named
local fields={
  cell_index=named("unit.cell_index"),faction_slot=named("unit.faction_slot"),unit_uid=named("unit.unit_uid",true),
  unit_type_id=named("unit.unit_type_id"),hp=named("unit.hp"),max_hp=named("unit.max_hp"),
  unit_level=named("unit.unit_level"),formation_size_id=named("unit.formation_size_id"),facing=named("unit.facing"),move_points=named("unit.move_points"),
  general_id=named("unit.general.general_id"),base_hp_percent=named("unit.base_hp_percent"),upgrade_experience=named("unit.upgrade_experience"),
  objective_marker=named("unit.objective_marker"),base_morale=named("unit.base_morale"),morale_recovery_turns_remaining=named("unit.morale_recovery_turns_remaining"),
  reinforcement_registration_turn=named("unit.reinforcement_registration_turn"),
  can_evacuate={
    get=function(a) return bridge.field_get(a,"unit.can_evacuate")==1 end,
    set=function(a,enabled)
      if type(enabled)~="boolean" then model.fail("撤离资格需要 true 或 false") end
      local bit=enabled and 1 or 0
      if (bridge.field_get(a,"unit.can_evacuate") or 0)~=bit then bridge.field_set(a,"unit.can_evacuate",bit) end
    end,
  },
  ai_behavior=model.optional("unit.ai_behavior","部队行为",{
    ai_style=named("unit.ai_behavior.ai_style"),score_bias=named("unit.ai_behavior.score_bias"),
    target_cell_index=named("unit.ai_behavior.target_cell_index"),movement_restriction=named("unit.ai_behavior.movement_restriction"),
    guard_radius=named("unit.ai_behavior.guard_radius"),target_unit_uid=named("unit.ai_behavior.target_unit_uid"),guard_cell_index=named("unit.ai_behavior.guard_cell_index"),
  }),
  general=model.optional("unit.general","将领",{
    general_id=named("unit.general.general_id"),is_appointed=named("unit.general.is_appointed"),promotion_level_id=named("unit.general.promotion_level_id"),badge_item_id=named("unit.general.badge_item_id"),
  }),
  special_unit=model.optional("unit.special_unit","特种配置",{
    special_unit_id=named("unit.special_unit.special_unit_id"),level=named("unit.special_unit.level"),hp=named("unit.special_unit.hp"),
    max_hp=named("unit.special_unit.max_hp"),base_hp_percent=named("unit.special_unit.base_hp_percent"),promotion_flags=named("unit.special_unit.promotion_flags"),
  }),
}
local units
units=model.collection {
  path="/6/0",label="部队",fields=fields,
  methods={
    heal=function(unit)
      if unit.max_hp==nil then model.fail("部队没有最大生命值") end
      unit.hp=unit.max_hp
    end,
    move=function(unit,x,y) unit.cell_index=game.map.cell(x,y).index end,
    set_id=function(unit,id) bridge.field_set(bridge.anchor(data.row("/6/0",unit.index)),"unit.unit_uid",id) end,
  },
  prepare=function(anchor)
    bridge.field_set(anchor,"unit.info",true)
    bridge.field_set(anchor,"unit.unit_uid",units.next_id())
  end,
  before_remove=function(unit)
    if unit.unit_uid~=nil and data.count("/6/3")>0 then bridge.strategy_relink_unit(unit.unit_uid,-1) end
  end,
  matches=function(unit,faction) return unit.faction_slot==faction end,
  api={
    create_reserve=function()
      local id=math.max(units.next_id(),data.get("/6/2") or 1)
      if id>=65535 then model.fail("没有可用于新增援部队及下一支部队的 UID") end
      local unit=units.create()
      unit:set_id(id)
      -- 老版工程把同一份 0xffff 读作无符号数。
      unit.cell_index=bridge.field_storage("unit.cell_index")=="u16" and 65535 or -1
      data.set("/6/2","u16",id+1)
      return unit
    end,
    index_at_cell=function(cell,last) return bridge.index_at_cell("/6/0",bridge.field_path("unit.cell_index"),cell,last) end,
    at_cell=function(cell) return units.get(units.index_at_cell(cell)) end,
    selected=function(ctx)
      if ctx.unit_index~=nil then return units.get(ctx.unit_index) end
      return units.at_cell(ctx.cell_index)
    end,
    next_id=function()
      local maximum=0
      for unit in units.each() do maximum=math.max(maximum,unit.unit_uid or 0) end
      return maximum+1
    end,
    remove_at_cell=function(cell) return units.remove_where(function(unit) return unit.cell_index==cell end) end,
  },
}
game.units=units
