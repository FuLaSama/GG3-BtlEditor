-- 公共对象构造与扩展入口；这里不保存部队、势力等业务字段。
local bridge, data = editor.internal, editor.data
local model = {}
local function fail(message) error(message, 3) end
model.fail = fail
-- 内置页面的旧表单参数在动作入口按所属表单迁移。
local previous_inputs={
  province={anchor="anchor_cell_index",owner="owner_faction_slot",active="is_active",spy="spy_block_turns_remaining",misdirection="misdirection_turns_remaining"},
  garrison={anchor="province_anchor_cell_index",members="member_unit_uids"},
  strategy_faction={gold="gold_balance",industry="industry_balance",income="gold_income_multiplier",output="industry_income_multiplier",research="legion_research_level",policy="strategy_group_id",ai="strategic_ai_style",diplo="diplomacy_group_id",progress="legion_research_progress",entry="war_entry_notice_turn",played="cards_played_this_strategic_turn"},
  faction={id="faction_slot",country="country_id",camp="camp_id",val5="survival_rule",align1="skip_in_turn_order",gold="gold_balance",tech="industry_balance",income="gold_income_multiplier",damage="industry_income_multiplier",hp="unit_hp_multiplier",align2="unknown_at_32",config_id="linked_cell_index_plus_one",general_flag="legion_research_level",config_ref="strategy_group_id"},
  group={flag="group_id",cells="member_unit_uids"},
  objective={type="objective_type",value="objective_value",param1="deadline_turn",param2="name_text_id",flag="completion_status"},
  point={cell="cell_index",faction="spawn_facing",is_key="force_navy_only",flag="allowed_unit_branch"},
  weather={type="weather_type",start="start_turn",duration="duration_turns"},
  building={cell="cell_index",reward_type="reward_code",reward_amount="amount",flag="owner_faction_slot",type="building_type_id",city_name="city_name_text_id",extra="sprite_mode",owner="sprite_variant",dx="offset_x",dy="offset_y",field6="spawn_facing"},
  fort={cell="cell_index",fort_id="fort_type_id",field1="city_name_text_id",field3="sprite_facing"},
  unit={cell="cell_index",unit="unit_type_id",faction="faction_slot",agent="unit_uid",stack="formation_size_id",level="unit_level",play_mode="objective_marker",ai_target="base_morale",faction_extra="morale_recovery_turns_remaining",mobility="move_points",direction="facing",val8="base_hp_percent",val9="upgrade_experience",behavior="ai_behavior",behavior_0="ai_behavior_ai_style",behavior_id="ai_behavior_score_bias",behavior_2="ai_behavior_target_cell_index",behavior_radius="ai_behavior_movement_restriction",behavior_4="ai_behavior_guard_radius",behavior_center="ai_behavior_target_unit_uid",behavior_6="ai_behavior_guard_cell_index",general_active="is_appointed",general_param2="promotion_level_id",general_medal="badge_item_id",ex="special_unit",ex_id="special_unit_special_unit_id",ex_hp="special_unit_hp",ex_max_hp="special_unit_max_hp",ex_1="special_unit_level",ex_4="special_unit_base_hp_percent",ex_5="special_unit_promotion_flags",reinforcement_turn="reinforcement_registration_turn"},
}
function model.form_input(kind,input)
  if not input then return {} end
  local function migrate(values)
    if not values then return end
    for old,current in pairs(previous_inputs[kind]) do
      if values[old]~=nil then
        if values[current]==nil then values[current]=values[old] end
        values[old]=nil
      end
    end
  end
  migrate(input); migrate(input.__fields); migrate(input.__changed)
  return input
end

function model.integer(value, maximum, label)
  if type(value) ~= "number" or value ~= value or value < 0 or value > maximum or value % 1 ~= 0 then
    fail(label .. "需要 0 到 " .. maximum .. " 的整数")
  end
  return value
end
function model.scalar(path, kind, readonly, layout)
  return {get=function(a) return bridge.get(a,path) end, set=function(a,value)
    if readonly then fail("这个属性只读") end
    bridge.set(a,path,type(kind)=="function" and kind(a) or kind,value,layout)
  end}
