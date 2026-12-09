-- 主层 46–48 的变种按原版 XML 的排列位置从 0 开始。每一位依次代表北、东北、东南、南、西南、西北。
local variants = {
  [46] = {1,1, 2,2, 4,4, 8,8, 16,16, 32,32},
  [47] = {9,9,9, 18,18,18, 36,36,36, 10,10,10, 20,20,20, 40,40,40, 17,17,17,
          34,34,34, 5,5,5, 3,3, 6,6, 12,12, 24,24, 48,48, 33,33},
  [48] = {21,21, 42,42, 19,11,38,22,13,44,26,25,52,50,41,37},
}
local sprite, opens = {}, {}
local bit = {1, 2, 4, 8, 16, 32}
local opposite = {4, 5, 6, 1, 2, 3}
for kind = 46, 48 do
  for position, mask in ipairs(variants[kind]) do
    if not sprite[mask] then sprite[mask] = {kind, position - 1} end
  end
end
for mask = 0, 63 do
  opens[mask] = {}
  for d = 1, 6 do opens[mask][d] = mask % (2 * bit[d]) >= bit[d] end
end

local colStep = {0, 1, 1, 0, -1, -1}
local evenStep = {-1, -1, 0, 1, 0, -1}
local oddStep  = {-1,  0, 1, 1, 1,  0}
local dx = {0, 69, 69, 0, -69, -69}
local dy = {-80, -40, 40, 80, 40, -40}

local function neighbors(index, width, height)
  local col, row = index % width, math.floor(index / width)
  local step = col % 2 == 0 and evenStep or oddStep
  local result = {}
  for d = 1, 6 do
    local x, y = col + colStep[d], row + step[d]
    if x >= 0 and x < width and y >= 0 and y < height then result[d] = y * width + x end
  end
  return result
end

-- 原图也有 (+66,+38) 等手调河口。以最近格心还原水格，仍配对时沿用原记录和偏移。
local function mouthTarget(index, x, y, width, height)
  if x == 0 and y == 0 then return index end
  local target, distance = index, x*x + y*y
  local adjacent = neighbors(index, width, height)
  for d = 1, 6 do
    local sx, sy = x - dx[d], y - dy[d]
    local squared = sx*sx + sy*sy
    if adjacent[d] and squared < distance then target, distance = adjacent[d], squared end
  end
  return target
end

