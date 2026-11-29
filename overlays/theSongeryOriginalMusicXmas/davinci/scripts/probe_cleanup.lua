-- Menu entry "3 Probe Cleanup": run probe.lua in cleanup mode (from the Edit page).
PROBE_MODE = "cleanup"
local f = assert(loadfile(XMAS_ROOT .. [[\davinci\scripts\probe.lua]]))
setfenv(f, getfenv(1))
f()