end
function model.wide_cells() return bridge.get(editor.root(),"/0")==2 end
function model.cell_maximum() return model.wide_cells() and 65534 or 32767 end
function model.named(id, readonly)
  return {get=function(a) return bridge.field_get(a,id) end, set=function(a,value)
    if readonly then fail("这个属性只读") end
    bridge.field_set(a,id,value)
  end}
end
function model.packed(path, shift, default, label, layout)
  local mask = editor.lshift(255,shift)
  return {get=function(a)
    local word=bridge.get(a,path)
    if word~=nil then return editor.band(editor.rshift(word,shift),255) end
  end, set=function(a,value)
    model.integer(value,255,label or "属性")
    local word=bridge.get(a,path) or default or 0
    word=editor.bor(editor.band(word,editor.bxor(4294967295,mask)),editor.lshift(value,shift))
    bridge.set(a,path,shift>8 and "u32" or (default~=nil and "u32" or "u16"),word,layout)
  end}
end
function model.array(path,kind)
  return {get=function(a) if bridge.exists(a,path) then return bridge.array_get(a,path) end end,
    set=function(a,values)
      local storage=type(kind)=="function" and kind(a) or kind
      if values==nil then bridge.set(a,path,storage,nil) else bridge.array_set(a,path,storage,values) end
    end}
end
function model.update(object,values)
  if type(values)~="table" then fail("update 需要属性表，请使用 object:update {hp=10}") end
  for key,value in pairs(values) do object[key]=value end
end
local previous_names={
  ["地图"]={left_margin="playable_left",top_margin="playable_top",play_width="playable_width",play_height="playable_height"},
  ["图层"]={id="terrain_id",variant="sprite_variant",dx="offset_x",dy="offset_y"},
  ["部队"]={faction="faction_slot",agent_id="unit_uid",type_id="unit_type_id",level="unit_level",stack="formation_size_id",direction="facing",mobility="move_points",parameter_8="base_hp_percent",parameter_9="upgrade_experience",play_mode="objective_marker",ai_target="base_morale",faction_extra="morale_recovery_turns_remaining",reinforcement_turn="reinforcement_registration_turn",behavior="ai_behavior",special="special_unit"},
  ["部队行为"]={parameter_0="ai_style",id="score_bias",parameter_2="target_cell_index",radius="movement_restriction",parameter_4="guard_radius",center_cell="target_unit_uid",parameter_6="guard_cell_index"},
  ["将领"]={id="general_id",active="is_appointed",parameter_2="promotion_level_id",medal="badge_item_id"},
  ["特种配置"]={id="special_unit_id",parameter_1="level",parameter_4="base_hp_percent",parameter_5="promotion_flags"},
  ["事件"]={parameter_1="city_name_text_id",target_marker="objective_marker",fort="fortification"},
  ["建筑"]={flag="owner_faction_slot",type_id="building_type_id",extra="sprite_mode",owner="sprite_variant",dx="offset_x",dy="offset_y",parameter_6="spawn_facing"},
  ["占领奖励"]={type="reward_code"},
  ["工事"]={id="fort_type_id",parameter_3="sprite_facing"},
  ["势力"]={id="faction_slot",country="country_id",camp="camp_id",gold="gold_balance",tech="industry_balance",income_multiplier="gold_income_multiplier",damage_multiplier="industry_income_multiplier",hp_multiplier="unit_hp_multiplier",parameter_5="survival_rule",alignment_1="skip_in_turn_order",alignment_2="unknown_at_32",config_id="linked_cell_index_plus_one",general_flag="legion_research_level",config_ref="strategy_group_id",branch_levels="branch_tech_levels",tint="map_color_abgr"},
  ["关卡"]={round_limit="turn_limit",evacuation_cells="encoded_evacuation_cells"},
  ["关卡目标"]={type="objective_type",value="objective_value",param1="deadline_turn",param2="name_text_id",flag="completion_status"},
  ["增援点"]={cell="cell_index",faction="spawn_facing",is_key="force_navy_only",flag="allowed_unit_branch"},
  ["天气"]={type="weather_type",start="start_turn",duration="duration_turns"},
  ["路线"]={flag="group_id",cells="member_unit_uids"},
  ["省份"]={anchor="anchor_cell_index",owner="owner_faction_slot",active="is_active",spy="spy_block_turns_remaining",misdirection="misdirection_turns_remaining"},
  ["驻军"]={anchor="province_anchor_cell_index",members="member_unit_uids"},
}
function model.proxy(anchor,label,fields,methods)
  local previous=previous_names[label] or {}
  local object={}
  local defaults={update=model.update}
  function defaults.ensure(self,name,values)
    name=fields[name] and name or previous[name] or name
    if not fields[name] or not fields[name].optional then fail("ensure 只用于可选配置："..tostring(name)) end
    if self[name]==nil then self[name]={} end
    local config=self[name]
    if values~=nil then config:update(values) end
    return config
  end
  function defaults.clear(self,name)
    name=fields[name] and name or previous[name] or name
    if not fields[name] or not fields[name].optional then fail("clear 只用于可选配置："..tostring(name)) end
    self[name]=nil
  end
  return setmetatable(object,{
    __index=function(_,key)
      bridge.check_context(anchor)
    key=fields[key] and key or previous[key] or key
      if fields[key] then return fields[key].get(anchor) end
      local method=methods and methods[key] or defaults[key]
      if method then return function(receiver,...)
        if receiver~=object then fail("请使用对象:"..tostring(key).."(...) 调用方法") end
        bridge.check_context(anchor)
        return method(receiver,...)
      end end
      fail(label.."没有属性「"..tostring(key).."」")
    end,
    __newindex=function(_,key,value)
      bridge.check_context(anchor)
    key=fields[key] and key or previous[key] or key
      if not fields[key] then fail(label.."没有属性「"..tostring(key).."」") end
      local ok,message=pcall(fields[key].set,anchor,value)
      if not ok then fail(label.."."..tostring(key).."："..tostring(message)) end
    end,__metatable="game object",
  })
