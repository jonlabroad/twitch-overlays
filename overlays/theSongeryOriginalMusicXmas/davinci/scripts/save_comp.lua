--[[
TheSongery Xmas: 5 Save Comp   (Workspace > Scripts > TheSongery Xmas > 5 Save Comp, Fusion page)

Writes the live comp back to davinci\fusion\Xmas.comp (the source of truth in git), so node edits
made in Resolve's Fusion page survive a rebuild:
  - comp:Save() to a temp file, re-read it as a table
  - drops Resolve's own tools (MediaOut1, MediaIn, audio displays)
  - turns absolute paths back into XmasRoot: / RavenBase: tokens
  - refuses if any expected tool is missing; warns about paths outside the repo
  - backs up the previous Xmas.comp to renders\_backups\ first
Field order inside a node may differ from the hand-written file (Fusion's writer); values don't.
Report: renders\_logs\save-comp-report.txt
--]]

local U = (function(p) local f = assert(loadfile(p)) setfenv(f, getfenv(1)) return f() end)(
  assert(XMAS_ROOT, "XMAS_ROOT not set: run this from the TheSongery Xmas menu") .. [[\davinci\scripts\xmas_util.lua]])
local C = U.load(U.join(XMAS_ROOT, "davinci", "scripts", "xmas_config.lua"))(U)
local IO = U.load(U.join(XMAS_ROOT, "davinci", "scripts", "comp_io.lua"))

U.mkdir(C.logs)
local R = U.report(C.log("save-comp"), "TheSongery Xmas: 5 Save Comp")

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

local tmp = U.join(C.logs, "save-comp-tmp.comp")
os.remove(tmp)
local okSave = c:Save(tmp)
if not R.check("comp:Save to temp file", okSave and U.exists(tmp), tmp) then R.finish() return end
local saved = bmd.readfile(tmp)
if not R.check("re-read saved comp", type(saved) == "table" and type(saved.Tools) == "table") then
  R.finish() return
end

local old = U.read(C.compFile) or ""
local text, info = IO.to_comp_text(saved, C, IO.header(old))
R.info("dropped Resolve tools", table.concat(info.dropped, " "))

local ok = true
local names = {}
for name in pairs(C.expectTools) do if name ~= "MediaOut1" then names[#names + 1] = name end end
table.sort(names)
for _, name in ipairs(names) do
  if info.tools[name] ~= C.expectTools[name] then
    ok = R.check("tool " .. name, false, tostring(info.tools[name] or "missing")) and ok
  end
end
local count = 0
for _ in pairs(info.tools) do count = count + 1 end
R.info("tools saved", count)
if not ok then
  R.line("Not saved: expected tools are missing or renamed (see above). Xmas.comp is unchanged.")
  R.finish() return
end
for _, p in ipairs(info.absolute) do
  R.warnf("path outside the repo tokens", p .. "  (won't work on another checkout)")
end

if text == old then
  R.ok("no changes", C.compFile)
else
  local backups = U.join(C.root, "renders", "_backups")
  U.mkdir(backups)
  local bak = U.join(backups, ("Xmas-%s.comp"):format(os.date("%Y%m%d-%H%M%S")))
  U.write(bak, old)
  R.info("backup of previous Xmas.comp", bak)
  U.write(C.compFile, text)
  R.ok("saved", C.compFile)
end
os.remove(tmp)

R.finish()
if R.fail == 0 then
  R.line("")
  R.line("Commit davinci\\fusion\\Xmas.comp to keep the change.")
end
