-- Shared helpers for the TheSongery Xmas Resolve scripts.
-- Loaded with loadfile + setfenv(getfenv(1)) (not dofile), so it shares the caller's environment
-- and can see XMAS_ROOT and Resolve's injected resolve/fusion/bmd objects.
-- Runs inside Resolve's embedded LuaJIT (5.1), started from Workspace > Scripts.

local U = {}

-- ---------------------------------------------------------------- paths

function U.norm(p) return (p:gsub("/", "\\"):gsub("\\+$", "")) end

function U.join(...)
  local parts = {}
  for i, p in ipairs({ ... }) do parts[#parts + 1] = U.norm(p) end
  return table.concat(parts, "\\")
end

function U.parent(p) return (U.norm(p):match("^(.*)\\[^\\]+$")) end

-- Overlay folder (…\theSongeryOriginalMusicXmas). The menu stub sets XMAS_ROOT; when a script is
-- run any other way (e.g. dofile from the Console) fall back to the script's own location.
function U.root()
  if XMAS_ROOT and XMAS_ROOT ~= "" then return U.norm(XMAS_ROOT) end
  local src = debug.getinfo(2, "S").source:gsub("^@", "")
  return U.parent(U.parent(U.parent(src)))   -- scripts -> davinci -> overlay
end

function U.exists(p)
  local f = io.open(p, "rb")
  if f then f:close() return true end
  return false
end

function U.mkdir(p)
  if bmd and bmd.createdir then
    bmd.createdir(p)
    return
  end
  os.execute('mkdir "' .. p .. '" 2>nul')
end

function U.write(p, text)
  local f = assert(io.open(p, "wb"))
  f:write(text)
  f:close()
end

function U.read(p)
  local f = io.open(p, "rb")
  if not f then return nil end
  local s = f:read("*a")
  f:close()
  return s
end

-- Plain (non-pattern) global replace.
function U.replace(s, find, repl)
  local out, i = {}, 1
  while true do
    local a, b = s:find(find, i, true)
    if not a then break end
    out[#out + 1] = s:sub(i, a - 1)
    out[#out + 1] = repl
    i = b + 1
  end
  out[#out + 1] = s:sub(i)
  return table.concat(out)
end

-- Run another repo script in the caller's environment (so it sees XMAS_ROOT, resolve, bmd, comp).
function U.load(p)
  local f = assert(loadfile(p))
  setfenv(f, getfenv(2))
  return f()
end

-- Escape a Windows path for use inside a Fusion .comp string literal.
function U.compstr(p) return (p:gsub("\\", "\\\\")) end

-- PNG width/height from the IHDR chunk, or nil.
function U.png_size(p)
  local f = io.open(p, "rb")
  if not f then return nil end
  local h = f:read(24)
  f:close()
  if not h or #h < 24 or h:sub(2, 4) ~= "PNG" then return nil end
  local function u32(i)
    local a, b, c, d = h:byte(i, i + 3)
    return ((a * 256 + b) * 256 + c) * 256 + d
  end
  return u32(17), u32(21)
end

-- ---------------------------------------------------------------- resolve

function U.resolve()
  local r = resolve
  if not r and Resolve then r = Resolve() end
  if not r and bmd and bmd.scriptapp then r = bmd.scriptapp("Resolve") end
  return r
end

-- Resolve returns lists as tables that may be keyed 1,2,… or 1.0,2.0,…, sometimes with extra
-- non-numeric keys mixed in: normalise to an array. Numeric keys (in order) win; a table with no
-- numeric keys at all yields its values ordered by key name.
function U.list(t)
  local out = {}
  if type(t) ~= "table" then return out end
  local nums, strs = {}, {}
  for k in pairs(t) do
    if type(k) == "number" then nums[#nums + 1] = k else strs[#strs + 1] = tostring(k) end
  end
  if #nums > 0 then
    table.sort(nums)
    for _, k in ipairs(nums) do out[#out + 1] = t[k] end
  else
    table.sort(strs)
    for _, k in ipairs(strs) do out[#out + 1] = t[k] end
  end
  return out
end

function U.contains(t, v)
  for _, x in ipairs(U.list(t)) do if x == v then return true end end
  return false
end

-- ---------------------------------------------------------------- report

-- A report prints to the Console *and* rewrites a text file after every line, so the result
-- survives even if Resolve stops the script half-way. The file is what Claude reads back.
function U.report(path, title)
  local R = { path = path, lines = {}, pass = 0, fail = 0, warn = 0 }

  local function flush()
    local f = io.open(path, "wb")
    if f then
      f:write(table.concat(R.lines, "\n") .. "\n")
      f:close()
    end
  end

  function R.line(s)
    s = tostring(s)
    print(s)
    R.lines[#R.lines + 1] = s
    flush()
  end

  function R.info(name, detail) R.line(("INFO  %-34s %s"):format(name, tostring(detail or ""))) end
  function R.ok(name, detail)   R.pass = R.pass + 1 R.line(("PASS  %-34s %s"):format(name, tostring(detail or ""))) end
  function R.bad(name, detail)  R.fail = R.fail + 1 R.line(("FAIL  %-34s %s"):format(name, tostring(detail or ""))) end
  function R.warnf(name, detail) R.warn = R.warn + 1 R.line(("WARN  %-34s %s"):format(name, tostring(detail or ""))) end

  function R.check(name, cond, detail)
    if cond then R.ok(name, detail) else R.bad(name, detail) end
    return cond
  end

  -- Run fn(R) and record a FAIL instead of aborting if it throws.
  function R.step(name, fn)
    local ok, err = pcall(fn)
    if not ok then R.bad(name, "error: " .. tostring(err)) end
    return ok
  end

  function R.finish()
    R.line("")
    R.line(("RESULT  %s  (%d pass, %d fail, %d warn)"):format(
      R.fail == 0 and "OK" or "FAILED", R.pass, R.fail, R.warn))
    R.line("Report file: " .. path)
  end

  R.line("== " .. title .. "  " .. os.date("%Y-%m-%d %H:%M:%S"))
  return R
end

return U