local function scan(map)
  local width, height = map.width, map.height
  if not width or not height or width < 1 or height < 1 then error("当前关卡没有可处理的地图。", 0) end
  local root, read = editor.root(), editor.internal.cell_get
  -- 先看地形标志，再读带图层的格子，避免在征服大图上为每格构造 Lua 对象。
  local tiles, at = "terrain.cell_terrain_bits", editor.at
  local count = math.min(editor.count(tiles), width * height)
  local function water(index)
    return index ~= nil and (index >= count or at(tiles, index) % 1024 >= 512)
  end
  local rivers, byCell, mouths, existing, reserved = {}, {}, {}, {}, {}
  local function scanLayers(index)
    local word = at(tiles, index)
    if word % 4096 >= 2048 and word % 1024 < 512 then
      local kind = read(root, index, "id", "main")
      if variants[kind] then
        local variant = read(root, index, "variant", "main")
        local mask = variants[kind][variant + 1]
        if mask then
          local river = {index = index, old = mask, mask = 0, near = neighbors(index, width, height)}
          rivers[#rivers + 1], byCell[index] = river, river
        end
      end
    end
    if word % 2048 >= 1024 then
      local kind = read(root, index, "id", "decor")
      if kind == 49 then
        local facing = read(root, index, "variant", "decor")
        if facing < 6 then
          local target = mouthTarget(index, read(root, index, "dx", "decor"), read(root, index, "dy", "decor"), width, height)
          if water(target) then
            local mouth = {host = index, water = target, facing = facing + 1}
            mouths[#mouths + 1], existing[index] = mouth, mouth
          end
        end
      end
      if kind ~= 0 and not existing[index] then reserved[index] = true end
    end
  end
  for index = 0, count - 1 do
    if at(tiles, index) % 4096 >= 1024 then scanLayers(index) end
  end
  return {width = width, height = height, water = water, rivers = rivers, byCell = byCell,
          mouths = mouths, existing = existing, reserved = reserved}
end

local function component(river)
  while river.parent ~= river do
    river.parent = river.parent.parent
    river = river.parent
  end
  return river
end

local function cellLabel(index, width)
  return string.format("格 %d（列 %d，行 %d）", index, index % width, math.floor(index / width))
end

local function connect(grid)
  local rivers, byCell, water = grid.rivers, grid.byCell, grid.water
  local pointed, inferred = {}, {}
  for _, river in ipairs(rivers) do river.parent = river end
  for _, river in ipairs(rivers) do
    local sides = opens[river.old]
    for d = 1, 6 do
      local index = river.near[d]
      local other = byCell[index]
      if other then
        river.hasNeighbor = true
        if index > river.index then
          local back = opposite[d]
          if sides[d] and opens[other.old][back] then
            river.mask = river.mask + bit[d]
            other.mask = other.mask + bit[back]
            component(other).parent = component(river)
          else
            local links = (sides[d] or opens[other.old][back]) and pointed or inferred
            links[#links + 1] = {river, other, d}
          end
        end
      elseif sides[d] and (not index or water(index)) then
        river.mask = river.mask + bit[d]
      end
    end
  end
  for _, river in ipairs(rivers) do river.complete = river.old ~= 0 and river.mask == river.old end

  -- 先补一端已经指向对方的接缝，再连接相邻的未完成河段。两条已接好的河擦肩而过时保留原画法。
  -- 仅对新推断的边排除环路，避免弯道的三格互相接成小三角；原有双向环路已在上一轮保留。
  local blocked = {}
  for _, links in ipairs({pointed, inferred}) do
    for _, link in ipairs(links) do
      local a, b, d = link[1], link[2], link[3]
      if not (a.complete and b.complete) and component(a) ~= component(b) then
        local ma, mb = a.mask + bit[d], b.mask + bit[opposite[d]]
        if sprite[ma] and sprite[mb] then
          a.mask, b.mask = ma, mb
          component(b).parent = component(a)
        else
          blocked[#blocked + 1] = link
        end
      end
    end
  end
  for _, link in ipairs(blocked) do
    local a, b, d = link[1], link[2], link[3]
    if component(a) ~= component(b) then
      local junction = not sprite[a.mask + bit[d]] and a or b
      error(cellLabel(junction.index, grid.width) .. " 没有能同时接通这些格边的河流贴图。请将其中一支河道错开一格，再运行工具。", 0)
    end
  end

  for _, river in ipairs(rivers) do
    if not river.hasNeighbor then
      river.mask = river.old
    elseif not river.complete and sprite[river.mask] and sprite[river.mask][1] == 46 then
      -- 修复中的河尾可顺势入水。沿岸的中段和手工放好的单头保留；等角的两个水格交给画图者定向。
      local incoming = sprite[river.mask][2] / 2 + 1
      if byCell[river.near[incoming]] then
        local best, bestAngle = nil, 0
        for d = 1, 6 do
          if water(river.near[d]) then
            local delta = math.abs(d - incoming)
            local angle = math.min(delta, 6 - delta)
            if angle > bestAngle then best, bestAngle = d, angle
            elseif angle == bestAngle then best = nil end
          end
        end
        if best and bestAngle >= 2 then river.mask = river.mask + bit[best] end
      end
    end
  end
end

local function planMouths(grid)
  local byWater, waters = {}, {}
  for _, river in ipairs(grid.rivers) do
    for d = 1, 6 do
      local water = river.near[d]
      if opens[river.mask][d] and grid.water(water) then
        local outlets = byWater[water]
        if not outlets then
          outlets = {}
          byWater[water], waters[#waters + 1] = outlets, water
        end
        local facing = opposite[d]
        outlets[facing] = {water = water, river = river.index, facing = facing}
      end
    end
  end
  local owner = {}
  for _, mouth in ipairs(grid.mouths) do
    local outlets = byWater[mouth.water]
    local outlet = outlets and outlets[mouth.facing]
    if outlet and (not outlet.host or mouth.host == outlet.water) then
      if outlet.host then owner[outlet.host] = nil end
      outlet.host, owner[mouth.host] = mouth.host, outlet
    end
  end
  local function candidates(outlet)
    if outlet.candidates then return outlet.candidates end
    local list = {outlet.water, outlet.river}
    local near = neighbors(outlet.water, grid.width, grid.height)
    for d = 1, 6 do
      if near[d] and near[d] ~= outlet.river then list[#list + 1] = near[d] end
    end
    outlet.candidates = list
    return list
  end
  -- 广度优先寻找空装饰位；只有直接可用的位置用尽时才挪动已配好的邻近河口。
  local function assign(first)
    local queue, previous = {first}, {[first] = true}
    local head = 1
    while head <= #queue do
      local outlet = queue[head]
      head = head + 1
      for _, host in ipairs(candidates(outlet)) do
        if not grid.reserved[host] then
          local occupied = owner[host]
          if not occupied then
            while true do
              local old = outlet.host
              outlet.host, owner[host] = host, outlet
              if outlet == first then break end
              outlet, host = previous[outlet], old
            end
            return true
          elseif not previous[occupied] then
            previous[occupied] = outlet
            queue[#queue + 1] = occupied
          end
        end
      end
    end
    return false
  end

  table.sort(waters)
  local overflow = {}
  for _, water in ipairs(waters) do
    for facing = 1, 6 do
      local outlet = byWater[water][facing]
      if outlet and not outlet.host then
        if not owner[water] and not grid.reserved[water] then outlet.host, owner[water] = water, outlet
        else overflow[#overflow + 1] = outlet end
      end
    end
  end
  for _, outlet in ipairs(overflow) do
    if not assign(outlet) then
      error(cellLabel(outlet.water, grid.width) .. " 的河口没有可用的下层装饰位。请在水格或六个邻格腾出一个位置，再运行工具。", 0)
    end
  end
  return owner
end

local function apply(grid, owners)
  local root, write = editor.root(), editor.internal.cell_set
  for _, river in ipairs(grid.rivers) do
    if river.mask ~= river.old and sprite[river.mask] then
      local tile = sprite[river.mask]
      write(root, river.index, "id", tile[1], "main")
      write(root, river.index, "variant", tile[2], "main")
    end
  end
  for _, mouth in ipairs(grid.mouths) do
    if not owners[mouth.host] then write(root, mouth.host, "present", false, "decor") end
  end
  for host, outlet in pairs(owners) do
    local old = grid.existing[host]
    if not old or old.water ~= outlet.water or old.facing ~= outlet.facing then
      local x, y = host % grid.width, math.floor(host / grid.width)
      local wx, wy = outlet.water % grid.width, math.floor(outlet.water / grid.width)
      write(root, host, "id", 49, "decor")
      write(root, host, "variant", outlet.facing - 1, "decor")
      write(root, host, "dx", (wx - x) * 69, "decor")
      write(root, host, "dy", (wy - y) * 80 + (wx % 2 - x % 2) * 40, "decor")
    end
  end
end

editor.tool {
  id = "connect_rivers", title = "一键连接河流", target = "map",
  description = "在陆格主层画出 46–48 号河道后运行。自动对接相邻河段，在实际入水的边补齐 49 号河口。整次操作可一步撤销。",
  run = function(map)
    local grid = scan(map)
    connect(grid)
    local owners = planMouths(grid)
    apply(grid, owners)
  end,
}
