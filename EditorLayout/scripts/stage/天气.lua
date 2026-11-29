local function form_input(ctx) return editor.modules.objects.form_input("weather",ctx.input) end
-- 天气：旧页面的空输入仍按 0 保存。
local function write(weather,input)
  weather:update {weather_type=input.weather_type or 0,start_turn=input.start_turn or 0,duration_turns=input.duration_turns or 0}
end
editor.action("add_weather",function(ctx) write(game.weather_periods.create(),form_input(ctx)) end)
editor.action("update_weather",function(ctx)
  local weather=game.weather_periods.get(ctx.index); if weather then write(weather,form_input(ctx)) end
end)
editor.action("delete_weather",function(ctx) game.weather_periods.remove(ctx.index) end)
