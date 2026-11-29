--[[
TheSongery Xmas: 2 Load Comp   (Workspace > Scripts > TheSongery Xmas > 2 Load Comp, Fusion page)

Loads davinci\fusion\Xmas.comp (clipboard format, path tokens expanded to absolute paths) into the
clip's Fusion comp:
  - removes any previous Xmas tools and the default MediaIn1
  - comp:Paste(<parsed comp>)   (ImportFusionComp is NOT used: it turns Loaders/Savers into
                                  MediaIn/MediaOut, see plan §7a)
  - wires MediaOut1 <- Composite, sets the render range 0..947
  - checks every expected tool exists with the right type, and every Loader's file exists

If Resolve refuses the scripted paste, the comp text is put on the clipboard instead: click in the
Node Editor, press Ctrl+V, and run 2 Load Comp again (it then only wires + checks).
Report: renders\_logs\load-comp-report.txt
--]]

local U = (function(p) local f = assert(loadfile(p)) setfenv(f, getfenv(1)) return f() end)(
  assert(XMAS_ROOT, "XMAS_ROOT not set: run this from the TheSongery Xmas menu") .. [[\davinci\scripts\xmas_util.lua]])
local C = U.load(U.join(XMAS_ROOT, "davinci", "scripts", "xmas_config.lua"))(U)

U.mkdir(C.logs)
local R = U.report(C.log("load-comp"), "TheSongery Xmas: 2 Load Comp")
local MANUAL = U.join(C.logs, "awaiting-manual-paste.txt")

local resolve_ = U.resolve()
if not resolve_ then R.bad("resolve object", "unavailable") R.finish() return end
local project = resolve_:GetProjectManager():GetCurrentProject()
if not R.check("project", project and project:GetName() == C.project,
  tostring(project and project:GetName())) then
  R.line("Run 1 Build first.") R.finish() return
end
if not R.check("on Fusion page", resolve_:GetCurrentPage() == "fusion", resolve_:GetCurrentPage()) then
  R.line("Switch to the Fusion page and run this again.") R.finish() return
end
local c = comp or resolve_:Fusion():GetCurrentComp()
if not R.check("current comp", c ~= nil) then
  R.line("Click the Xmas clip so its comp shows in the Node Editor, then run this again.")
  R.finish() return
end

local text = C.expand(assert(U.read(C.compFile), "cannot read " .. C.compFile))
local ok, settings = pcall(function() return bmd.readstring(text) end)
if not R.check("parse Xmas.comp", ok and type(settings) == "table" and type(settings.Tools) == "table",
  ok and "" or tostring(settings)) then R.finish() return end

local function regid(t)
  local okA, a = pcall(function() return t:GetAttrs() end)
  return okA and a and a.TOOLS_RegID or nil
end

local manualDone = U.exists(MANUAL) and c:FindTool("Composite") ~= nil
if manualDone then
  R.info("mode", "after manual paste: wiring + checks only")
  os.remove(MANUAL)
else
  -- ---------------------------------------------------------------- replace tools
  c:StartUndo("Load Xmas comp")
  local removed = 0
  for name in pairs(settings.Tools) do
    if name ~= "__flags" then
      local t = c:FindTool(name)
      if t then pcall(function() t:Delete() end) removed = removed + 1 end
    end
  end
  local mi = c:FindTool("MediaIn1")
  if mi then pcall(function() mi:Delete() end) end
  R.info("removed old tools", ("%d (+MediaIn1: %s)"):format(removed, tostring(mi ~= nil)))

  local okP, ret = pcall(function() return c:Paste(settings) end)
  R.info("comp:Paste", ("call=%s ret=%s"):format(tostring(okP), tostring(ret)))
  c:EndUndo(true)

  if not c:FindTool("Composite") then
    local okClip = pcall(function() bmd.setclipboard(text) end)
    U.write(MANUAL, os.date())
    R.bad("scripted paste", "Resolve refused it")
    R.line("")
    if okClip then
      R.line("The comp is on the clipboard: click in the Node Editor, press Ctrl+V,")
    else
      R.line("Couldn't put the comp on the clipboard either; tell Claude (fallback: build tools by script).")
    end
    R.line("then run 2 Load Comp again (it will only wire + check).")
    R.finish()
    return
  end
  R.ok("paste", "")
end

-- ------------------------------------------------------------------ wire + range
local mo = c:FindTool("MediaOut1")
if mo then
  local okW = pcall(function() mo.Input = c:FindTool("Composite").Output end)
  R.check("MediaOut1 <- Composite", okW)
else
  R.warnf("MediaOut1", "not found (timeline viewer won't show the comp; renders are unaffected)")
end
pcall(function() c:SetAttrs({ COMPN_RenderStart = C.first, COMPN_RenderEnd = C.last }) end)
local a = c:GetAttrs()
R.info("comp range", ("global %s..%s render %s..%s"):format(tostring(a.COMPN_GlobalStart),
  tostring(a.COMPN_GlobalEnd), tostring(a.COMPN_RenderStart), tostring(a.COMPN_RenderEnd)))

-- ------------------------------------------------------------------ checks
local names = {}
for name in pairs(C.expectTools) do names[#names + 1] = name end
table.sort(names)
for _, name in ipairs(names) do
  local t = c:FindTool(name)
  R.check("tool " .. name, t ~= nil and regid(t) == C.expectTools[name],
    t and tostring(regid(t)) or "missing")
end
-- Pasting next to same-named tools would create Name_1 copies: catch leftovers.
local okL, tools = pcall(function() return c:GetToolList(false) end)
local extra = {}
for _, t in ipairs(okL and U.list(tools) or {}) do
  local n = t:GetAttrs().TOOLS_Name
  local id = regid(t)
  -- Resolve renames pasted spline/path modifiers after their input (Hat_TrackFlipHorizontal…): fine.
  if not C.expectTools[n] and not settings.Tools[n] and n ~= "Left" and n ~= "Right"
    and id ~= "BezierSpline" and id ~= "PolyPath" then
    extra[#extra + 1] = n .. "(" .. tostring(regid(t)) .. ")"
  end
end
if #extra > 0 then R.warnf("unexpected tools", table.concat(extra, " ")) end

for _, name in ipairs(names) do
  if C.expectTools[name] == "Loader" then
    local t = c:FindTool(name)
    local f = t and t:GetAttrs().TOOLST_Clip_Name
    f = type(f) == "table" and U.list(f)[1] or f
    R.check("file " .. name, f ~= nil and U.exists(tostring(f)), tostring(f))
  end
end

project:SaveProject()
R.finish()
if R.fail == 0 then
  R.line("")
  R.line("NEXT: run Workspace > Scripts > TheSongery Xmas > 3 Render (stay on the Fusion page).")
end
