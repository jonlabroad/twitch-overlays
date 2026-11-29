--[[
TheSongery Xmas: Probe  (one-off spike, plan step 2)

Checks that the Resolve scripting features the build/render scripts depend on work in this
Resolve install, using a THROWAWAY project "_TheSongeryXmasProbe". Three menu entries, run in order:

  Probe          (any page)    project settings, base sequence import, timeline, Fusion comp built
                               by AddFusionComp + comp:Paste (real Loader/Saver; ImportFusionComp
                               converts them to MediaIn/MediaOut). Ends on the Fusion page.
  Probe Render   (Fusion page) Saver rendering from a script, frame naming/size, playback rate,
                               Deliver formats. Then tries the cleanup itself.
  Probe Cleanup  (Edit page)   only if Probe Render says so: re-open your project, export the probe
                               .drp, delete the probe project.

Why split: run 2 showed OpenPage() only takes effect after the script returns, so one script
can't switch to the Fusion page and then render there.

Output: Console + renders\_probe\probe-report.txt (Setup) / probe-render-report.txt (Render,
Cleanup). Claude reads those files directly.
--]]

local function load_env(p)
  local f = assert(loadfile(p))
  setfenv(f, getfenv(2))
  return f()
end
local U = load_env(assert(XMAS_ROOT, "XMAS_ROOT not set: run this from the TheSongery Xmas menu")
  .. [[\davinci\scripts\xmas_util.lua]])

local MODE = PROBE_MODE or "setup"

local P = {}
P.PROJECT   = "_TheSongeryXmasProbe"
P.ROOT      = U.root()
P.OUT       = U.join(P.ROOT, "renders", "_probe")
P.FRAMES    = U.join(P.OUT, "frames")
P.STATE     = U.join(P.OUT, "state.txt")
P.BASE_DIR  = U.join(U.parent(P.ROOT), "baseRavenAnimation", "images")
P.BASE_PAT  = U.join(P.BASE_DIR, "TheSongeryOriginalMusic%03d.png")
P.BACK0     = U.join(P.ROOT, "renders", "Back", "Xmas_Back_0000.png")
P.TEST_FRAMES = { 0, 1, 2, 3, 724, 725, 726, 727, 728 }

U.mkdir(P.OUT)
U.mkdir(P.FRAMES)

local function read_state()
  local f = io.open(P.STATE, "rb")
  if not f then return nil end
  local s = f:read("*a")
  f:close()
  return (s:gsub("%s+$", ""))
end

local function env_lines(R, resolve_)
  R.ok("resolve object", resolve_:GetProductName() .. " " .. resolve_:GetVersionString())
  R.info("globals", ("resolve=%s fusion=%s fu=%s bmd=%s comp=%s"):format(
    type(resolve), type(fusion), type(fu), type(bmd), type(comp)))
  R.info("page", resolve_:GetCurrentPage())
  local cur = resolve_:GetProjectManager():GetCurrentProject()
  R.info("current project", tostring(cur and cur:GetName()))
end

-- Playback rate: run 1+2 had SetSetting refuse "60". Try a few spellings; report what sticks.
local function try_playback_rate(R, project, when)
  local before = project:GetSetting("timelinePlaybackFrameRate")
  for _, v in ipairs({ "60", "60.0", 60 }) do
    local okCall, set = pcall(function() return project:SetSetting("timelinePlaybackFrameRate", v) end)
    local got = project:GetSetting("timelinePlaybackFrameRate")
    R.info(("  playback rate %s %q"):format(when, tostring(v)),
      ("call=%s set=%s value=%s"):format(tostring(okCall), tostring(set), tostring(got)))
    if tostring(got):match("^60") then return true end
  end
  R.info("  playback rate before", tostring(before))
  return false
end

