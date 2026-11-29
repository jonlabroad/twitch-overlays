-- Menu entry "2 Probe Render": run probe.lua in render mode (from the Fusion page).
PROBE_MODE = "render"
local f = assert(loadfile(XMAS_ROOT .. [[\davinci\scripts\probe.lua]]))
setfenv(f, getfenv(1))
f()
