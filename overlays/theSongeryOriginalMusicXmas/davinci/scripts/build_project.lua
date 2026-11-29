--[[
TheSongery Xmas: 1 Build   (Workspace > Scripts > TheSongery Xmas > 1 Build, any page)

(Re)creates the Resolve project from scratch:
  - backs up an existing "OriginalMusicRavenXmas" to renders\_backups\*.drp, then deletes it
  - new project: timeline 1410x502 @ 60 fps, DaVinci YRGB (not colour managed)
  - imports the base sequence (949 frames, forced to 60 fps), timeline "Xmas" with frames 0..947
  - adds an (empty) Fusion comp to the clip and leaves Resolve on the Fusion page
Then run "2 Load Comp" from the Fusion page.

Probe findings this relies on (plan §7a): image sequences import at 24 fps; AppendToTimeline's
endFrame is exclusive; a project can't be exported while open; page switches happen after return.
Report: renders\_logs\build-report.txt
--]]

local U = (function(p) local f = assert(loadfile(p)) setfenv(f, getfenv(1)) return f() end)(
  assert(XMAS_ROOT, "XMAS_ROOT not set: run this from the TheSongery Xmas menu") .. [[\davinci\scripts\xmas_util.lua]])
local C = U.load(U.join(XMAS_ROOT, "davinci", "scripts", "xmas_config.lua"))(U)

U.mkdir(U.join(C.root, "renders"))
U.mkdir(C.logs)
local R = U.report(C.log("build"), "TheSongery Xmas: 1 Build")

local resolve_ = U.resolve()
if not resolve_ then R.bad("resolve object", "unavailable") R.finish() return end
R.ok("resolve", resolve_:GetProductName() .. " " .. resolve_:GetVersionString())

-- ------------------------------------------------------------------ preflight
local okInputs = true
for _, i in ipairs(C.inputs) do
  local p = i.file or i.pattern:format(C.first)
  okInputs = R.check("input " .. i.name, U.exists(p), p) and okInputs
end
okInputs = R.check("comp file", U.exists(C.compFile), C.compFile) and okInputs
if not okInputs then R.finish() return end

-- ------------------------------------------------------------------ project
local pm = resolve_:GetProjectManager()
local cur = pm:GetCurrentProject()
local curName = cur and cur:GetName()
R.info("current project", tostring(curName))
if cur then pm:SaveProject() end

local TMP = C.project .. "_rebuild_tmp"
if curName == C.project then
  -- can't delete/export the open project: hop to a temporary one first
  R.check("hop off current project", pm:CreateProject(TMP) ~= nil, TMP)
end

if U.contains(pm:GetProjectListInCurrentFolder(), C.project) then
  local backups = U.join(C.root, "renders", "_backups")
  U.mkdir(backups)
  local drp = U.join(backups, ("%s-%s.drp"):format(C.project, os.date("%Y%m%d-%H%M%S")))
  local okExp = pm:ExportProject(C.project, drp, false)
  if not R.check("backup existing project", okExp and U.exists(drp), drp) then
    R.line("Refusing to delete the existing project without a backup.")
    R.finish()
    return
  end
  R.check("delete existing project", pm:DeleteProject(C.project), C.project)
end

local project = pm:CreateProject(C.project)
if not R.check("create project", project ~= nil, C.project) then R.finish() return end
if U.contains(pm:GetProjectListInCurrentFolder(), TMP) then pm:DeleteProject(TMP) end

for _, kv in ipairs({
  { "timelineResolutionWidth", tostring(C.timelineWidth) },
  { "timelineResolutionHeight", tostring(C.timelineHeight) },
  { "timelineFrameRate", tostring(C.fps) },
  { "colorScienceMode", "davinciYRGB" },
}) do
  local set = project:SetSetting(kv[1], kv[2])
  local got = tostring(project:GetSetting(kv[1]))
  R.check("setting " .. kv[1], got == kv[2] or got:match("^" .. kv[2] .. "%.?0*$") ~= nil,
    ("set=%s value=%s"):format(tostring(set), got))
end
-- The API always refuses this one (probe); it only affects monitoring.
if not project:SetSetting("timelinePlaybackFrameRate", tostring(C.fps)) then
  R.warnf("playback frame rate", "set it by hand: Project Settings > Master Settings > Playback frame rate = 60")
end

-- ------------------------------------------------------------------ media + timeline
local mp = project:GetMediaPool()
local mpi = U.list(mp:ImportMedia({ { FilePath = C.baseSequence, StartIndex = 0,
  EndIndex = C.baseSequenceFrames - 1 } }))[1]
if not R.check("import base sequence", mpi ~= nil, C.baseSequence) then R.finish() return end
R.check("base sequence frames", tostring(mpi:GetClipProperty("Frames")) == tostring(C.baseSequenceFrames),
  tostring(mpi:GetClipProperty("Frames")))
mpi:SetClipProperty("FPS", tostring(C.fps))
R.check("clip FPS", tostring(mpi:GetClipProperty("FPS")):match("^" .. C.fps) ~= nil, tostring(mpi:GetClipProperty("FPS")))

local timeline = mp:CreateEmptyTimeline(C.timeline)
if not R.check("create timeline", timeline ~= nil, C.timeline) then R.finish() return end
project:SetCurrentTimeline(timeline)
local item = U.list(mp:AppendToTimeline({ { mediaPoolItem = mpi, startFrame = C.first,
  endFrame = C.last + 1 } }))[1]                       -- endFrame is exclusive
local frames = C.last - C.first + 1
if not R.check("timeline clip", item ~= nil and item:GetDuration() == frames,
  ("%s frames (want %d)"):format(tostring(item and item:GetDuration()), frames)) then
  R.finish() return
end

local comp_ = item:AddFusionComp()
R.check("add Fusion comp to clip", comp_ ~= nil)

pcall(function() timeline:SetCurrentTimecode(timeline:GetStartTimecode()) end)
project:SaveProject()
resolve_:OpenPage("fusion")          -- takes effect when this script returns

R.finish()
R.line("")
R.line("NEXT: on the Fusion page (click the clip if the node view is empty), run")
R.line("      Workspace > Scripts > TheSongery Xmas > 2 Load Comp.")
