local strategy=game.strategy
editor.action("strategy_faction",function(ctx) strategy.set_faction(ctx.index,ctx.input) end)
editor.action("strategy_enabled",{get=strategy.enabled,set=function(ctx) strategy.enable(ctx.value) end})
editor.action("strategy_cell_anchor",{
  get=function(ctx) if ctx.cell_index and ctx.cell_index>=0 then return strategy.at(ctx.cell_index) end end,
  set=function(ctx) strategy.assign(ctx.cell_index,ctx.value or -1) end,
})
editor.action("strategy_cell_label",{
  get=function(ctx) return ctx.cell_index~=nil and ctx.cell_index>=0 and strategy.has_label(ctx.cell_index) end,
  set=function(ctx) strategy.set_label(ctx.cell_index,ctx.value) end,
})
editor.action("strategy_add_here",function(ctx) strategy.add(ctx.cell_index) end)
editor.action("strategy_stroke",function(ctx) strategy.assign(ctx.input.cells,editor.modules.objects.form_input("province",ctx.input).anchor_cell_index) end)
editor.action("strategy_add",function(ctx) strategy.add(editor.modules.objects.form_input("province",ctx.input).anchor_cell_index or ctx.cell_index,ctx.input) end)
editor.action("strategy_update",function(ctx) strategy.update(ctx.index,ctx.input) end)
editor.action("strategy_delete",function(ctx) strategy.remove(ctx.index) end)
editor.action("strategy_members",function(ctx)
  local input=editor.modules.objects.form_input("garrison",ctx.input)
  local anchor=strategy.garrison_anchor(ctx.index)
  if input.province_anchor_cell_index~=nil and input.province_anchor_cell_index~=anchor then error("修改省份锚点请在省份列表保存。要设置另一省的名单，使用「按锚点设置名单」。") end
  strategy.set_garrison(anchor,input.member_unit_uids or {})
end)
editor.action("strategy_add_garrison",function(ctx)
  local input=editor.modules.objects.form_input("garrison",ctx.input)
  strategy.set_garrison(input.province_anchor_cell_index or ctx.cell_index,input.member_unit_uids or {})
end)