-- ==================================================================== setup
local function setup()
  local R = U.report(U.join(P.OUT, "probe-report.txt"), "TheSongery Xmas probe: setup")
  local resolve_ = U.resolve()
  if not resolve_ then R.bad("resolve object", "unavailable") R.finish() return end
  env_lines(R, resolve_)
  R.check("base frames found", U.exists(U.join(P.BASE_DIR, "TheSongeryOriginalMusic000.png")), P.BASE_DIR)
  R.check("unity Back frames found", U.exists(P.BACK0), P.BACK0)

  local pm = resolve_:GetProjectManager()
  local orig = pm:GetCurrentProject()
  local origName = orig and orig:GetName()
  if origName == P.PROJECT then
    -- left over from an earlier run: keep the original name recorded then
    origName = read_state()
    R.info("already in probe project; original from state file", tostring(origName))
    pm:CreateProject(P.PROJECT .. "_tmp")      -- hop off so it can be deleted
  else
    R.info("save current project", tostring(pm:SaveProject()))
  end
  U.write(P.STATE, tostring(origName or ""))
  R.info("original project (state file)", tostring(origName))

  local project
  R.step("create probe project", function()
    if U.contains(pm:GetProjectListInCurrentFolder(), P.PROJECT) then
      R.info("delete stale probe project", tostring(pm:DeleteProject(P.PROJECT)))
    end
    project = pm:CreateProject(P.PROJECT)
    R.check("create probe project", project ~= nil, P.PROJECT)
  end)
  if not project then R.finish() return end

  for _, kv in ipairs({ { "timelineResolutionWidth", "1410" }, { "timelineResolutionHeight", "502" },
                        { "timelineFrameRate", "60" } }) do
    local set = project:SetSetting(kv[1], kv[2])
    local got = project:GetSetting(kv[1])
    R.check("setting " .. kv[1], set and tostring(got):match("^" .. kv[2]) ~= nil,
      ("set=%s value=%s"):format(tostring(set), tostring(got)))
  end
  local pbEarly = try_playback_rate(R, project, "before timeline")

  local mp = project:GetMediaPool()
  local mpi
  R.step("import base sequence", function()
    local items = U.list(mp:ImportMedia({ { FilePath = P.BASE_PAT, StartIndex = 0, EndIndex = 948 } }))
    mpi = items[1]
    R.check("import base sequence", #items == 1 and mpi ~= nil, ("%d item(s)"):format(#items))
    local setFps = mpi:SetClipProperty("FPS", "60")
    local fps = tostring(mpi:GetClipProperty("FPS"))
    R.check("clip FPS -> 60", setFps and fps:match("^60") ~= nil, ("set=%s FPS=%s"):format(tostring(setFps), fps))
    R.check("base sequence frames", tostring(mpi:GetClipProperty("Frames")) == "949",
      tostring(mpi:GetClipProperty("Frames")))
  end)

  local timeline, item
  R.step("timeline", function()
    timeline = mp:CreateEmptyTimeline("Probe")
    R.check("create timeline", timeline ~= nil)
    project:SetCurrentTimeline(timeline)
    -- run 2: endFrame is exclusive, so 0..948 gives frames 0..947 = 948 frames.
    local items = U.list(mp:AppendToTimeline({ { mediaPoolItem = mpi, startFrame = 0, endFrame = 948 } }))
    item = items[1]
    local d = item and item:GetDuration()
    R.check("clip duration 948 (endFrame=948)", d == 948, tostring(d))
  end)
  local pbLate = pbEarly or try_playback_rate(R, project, "after timeline")
  if pbLate then R.ok("playback rate 60", project:GetSetting("timelinePlaybackFrameRate"))
  else R.warnf("playback rate 60", "API refuses; set by hand in Project Settings (monitoring only)") end

  -- Run 3: ImportFusionComp CONVERTS Loader->MediaIn and Saver->MediaOut (so nothing could render).
  -- Build the comp like a GUI paste instead: AddFusionComp, then comp:Paste(clipboard-format text),
  -- with absolute paths. Fallback: create the tools one by one with AddTool.
  R.step("fusion comp via paste", function()
    if not item then error("no timeline item") end
    local c = item:AddFusionComp()
    R.check("AddFusionComp", c ~= nil)
    R.info("  tools before paste", P.tool_list(c))

    local okRs, settings = pcall(function() return bmd.readstring(P.paste_text()) end)
    R.check("bmd.readstring (clipboard text)", okRs and type(settings) == "table",
      okRs and type(settings) or tostring(settings))
    if okRs and type(settings) == "table" then
      local okP, ret = pcall(function() return c:Paste(settings) end)
      R.info("  comp:Paste", ("call=%s ret=%s"):format(tostring(okP), tostring(ret)))
    end

    local how = "paste"
    if not (c:FindTool("Ld_Back") and c:FindTool("Sv_Probe")) then
      how = "AddTool"
      R.warnf("paste created tools", "no; trying AddTool fallback")
      local okA, err = pcall(function()
        local ld = c:AddTool("Loader", 0, 0)
        ld:SetAttrs({ TOOLS_Name = "Ld_Back" })
        ld.Clip = P.BACK0
        local sv = c:AddTool("Saver", 2, 0)
        sv:SetAttrs({ TOOLS_Name = "Sv_Probe" })
        sv.Clip = U.join(P.FRAMES, "probe.png")
        sv.Input = ld.Output
      end)
      R.info("  AddTool fallback", ("ok=%s %s"):format(tostring(okA), okA and "" or tostring(err)))
    end

    local mo = c:FindTool("MediaOut1")
    if mo and c:FindTool("Ld_Back") then
      local okC = pcall(function() mo.Input = c:FindTool("Ld_Back").Output end)
      R.info("  MediaOut1 <- Ld_Back", tostring(okC))
    end
    R.info("  tools after", P.tool_list(c))
    R.check("Ld_Back is a real Loader", P.regid(c:FindTool("Ld_Back")) == "Loader",
      tostring(P.regid(c:FindTool("Ld_Back"))) .. " via " .. how)
    R.check("Sv_Probe is a real Saver", P.regid(c:FindTool("Sv_Probe")) == "Saver",
      tostring(P.regid(c:FindTool("Sv_Probe"))) .. " via " .. how)

    local a = c:GetAttrs()
    R.info("  comp range", ("global %s..%s render %s..%s"):format(tostring(a.COMPN_GlobalStart),
      tostring(a.COMPN_GlobalEnd), tostring(a.COMPN_RenderStart), tostring(a.COMPN_RenderEnd)))
    local okN, names = pcall(function() return item:GetFusionCompNameList() end)
    local first = okN and U.list(names)[1] or "Composition 1"
    R.info("  comp names", okN and table.concat(U.list(names), ", ") or "n/a")
    local okLoad = pcall(function() return item:LoadFusionCompByName(first) end)
    R.info("  LoadFusionCompByName", first .. " " .. tostring(okLoad))
  end)

  -- Leave Resolve on the Fusion page with the playhead on the clip (takes effect after we return).
  pcall(function() timeline:SetCurrentTimecode(timeline:GetStartTimecode()) end)
  resolve_:OpenPage("fusion")
  project:SaveProject()

  R.finish()
  R.line("")
  R.line("NEXT: you should now be on the Fusion page of '" .. P.PROJECT .. "'.")
  R.line("      If the node view is empty, click the clip in the timeline/thumbnail strip once.")
  R.line("      Then run Workspace > Scripts > TheSongery Xmas > Probe Render.")
end

-- ==================================================================== render
local function count_outputs(from, to)
  local n, names = 0, {}
  for f = from, to do
    local p = U.join(P.FRAMES, ("probe%04d.png"):format(f))
    if U.exists(p) then
      n = n + 1
      local w, h = U.png_size(p)
      names[#names + 1] = ("%d:%sx%s"):format(f, tostring(w), tostring(h))
    end
  end
  return n, table.concat(names, " ")
end

local function clear_outputs()
  for _, f in ipairs(P.TEST_FRAMES) do os.remove(U.join(P.FRAMES, ("probe%04d.png"):format(f))) end
end

local function diag(R, c, label)
  local a = c:GetAttrs()
  R.info(label .. " comp", ("name=%s locked=%s range=%s..%s render=%s..%s"):format(
    tostring(a.COMPS_Name), tostring(a.COMPB_Locked), tostring(a.COMPN_GlobalStart),
    tostring(a.COMPN_GlobalEnd), tostring(a.COMPN_RenderStart), tostring(a.COMPN_RenderEnd)))
  local sv = c:FindTool("Sv_Probe")
  R.info(label .. " tools", P.tool_list(c))
  return sv ~= nil and P.regid(sv) == "Saver"
end

local function render()
  local R = U.report(U.join(P.OUT, "probe-render-report.txt"), "TheSongery Xmas probe: render")
  local resolve_ = U.resolve()
  if not resolve_ then R.bad("resolve object", "unavailable") R.finish() return end
  env_lines(R, resolve_)
  local pm = resolve_:GetProjectManager()
  local project = pm:GetCurrentProject()
  if not (project and project:GetName() == P.PROJECT) then
    R.bad("in probe project", "run Probe first (current: " .. tostring(project and project:GetName()) .. ")")
    R.finish()
    return
  end
  R.check("on Fusion page", resolve_:GetCurrentPage() == "fusion", resolve_:GetCurrentPage())

  -- Candidate comp objects, most likely first.
  local cands = {}
  if comp then cands[#cands + 1] = { "global comp", comp } end
  pcall(function()
    local c = fusion and fusion:GetCurrentComp()
    if c then cands[#cands + 1] = { "fusion:GetCurrentComp()", c } end
  end)
  pcall(function()
    local c = resolve_:Fusion():GetCurrentComp()
    if c then cands[#cands + 1] = { "resolve:Fusion():GetCurrentComp()", c } end
  end)
  R.info("comp candidates", tostring(#cands))

  local variants = {
    { "table form", function(c) return c:Render({ Start = 0, End = 3, Wait = true }) end },
    { "positional form", function(c) return c:Render(true, 0, 3) end },
    { "Tool=saver", function(c) return c:Render({ Start = 0, End = 3, Wait = true, Tool = c:FindTool("Sv_Probe") }) end },
  }

  local winner
  for _, cand in ipairs(cands) do
    if diag(R, cand[2], cand[1]) then
      for _, v in ipairs(variants) do
        clear_outputs()
        local t0 = os.time()
        local okCall, ret = pcall(v[2], cand[2])
        local n, names = count_outputs(0, 3)
        R.info(("  %s / %s"):format(cand[1], v[1]), ("call=%s ret=%s files=%d [%s] (~%ds)"):format(
          tostring(okCall), tostring(ret), n, names, os.time() - t0))
        if n == 4 then winner = { cand, v } break end
      end
    end
    if winner then break end
  end

  if winner then
    R.ok("render Savers from a script", winner[1][1] .. " / " .. winner[2][1])
    pcall(function() winner[1][2]:Render({ Start = 724, End = 728, Wait = true }) end)
    local n, names = count_outputs(724, 728)
    R.check("render 724..728", n == 5, names)
    local w, h = U.png_size(U.join(P.FRAMES, "probe0000.png"))
    R.check("saver naming + size (probe0000.png, 1280x456)", w == 1280 and h == 456, ("%sx%s"):format(tostring(w), tostring(h)))
  else
    R.bad("render Savers from a script", "no candidate/variant wrote files")
  end
  R.line("      -> either way, please also try by hand: Fusion menu > Render All Savers")
  R.line("         (frames 0..3 are enough) and tell Claude whether it was enabled and wrote files")
  R.line("         to renders\\_probe\\frames. Do this BEFORE running Probe Cleanup.")

  -- Playback rate again, now that a timeline exists and we're in the project.
  if try_playback_rate(R, project, "render step") then R.ok("playback rate 60", "")
  else R.warnf("playback rate 60", "still refused") end

  -- Deliver page formats (backup render route if Savers can't be scripted).
  R.step("deliver formats", function()
    local fmts = project:GetRenderFormats() or {}
    local names = {}
    for k, v in pairs(fmts) do names[#names + 1] = ("%s(%s)"):format(tostring(k), tostring(v)) end
    table.sort(names)
    R.info("render formats", table.concat(names, " "))
    for k, ext in pairs(fmts) do
      local e = tostring(ext):lower()
      if e == "png" or e == "tif" or e == "tiff" or e == "exr" then
        local codecs = project:GetRenderCodecs(ext) or {}
        local cs = {}
        for ck, cv in pairs(codecs) do cs[#cs + 1] = ("%s=%s"):format(tostring(ck), tostring(cv)) end
        R.info("  codecs " .. tostring(ext), table.concat(cs, "; "))
      end
    end
  end)

  -- No cleanup here: the probe project must stay open for the manual Render All Savers test.
  R.finish()
  R.line("")
  R.line("NEXT: try Fusion > Render All Savers by hand (see above), then run")
  R.line("      Workspace > Scripts > TheSongery Xmas > 3 Probe Cleanup.")
end

-- ==================================================================== cleanup
function P.cleanup(R, resolve_, fromRender)
  local pm = resolve_:GetProjectManager()
  local origName = read_state()
  R.info("original project (state file)", tostring(origName))
  pm:SaveProject()

  local back
  if origName and origName ~= "" then
    back = pm:LoadProject(origName)
    R.info("  LoadProject", tostring(back ~= nil))
    if not back then
      local cur = pm:GetCurrentProject()
      R.info("  CloseProject(current)", tostring(cur and pm:CloseProject(cur)))
      back = pm:LoadProject(origName)
      R.info("  LoadProject after close", tostring(back ~= nil))
    end
    if not back then
      R.info("  projects in folder", table.concat(U.list(pm:GetProjectListInCurrentFolder()), ", "))
    end
  end

  if not back then
    if fromRender then
      R.warnf("re-open original project", "not from the Fusion page")
      resolve_:OpenPage("edit")
      R.finish()
      R.line("")
      R.line("NEXT: on the Edit page, run Workspace > Scripts > TheSongery Xmas > Probe Cleanup.")
      return
    end
    R.bad("re-open original project", tostring(origName))
  else
    R.ok("re-open original project", origName)
  end

  local drp = U.join(P.OUT, "probe.drp")
  local exported = false
  for i, call in ipairs({
    function() return pm:ExportProject(P.PROJECT, drp, false) end,
    function() return pm:ExportProject(P.PROJECT, drp) end,
  }) do
    os.remove(drp)
    local okCall, ret = pcall(call)
    R.info(("  ExportProject form %d"):format(i), ("call=%s ret=%s file=%s"):format(
      tostring(okCall), tostring(ret), tostring(U.exists(drp))))
    if U.exists(drp) then exported = true break end
  end
  R.check("ExportProject (.drp, project closed)", exported, drp)

  local cur = pm:GetCurrentProject()
  if cur and cur:GetName() ~= P.PROJECT then
    R.info("delete probe project", tostring(pm:DeleteProject(P.PROJECT)))
    if U.contains(pm:GetProjectListInCurrentFolder(), P.PROJECT .. "_tmp") then
      pm:DeleteProject(P.PROJECT .. "_tmp")
    end
  end
  R.finish()
end

local function cleanup()
  -- Append to the render report so all of part 2 is in one file.
  local R = U.report(U.join(P.OUT, "probe-cleanup-report.txt"), "TheSongery Xmas probe: cleanup")
  local resolve_ = U.resolve()
  if not resolve_ then R.bad("resolve object", "unavailable") R.finish() return end
  env_lines(R, resolve_)
  P.cleanup(R, resolve_, false)
end

-- ==================================================================== probe tools
function P.regid(t)
  if not t then return nil end
  local ok, a = pcall(function() return t:GetAttrs() end)
  return ok and a and a.TOOLS_RegID or nil
end

function P.tool_list(c)
  local out = {}
  local ok, tools = pcall(function() return c:GetToolList(false) end)
  for _, t in ipairs(ok and U.list(tools) or {}) do
    local a = t:GetAttrs()
    out[#out + 1] = ("%s(%s)"):format(tostring(a.TOOLS_Name), tostring(a.TOOLS_RegID))
  end
  table.sort(out)
  return table.concat(out, " ")
end

-- Clipboard format (what Ctrl+C in the node view produces, like St Paddy's fusion.txt), with
-- absolute paths: pasted Loaders/Savers stay Loaders/Savers, unlike ImportFusionComp.
function P.paste_text()
  return ([[
{
	Tools = ordered() {
		Ld_Back = Loader {
			Clips = {
				Clip {
					ID = "Clip1",
					Filename = "%s",
					FormatID = "PNGFormat",
					Length = 949,
					LengthSetManually = true,
					TrimIn = 0,
					TrimOut = 948,
					ExtendFirst = 0,
					ExtendLast = 0,
					Loop = 0,
					AspectMode = 0,
					Depth = 0,
					TimeCode = 0,
					GlobalStart = 0,
					GlobalEnd = 948
				}
			},
			Inputs = {
				["Clip1.PNGFormat.PostMultiply"] = Input { Value = 1, },
			},
			ViewInfo = OperatorInfo { Pos = { 0, 100 } },
		},
		Sv_Probe = Saver {
			Inputs = {
				ProcessWhenBlendIs00 = Input { Value = 0, },
				Clip = Input {
					Value = Clip {
						Filename = "%s",
						FormatID = "PNGFormat",
						Length = 0,
						Saving = true,
						TrimIn = 0,
						ExtendFirst = 0,
						ExtendLast = 0,
						Loop = 1,
						AspectMode = 0,
						Depth = 0,
						TimeCode = 0,
						GlobalStart = -2000000000,
						GlobalEnd = 0
					},
				},
				OutputFormat = Input { Value = FuID { "PNGFormat" }, },
				["PNGFormat.PreDivide"] = Input { Value = 1, },
				Input = Input { SourceOp = "Ld_Back", Source = "Output", },
			},
			ViewInfo = OperatorInfo { Pos = { 110, 100 } },
		}
	},
	ActiveTool = "Sv_Probe"
}
]]):format(U.compstr(P.BACK0), U.compstr(U.join(P.FRAMES, "probe.png")))
end

-- ==================================================================== dispatch
if MODE == "render" then render()
elseif MODE == "cleanup" then cleanup()
else setup() end
