-- XML 整份表单保存的空值规则，独立于工具的局部更新。
local configs={
  ai_behavior={enabled="ai_behavior",fields={ai_style="ai_behavior_ai_style",score_bias="ai_behavior_score_bias",target_cell_index="ai_behavior_target_cell_index",
    movement_restriction="ai_behavior_movement_restriction",guard_radius="ai_behavior_guard_radius",target_unit_uid="ai_behavior_target_unit_uid",guard_cell_index="ai_behavior_guard_cell_index"}},
  general={enabled="general",fields={general_id="general_id",is_appointed="is_appointed",promotion_level_id="promotion_level_id",badge_item_id="badge_item_id"}},
  special_unit={enabled="special_unit",fields={special_unit_id="special_unit_special_unit_id",level="special_unit_level",hp="special_unit_hp",max_hp="special_unit_max_hp",base_hp_percent="special_unit_base_hp_percent",promotion_flags="special_unit_promotion_flags"}},
}
local forms={}
function forms.write_all(unit,input)
  input=editor.modules.objects.form_input("unit",input)
  for _,name in ipairs({"ai_behavior","general","special_unit"}) do
    local spec=configs[name]
    if not input[spec.enabled] then unit:clear(name)
    else
      local config=unit:ensure(name)
      for property,key in pairs(spec.fields) do
        local present=input.__fields and input.__fields[key]
        if present or input[key]~=nil or (input.__fields==nil and key~="badge_item_id") then
          config[property]=input[key]
        end
      end
    end
  end
end
editor.modules.unit_forms=forms