end
function model.optional(id,label,fields,prepare)
  return {optional=true,
    get=function(a) if bridge.field_get(a,id) then return model.proxy(a,label,fields) end end,
    set=function(a,values)
      if values==nil then bridge.field_set(a,id,false); return end
      if type(values)~="table" then fail(label.."需要属性表或 nil") end
      bridge.field_set(a,id,true)
      if prepare then prepare(a) end
      model.update(model.proxy(a,label,fields),values)
    end}
end

---构造表向量集合。methods 使用 function(self, ...)；api 中是集合的点调用函数。
function model.collection(options)
  bridge.check_registration()
  local path,label=assert(options.path),assert(options.label)
  assert(type(path)=="string" and path:sub(1,1)=="/","集合需要完整数字路径")
  assert(type(label)=="string" and label~="","集合需要名称")
  local allowed={path=true,label=true,fields=true,methods=true,api=true,prepare=true,initialize=true,
    after_create=true,before_remove=true,after_move=true,matches=true}
  for key in pairs(options) do if not allowed[key] then fail("未知集合选项："..tostring(key)) end end
  local fields,methods={},{}
  local reserved={index=true,update=true,ensure=true,clear=true}
  for key,value in pairs(options.fields or {}) do
    assert(type(key)=="string" and key~="" and not reserved[key],"属性名为空或保留名："..tostring(key))
    assert(type(value)=="table" and type(value.get)=="function" and type(value.set)=="function","属性描述需要 get 和 set")
    fields[key]=value
  end
  for key,value in pairs(options.methods or {}) do
    assert(type(key)=="string" and key~="" and not reserved[key] and not fields[key],"方法名为空、保留名或与属性冲突："..tostring(key))
    assert(type(value)=="function","对象方法需要函数")
    methods[key]=value
  end
  local result={}
  fields.index={get=function(a) return bridge.index(path,a) end,set=function() fail("行下标只读") end}
  function result.ensure() data.ensure_vector(path,"table") end
  function result.count() return data.count(path) end
  function result.get(index)
    if index==nil then return nil end
    local anchor=bridge.anchor(data.row(path,index))
    if anchor~=nil then return model.proxy(anchor,label,fields,methods) end
  end
  function result.create(values)
    result.ensure()
    local index=data.append(path)
    if options.prepare then options.prepare(bridge.anchor(data.row(path,index))) end
    local object=result.get(index)
    if options.initialize then options.initialize(object) end
    if values~=nil then object:update(values) end
    if options.after_create then options.after_create(object) end
    return object
  end
  function result.remove(index)
    if type(index)=="table" then index=index.index end
    local object=result.get(index)
    if object==nil then return end
    if options.before_remove then options.before_remove(object) end
    data.remove(path,object.index)
  end
  function result.move(from,to)
    if from==nil or to==nil or from==to then return end
    local object=result.get(from)
    data.move(path,from,to)
    if options.after_move then options.after_move(object,from,to) end
  end
  function result.each(filter)
    local token=editor.root()
    local index,count=-1,result.count()
    return function()
      bridge.check_context(token)
      while index+1<count do
        index=index+1
        local object=result.get(index)
        local matches=object~=nil
        if matches and filter~=nil then
          if type(filter)=="function" then matches=filter(object)
          elseif options.matches then matches=options.matches(object,filter)
          else fail("each 的筛选条件需要函数") end
        end
        if matches then return object end
      end
    end
  end
  function result.all(filter)
    local objects={}
    for object in result.each(filter) do objects[#objects+1]=object end
    return objects
  end
  -- 固定调用开始时符合条件的节点身份。新增不加入，删除跳过，移动不重复。
  function result.each_snapshot(filter)
    local token,anchors=editor.root(),{}
    for object in result.each(filter) do
      anchors[#anchors+1]=bridge.anchor(data.row(path,object.index))
    end
    local index=0
    return function()
      bridge.check_context(token)
      while index<#anchors do
        index=index+1
        local anchor=anchors[index]
        if bridge.try_index(path,anchor)~=nil then
          return model.proxy(anchor,label,fields,methods)
        end
      end
    end
  end
  function result.remove_where(predicate)
    assert(type(predicate)=="function","remove_where 需要筛选函数")
    local selected=result.all(predicate) -- 先筛选，再倒序删除，使用本集合的关联清理规则。
    for index=#selected,1,-1 do result.remove(selected[index]) end
    return #selected
  end
  function result.copy(index,key)
    if type(index)=="table" then index=index.index end
    if index==nil then editor.clipboard.clear(key) else editor.clipboard.copy(key,data.row(path,index)) end
  end
  function result.paste(key) return result.get(editor.clipboard.paste(path,key)) end
  local function available(name)
    if type(name)~="string" or name=="" or fields[name] or methods[name] or name=="update" or name=="ensure" or name=="clear" then
      fail("属性或方法名为空或已使用："..tostring(name))
    end
  end
  function result.define_field(name,descriptor)
    bridge.check_registration(); available(name)
    if type(descriptor)~="table" or type(descriptor.get)~="function" or type(descriptor.set)~="function" then
      fail("属性描述需要 get 和 set 函数")
    end
    fields[name]=descriptor
  end
  function result.define_method(name,method)
    bridge.check_registration(); available(name)
    assert(type(method)=="function","方法需要函数")
    methods[name]=method
  end
  for key,method in pairs(options.api or {}) do
    if result[key]~=nil then fail("集合方法名已使用："..tostring(key)) end
    result[key]=method
  end
  return result
end
function model.singleton(label,fields,methods)
  bridge.check_registration()
  local previous=previous_names[label] or {}
  return setmetatable({}, {
    __index=function(_,key)
      if methods and methods[key] then return methods[key] end
    key=fields[key] and key or previous[key] or key
      if not fields[key] then fail(label.."没有属性「"..tostring(key).."」") end
      return fields[key].get(editor.root())
    end,
    __newindex=function(_,key,value) model.proxy(editor.root(),label,fields)[key]=value end,
    __metatable="game collection",
  })
end
editor.modules.objects=model
