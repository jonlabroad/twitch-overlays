-- TheSongery Xmas: the one place for project values. Every Resolve script and verify.py agree with
-- these (verify.py has its own copy of the sizes/range at the top; keep them in sync).
-- Usage (from a script loaded via the menu stub):  local C = U.load(<this file>)(U)

return function(U)
  local ROOT  = U.root()                                   -- …\theSongeryOriginalMusicXmas
  local RAVEN = U.join(U.parent(ROOT), "baseRavenAnimation")

  local C = {
    root = ROOT,

    -- Resolve project (same shape as OriginalMusicRavenStPaddys)
    project = "OriginalMusicRavenXmas",
    timeline = "Xmas",
    timelineWidth = 1410,
    timelineHeight = 502,
    fps = 60,

    -- Frames rendered: 0..947 = 948 frames, like St Paddy's export/ and the React player
    -- (hold 726, outro from 727). Unity renders 0..948; frame 948 is ignored.
    first = 0,
    last = 947,

    -- Comp source (clipboard format, path tokens) and the tokens it uses.
    compFile = U.join(ROOT, "davinci", "fusion", "Xmas.comp"),
    tokens = {
      { "XmasRoot:", ROOT .. "\\" },
      { "RavenBase:", RAVEN .. "\\" },
    },

    -- Base clip on the timeline (only gives the Fusion clip its length; the comp reads frames
    -- through its own Loaders).
    baseSequence = U.join(RAVEN, "images", "TheSongeryOriginalMusic%03d.png"),
    baseSequenceFrames = 949,

    -- Every per-frame input the comp reads (checked before rendering). %d-style patterns.
    inputs = {
      { name = "Base",  pattern = U.join(RAVEN, "images", "TheSongeryOriginalMusic%03d.png") },
      { name = "Back",  pattern = U.join(ROOT, "renders", "Back", "Xmas_Back_%04d.png") },
      { name = "Pile",  pattern = U.join(ROOT, "renders", "Pile", "Xmas_Pile_%04d.png") },
      { name = "Caps",  pattern = U.join(ROOT, "renders", "Caps", "Xmas_Caps_%04d.png") },
      { name = "Front", pattern = U.join(ROOT, "renders", "Front", "Xmas_Front_%04d.png") },
      { name = "Hat",   file = U.join(ROOT, "davinci", "assets", "hat.png"), size = { 970, 801 } },
    },

    -- Savers (Saver appends a 4-digit frame number to the file name).
    outputs = {
      { saver = "SaveDelivery", dir = U.join(ROOT, "renders", "export"),
        name = "TheSongeryOriginalMusicXmas", width = 1080, height = 385 },
      { saver = "SaveNative", dir = U.join(ROOT, "renders", "export-native"),
        name = "TheSongeryOriginalMusicXmas", width = 1280, height = 456 },
    },

    -- Tools the comp must contain after Load Comp, with their Fusion RegID.
    expectTools = {
      Canvas = "Background",
      Ld_Back = "Loader", Ld_Pile = "Loader", Ld_Caps = "Loader", Ld_Base = "Loader", Ld_Hat = "Loader", Ld_Front = "Loader",
      Mg_Back = "Merge", Mg_Pile = "Merge", Mg_Caps = "Merge", Mg_Base = "Merge", Mg_Hat = "Merge", Mg_Front = "Merge",
      Hat_Fit = "Transform", Hat_Track = "Transform", Hat_Canvas = "Background",
      Hat_Place = "Merge", Hat_Resize = "BetterResize",
      Composite = "PipeRouter",
      Rs_Delivery = "BetterResize",
      SaveDelivery = "Saver", SaveNative = "Saver",
      MediaOut1 = "MediaOut",
    },

    -- Hat Check: frames where a badly fitted hat shows (the hat is visible 170..852):
    -- first frames, steep tilts, the flip-flop (503..596), max tilt 617, hold, takeoff.
    hatCheckFrames = { 175, 250, 321, 450, 530, 591, 596, 617, 726, 800, 836, 846 },
    hatCheckDir = U.join(ROOT, "renders", "hat-check"),

    logs = U.join(ROOT, "renders", "_logs"),
  }

  function C.log(step) return U.join(C.logs, step .. "-report.txt") end

  -- Expand path tokens for pasting into Resolve (comp string literals need doubled backslashes).
  function C.expand(text)
    for _, t in ipairs(C.tokens) do text = U.replace(text, t[1], U.compstr(t[2])) end
    return text
  end

  -- Reverse of expand, for Save Comp.
  function C.tokenize(text)
    for _, t in ipairs(C.tokens) do
      text = U.replace(text, U.compstr(t[2]), t[1])
      text = U.replace(text, (t[2]:gsub("\\", "/")), t[1])   -- forward-slash variant
    end
    return text
  end

  return C
end
