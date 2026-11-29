--[[
TheSongery Xmas: 3 Render   (Workspace > Scripts > TheSongery Xmas > 3 Render, Fusion page)

Renders frames 0..947 through the comp's Savers:
  renders\export\TheSongeryOriginalMusicXmas0000.png ..0947   1080x385  (ships)
  renders\export-native\TheSongeryOriginalMusicXmas0000.png ..  1280x456  (master + verification)
Before: checks every input frame exists (a missing Unity frame fails here, not silently in the
render) and empties the output folders. After: checks counts, names and sizes.
Resolve is busy (UI frozen) while it renders. Then run davinci\verify.ps1 (or ask Claude).
Report: renders\_logs\render-report.txt
--]]

local U = (function(p) local f = assert(loadfile(p)) setfenv(f, getfenv(1)) return f() end)(
  assert(XMAS_ROOT, "XMAS_ROOT not set: run this from the TheSongery Xmas menu") .. [[\davinci\scripts\xmas_util.lua]])
local C = U.load(U.join(XMAS_ROOT, "davinci", "scripts", "xmas_config.lua"))(U)

U.mkdir(C.logs)
local R = U.report(C.log("render"), "TheSongery Xmas: 3 Render")

local resolve_ = U.resolve()
if not resolve_ then R.bad("resolve object", "unavailable") R.finish() return end
local project = resolve_:GetProjectManager():GetCurrentProject()
if not R.check("project", project and project:GetName() == C.project,
  tostring(project and project:GetName())) then R.finish() return end
if not R.check("on Fusion page", resolve_:GetCurrentPage() == "fusion", resolve_:GetCurrentPage()) then
  R.finish() return
end
local c = comp or resolve_:Fusion():GetCurrentComp()
if not R.check("current comp", c ~= nil) then R.finish() return end

-- ------------------------------------------------------------------ preflight
local ready = true
for _, o in ipairs(C.outputs) do
  local sv = c:FindTool(o.saver)
  local okS = sv ~= nil and sv:GetAttrs().TOOLS_RegID == "Saver"
  ready = R.check("saver " .. o.saver, okS, okS and "" or "missing: run 2 Load Comp") and ready
  if okS and sv:GetAttrs().TOOLB_PassThrough then
    R.warnf("saver " .. o.saver, "is disabled (pass-through): it will not write")
  end
end
for _, i in ipairs(C.inputs) do
  if i.file then
    local okF = U.exists(i.file)
    local w, h = U.png_size(i.file)
    ready = R.check("input " .. i.name, okF, i.file) and ready
    if okF and i.size and (w ~= i.size[1] or h ~= i.size[2]) then
      R.warnf("input " .. i.name .. " size", ("%sx%s, template is %dx%d: the hat will be misplaced"):format(
        tostring(w), tostring(h), i.size[1], i.size[2]))
    end
  else
    local missing = {}
    for f = C.first, C.last do
      if not U.exists(i.pattern:format(f)) then missing[#missing + 1] = f end
    end
    ready = R.check("input " .. i.name .. " frames " .. C.first .. ".." .. C.last, #missing == 0,
      #missing == 0 and i.pattern or ("%d missing, first: %s"):format(#missing,
        table.concat({ unpack(missing, 1, math.min(10, #missing)) }, ","))) and ready
  end
end
if not ready then R.finish() return end

local function out_path(o, f) return U.join(o.dir, ("%s%04d.png"):format(o.name, f)) end

local cleared = 0
for _, o in ipairs(C.outputs) do
  U.mkdir(o.dir)
  for f = 0, 1999 do
    if os.remove(out_path(o, f)) then cleared = cleared + 1 end
  end
end
R.info("cleared old output frames", cleared)

-- ------------------------------------------------------------------ render
local t0 = os.time()
local okR, ret = pcall(function()
  return c:Render({ Start = C.first, End = C.last, Wait = true })
end)
R.info("comp:Render", ("call=%s ret=%s, %ds"):format(tostring(okR), tostring(ret), os.time() - t0))

-- ------------------------------------------------------------------ check
for _, o in ipairs(C.outputs) do
  local n, wrong = 0, {}
  for f = C.first, C.last do
    local p = out_path(o, f)
    if U.exists(p) then
      n = n + 1
      if f == C.first or f == C.last or f % 100 == 0 then
        local w, h = U.png_size(p)
        if w ~= o.width or h ~= o.height then wrong[#wrong + 1] = ("%d:%sx%s"):format(f, tostring(w), tostring(h)) end
      end
    end
  end
  local want = C.last - C.first + 1
  R.check(o.saver .. " frames", n == want, ("%d/%d in %s"):format(n, want, o.dir))
  R.check(o.saver .. " size " .. o.width .. "x" .. o.height, #wrong == 0, table.concat(wrong, " "))
  R.check(o.saver .. " nothing past " .. C.last, not U.exists(out_path(o, C.last + 1)))
end

R.finish()
if R.fail == 0 then
  R.line("")
  R.line("NEXT: run davinci\\verify.ps1 (or tell Claude the render finished).")
end
