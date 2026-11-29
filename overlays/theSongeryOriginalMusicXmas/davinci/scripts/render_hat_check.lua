--[[
TheSongery Xmas: 4 Hat Check   (Workspace > Scripts > TheSongery Xmas > 4 Hat Check, Fusion page)

Renders ONLY the hat check frames (xmas_config.lua hatCheckFrames) of the full composite, at
1280x456, to renders\hat-check\hatcheck####.png, in a few seconds. The real outputs
(renders\export, export-native) are not touched: SaveDelivery is switched off and SaveNative is
pointed at renders\hat-check for the duration, then both are restored.
Then run davinci\hat-check.ps1 for the side-by-side sheet against St Paddy's (or ask Claude).
Use it after changing assets\hat.png or the Hat_Fit node (plan §3.1, README "New hat").
Report: renders\_logs\hat-check-report.txt
--]]

local U = (function(p) local f = assert(loadfile(p)) setfenv(f, getfenv(1)) return f() end)(
  assert(XMAS_ROOT, "XMAS_ROOT not set: run this from the TheSongery Xmas menu") .. [[\davinci\scripts\xmas_util.lua]])
local C = U.load(U.join(XMAS_ROOT, "davinci", "scripts", "xmas_config.lua"))(U)

U.mkdir(C.logs)
local R = U.report(C.log("hat-check"), "TheSongery Xmas: 4 Hat Check")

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

local outD, outN
for _, o in ipairs(C.outputs) do
  if o.saver == "SaveDelivery" then outD = o elseif o.saver == "SaveNative" then outN = o end
end
local svD, svN = c:FindTool("SaveDelivery"), c:FindTool("SaveNative")
if not R.check("savers present", svD ~= nil and svN ~= nil, "run 2 Load Comp first") then R.finish() return end

local hat = (function() for _, i in ipairs(C.inputs) do if i.name == "Hat" then return i end end end)()
local w, h = U.png_size(hat.file)
if w ~= hat.size[1] or h ~= hat.size[2] then
  R.warnf("hat.png size", ("%sx%s, the template is %dx%d: it WILL be misplaced"):format(
    tostring(w), tostring(h), hat.size[1], hat.size[2]))
else
  R.ok("hat.png size", ("%dx%d"):format(w, h))
end

U.mkdir(C.hatCheckDir)
local function out(f) return U.join(C.hatCheckDir, ("hatcheck%04d.png"):format(f)) end
for _, f in ipairs(C.hatCheckFrames) do os.remove(out(f)) end

-- Redirect, render, and ALWAYS restore (even if a render errors).
local nativePath = U.join(outN.dir, outN.name .. ".png")
local wasPass = svD:GetAttrs().TOOLB_PassThrough
local t0 = os.time()
local okRun, err = pcall(function()
  svD:SetAttrs({ TOOLB_PassThrough = true })
  svN.Clip = U.join(C.hatCheckDir, "hatcheck.png")
  for _, f in ipairs(C.hatCheckFrames) do
    c:Render({ Start = f, End = f, Wait = true })
  end
end)
pcall(function() svN.Clip = nativePath end)
pcall(function() svD:SetAttrs({ TOOLB_PassThrough = wasPass and true or false }) end)
R.check("render check frames", okRun, okRun and ("%ds"):format(os.time() - t0) or tostring(err))

-- Restored?
local clip = svN:GetAttrs().TOOLST_Clip_Name
clip = type(clip) == "table" and U.list(clip)[1] or clip
R.check("SaveNative path restored", tostring(clip):lower() == nativePath:lower(), tostring(clip))
R.check("SaveDelivery re-enabled", svD:GetAttrs().TOOLB_PassThrough == (wasPass and true or false))

local n = 0
for _, f in ipairs(C.hatCheckFrames) do if U.exists(out(f)) then n = n + 1 end end
R.check("check frames written", n == #C.hatCheckFrames, ("%d/%d in %s"):format(n, #C.hatCheckFrames, C.hatCheckDir))

R.finish()
if R.fail == 0 then
  R.line("")
  R.line("NEXT: run davinci\\hat-check.ps1 for the side-by-side sheet (or tell Claude).")
end
