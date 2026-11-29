-- Converting between a live Resolve comp and davinci/fusion/Xmas.comp (clipboard format, path tokens).
-- Pure functions (only bmd.readfile/readstring/writestring), so they can be tested with fuscript.
-- Usage: local IO = U.load(<this file>)

local M = {}

-- Resolve-owned tools that must not go into Xmas.comp: MediaOut1 is wired by Load Comp, MediaIn and
-- the audio displays come with every clip comp.
M.DROP = { MediaOut = true, MediaIn = true, AudioDisplay = true }

-- The leading "--" comment block of an existing Xmas.comp (kept across saves).
function M.header(text)
  local lines = {}
  for line in (text or ""):gmatch("([^\n]*)\n") do
    if line:sub(1, 2) ~= "--" then break end
    lines[#lines + 1] = line
  end
  return #lines > 0 and (table.concat(lines, "\n") .. "\n") or ""
end

-- ------------------------------------------------------------------ deterministic writer
-- bmd.writestring emits keys in hash order, which changes whenever the table is rebuilt, so every
-- save would reshuffle the whole file in git. This writer sorts: array items first, then numeric
-- keys ascending (KeyFrames), then string keys alphabetically. Tools are sorted by name.

local function fmt_num(n)
  if n == math.floor(n) and math.abs(n) < 1e15 then return ("%d"):format(n) end
  local s = ("%.15g"):format(n)
  if tonumber(s) ~= n then s = ("%.17g"):format(n) end
  return s
end

local function fmt_scalar(v)
  local t = type(v)
  if t == "number" then return fmt_num(v) end
  if t == "string" then return (("%q"):format(v):gsub("\\\n", "\\n")) end
  if t == "boolean" then return tostring(v) end
  error("unsupported value type " .. t)
end

local function fmt_key(k)
  if type(k) == "string" and k:match("^[%a_][%w_]*$") then return k end
  return "[" .. fmt_scalar(k) .. "]"
end

function M.serialize(v, ind, sortAll)
  if type(v) ~= "table" then return fmt_scalar(v) end
  -- Take values from pairs() itself: Fusion's tables can be proxies where v[k] doesn't see them.
  local vals, ctorName = {}, nil
  for k, val in pairs(v) do
    if k == "__ctor" then ctorName = val
    elseif k ~= "__flags" and val ~= nil then vals[k] = val end
  end
  local ctor = ctorName and (ctorName .. " ") or ""
  local n = 0                                   -- contiguous array part
  while vals[n + 1] ~= nil do n = n + 1 end
  local nums, strs = {}, {}
  for k in pairs(vals) do
    if type(k) == "number" then
      if k < 1 or k > n or k ~= math.floor(k) then nums[#nums + 1] = k end
    else
      strs[#strs + 1] = k
    end
  end
  table.sort(nums)
  table.sort(strs)

  local items, simple = {}, true
  local function add(k, val)
    items[#items + 1] = { key = k, val = val }
    if type(val) == "table" then simple = false end
  end
  for i = 1, n do add(nil, vals[i]) end
  for _, k in ipairs(nums) do add(k, vals[k]) end
  for _, k in ipairs(strs) do add(k, vals[k]) end

  if #items == 0 then return ctor .. "{ }" end
  local inner = ind .. "\t"
  if not sortAll then
    -- One line if everything inside fits on one line (keyframes, path points, Input { Value = … }).
    local parts, ok = {}, true
    for _, it in ipairs(items) do
      local s = M.serialize(it.val, inner)
      if s:find("\n", 1, true) then ok = false break end
      parts[#parts + 1] = (it.key ~= nil and (fmt_key(it.key) .. " = ") or "") .. s
    end
    if ok then
      local line = ctor .. "{ " .. table.concat(parts, ", ") .. " }"
      if #line <= 180 or (simple and #items <= 4) then return line end
    end
  end
  local parts = {}
  for _, it in ipairs(items) do
    parts[#parts + 1] = inner .. (it.key ~= nil and (fmt_key(it.key) .. " = ") or "") .. M.serialize(it.val, inner)
  end
  return ctor .. "{\n" .. table.concat(parts, ",\n") .. "\n" .. ind .. "}"
end

-- comp: table from bmd.readfile(<comp:Save() output>) (a Composition { Tools = ordered() {...} }).
-- Returns the clipboard-format text with tokens, plus info { tools = {name=ctor}, dropped = {...},
-- absolute = {paths left untokenized} }.
function M.to_comp_text(comp, C, header)
  assert(type(comp) == "table" and type(comp.Tools) == "table", "saved comp has no Tools table")
  local info = { tools = {}, dropped = {}, absolute = {} }
  local drop = {}
  for name, tool in pairs(comp.Tools) do
    if name ~= "__flags" and type(tool) == "table" then
      if M.DROP[tool.__ctor] then drop[#drop + 1] = name
      else info.tools[name] = tool.__ctor end
    end
  end
  for _, name in ipairs(drop) do
    comp.Tools[name] = nil
    info.dropped[#info.dropped + 1] = name
  end
  table.sort(info.dropped)

  local body = { "{", "\tTools = ordered() " .. M.serialize(comp.Tools, "\t", true) .. "," }
  if comp.ActiveTool and info.tools[comp.ActiveTool] then
    body[#body + 1] = "\tActiveTool = " .. ("%q"):format(comp.ActiveTool)
  end
  body[#body + 1] = "}"
  local text = C.tokenize(table.concat(body, "\n"))
  -- Any remaining drive-letter path means a file from outside the two token roots.
  for p in text:gmatch('"(%a:[\\/][^"]*)"') do info.absolute[#info.absolute + 1] = p end
  return header .. text .. "\n", info
end

return M
