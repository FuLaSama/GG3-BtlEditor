local model,bridge,data=editor.modules.objects,editor.internal,editor.data
local layout={"u16","u16","u8","u8","u8","u8","u32","u32","f32","f32","f32","u32","u16","i16"}
local function scalar(path,kind,readonly) return model.scalar(path,kind,readonly,layout) end
local control_flag=scalar("/0.3","u8")
local colors={r=model.packed("/0.11",24,255,nil,layout),g=model.packed("/0.11",16,255,nil,layout),
  b=model.packed("/0.11",8,255,nil,layout),a=model.packed("/0.11",0,255,nil,layout)}
-- 文件从低位起存 R、G、B、A；color 保留旧版脚本的打包顺序。
local tint={r=colors.a,g=colors.b,b=colors.g,a=colors.r}
local fields={
  map_color_abgr={get=function(a) return model.proxy(a,"势力底色",tint) end,
    set=function(a,value) model.update(model.proxy(a,"势力底色",tint),value) end},
  faction_slot=scalar("/0.0","u16",true),country_id=scalar("/0.1","u16"),camp_id=scalar("/0.2","u8"),
  gold_balance=scalar("/0.6","u32"),industry_balance=scalar("/0.7","u32"),gold_income_multiplier=scalar("/0.8","f32"),
  industry_income_multiplier=scalar("/0.9","f32"),unit_hp_multiplier=scalar("/0.10","f32"),survival_rule=scalar("/0.4","u8"),
  skip_in_turn_order=scalar("/0.5","u8"),unknown_at_32=scalar("/0.12","u16"),
  linked_cell_index_plus_one=scalar("/0.13",function() return model.wide_cells() and "u16" or "i16" end),
  legion_research_level=model.scalar("/7","u8"),strategy_group_id=model.scalar("/8","u16"),strategic_ai_style=model.scalar("/9","u8"),
  branch_tech_levels=model.array("/1","u8"),
  control_flag=control_flag,
  is_ai={get=function(a) return (control_flag.get(a) or 0)~=0 end,
    set=function(a,value)
      if type(value)~="boolean" then model.fail("is_ai 需要 true 或 false") end
      control_flag.set(a,value and 1 or 0)
    end},
  color={get=function(a) return model.proxy(a,"颜色",colors) end,set=function(a,values)
    if type(values)~="table" then model.fail("color 需要 {r=..., g=..., b=..., a=...}") end
    model.update(model.proxy(a,"颜色",colors),values)
  end},
}
local relations={faction_id=model.scalar("/0","u16"),items=model.array("/1","u16")}
local countries=model.collection {path="/4/1",label="势力国家关系",fields=relations}
local links=model.collection {path="/4/3",label="势力关联",fields=relations}
local factions
local function assign_id(faction,id)
  model.integer(id,65535,"势力 ID")
  for other in factions.each() do
    if other.index~=faction.index and other.id==id then model.fail("势力 ID 已存在："..id) end
  end
  bridge.set(bridge.anchor(data.row("/4/0",faction.index)),"/0.0","u16",id,layout)
end
local function rename_id(faction,id)
  model.integer(id,65535,"势力 ID")
  local old=faction.faction_slot
  if old==id then return end
  -- 先检查身份歧义，避免给某一行改号时抢走另一行的引用。
  for other in factions.each() do
    if other.index~=faction.index then
      if other.id==id then model.fail("势力 ID 已存在："..id) end
      if old~=nil and other.id==old then model.fail("原势力 ID 被多行共用，无法确定引用归属："..old) end
    end
  end
  local updates={}
  local function reference(path)
    if data.get(path)==old and old~=nil then
      updates[#updates+1]=function() data.set(path,"u16",id) end
    end
  end
  local function rows(path,visit)
    for index=0,data.count(path)-1 do visit(data.row(path,index)) end
  end
  for _,path in ipairs({"/4/1","/4/3"}) do rows(path,function(row) reference(row.."/0") end) end
  -- 只更新已确认的势力引用。国家 ID、增援点朝向、格号和 UID 不随势力编号改变。
  for unit in game.units.each() do
    if old~=nil and unit.faction_slot==old then updates[#updates+1]=function() unit.faction_slot=id end end
  end
  for event in game.cell_states.each() do
    local building=event.building
    if building~=nil and old~=nil and building.owner_faction_slot==old then
      updates[#updates+1]=function() building.owner_faction_slot=id end
    end
  end
  rows("/4/0",function(row) rows(row.."/5",function(target) reference(target.."/0") end) end)
  rows("/5/6",function(row) reference(row.."/1") end)
  for _,path in ipairs({"/8/1","/8/2","/8/6"}) do rows(path,function(row) reference(row.."/0") end) end
  for _,path in ipairs({"/8/5","/8/6"}) do
    rows(path,function(row) rows(row.."/1",function(entry) reference(entry.."/2") end) end)
  end
  assign_id(faction,id)
  for _,update in ipairs(updates) do update() end
end
factions=model.collection {
  path="/4/0",label="势力",fields=fields,
  methods={set_id=rename_id},
  prepare=function(a) bridge.ensure(a,"/0",layout) end,
  initialize=function(object)
    local next_id=data.get("/5/5")==true and 1 or 0
    for faction in factions.each() do
      if faction.index~=object.index then next_id=math.max(next_id,(faction.faction_slot or 0)+1) end
    end
    -- 新行尚无身份；不能把默认的 0 当作已有势力执行引用迁移。
    assign_id(object,next_id)
    object:update {country_id=1,camp_id=1,is_ai=false,survival_rule=0,skip_in_turn_order=0,gold_balance=100,industry_balance=0,
      gold_income_multiplier=1,industry_income_multiplier=1,unit_hp_multiplier=1,color={r=255,g=255,b=255,a=255},
      alignment_2=0,config_id=0,general_flag=1,config_ref=1}
  end,
  after_create=function(faction)
    if data.get("/5/5")==true then return end
    if bridge.declares_field("FactionInfo","faction_cards") then countries.create {faction_id=faction.faction_slot,items={}} end
    if bridge.declares_field("FactionInfo","faction_limits") then links.create {faction_id=faction.faction_slot,items={}} end
  end,
  before_remove=function(faction)
    local id=faction.faction_slot
    if data.get("/5/5")==true then
      for i=0,data.count("/5/6")-1 do
        if data.get(data.row("/5/6",i).."/1")==id then model.fail("该军团仍拥有省份，请先更改归属") end
      end
      for unit in game.units.each() do
        if unit.faction_slot==id then model.fail("该军团仍有部队，请先转属或移除部队") end
      end
    end
    for _,related in ipairs({countries,links}) do related.remove_where(function(row) return row.faction_id==id end) end
  end,
  after_move=function(faction,_,to)
    for _,related in ipairs({countries,links}) do
      for row in related.each() do
        if row.faction_id==faction.faction_slot then related.move(row.index,math.min(to,related.count()-1)); break end
      end
    end
  end,
  api={
    by_id=function(id) for faction in factions.each() do if faction.faction_slot==id then return faction end end end,
    selected=function(ctx)
      if ctx.faction_index~=nil then return factions.get(ctx.faction_index) end
      local unit=game.units.selected(ctx)
      return unit and factions.by_id(unit.faction_slot) or nil
    end,
  },
}
game.factions=factions
