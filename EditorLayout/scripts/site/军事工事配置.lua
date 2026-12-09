local function form_input(ctx) return editor.modules.objects.form_input("fort",ctx.input) end
-- 工事是事件的可选具名子对象。
local function selected_fort(ctx) return game.cell_states.index_at_cell(ctx.cell_index,"fortification",true) end
editor.resolve("fortification",selected_fort)
editor.resolve("fort",selected_fort)
local function write(event,input,place)
  if input.city_name_text_id~=nil or not place and (not input.__fields or input.__fields.city_name_text_id) then
    event.city_name_text_id=input.city_name_text_id
  end
  event.fortification={}
  event.fortification.fort_type_id=input.fort_type_id
  event.fortification.sprite_facing=input.sprite_facing
end
editor.action("apply_fort",function(ctx)
  local event=game.cell_states.get(ctx.index); if event then write(event,form_input(ctx)) end
end)
editor.action("place_fort",function(ctx)
  write(game.cell_states.for_new_landmark(ctx.cell_index or form_input(ctx).cell_index,"fortification"),form_input(ctx),true)
end)
editor.action("delete_fort",function(ctx) game.cell_states.remove_component(ctx.index,"fortification") end)
editor.action("delete_event",function(ctx) game.cell_states.remove(ctx.index) end)
