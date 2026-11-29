-- 复制完整事件，以便保留建筑/工事的未知参数。
editor.action("copy_landmarks",function(ctx)
  local cell=ctx.cell_index or 0
  game.cell_states.copy(game.cell_states.index_at_cell(cell,"building"),"bldg")
  game.cell_states.copy(game.cell_states.index_at_cell(cell,"fortification"),"fortification")
end)
editor.action("paste_landmarks",function(ctx)
  local cell=ctx.cell_index or 0; game.cell_states.remove_landmarks(cell)
  for _,key in ipairs({"bldg","fortification"}) do
    if editor.clipboard.has(key) then game.cell_states.paste(key).cell_index=cell end
  end
end)
