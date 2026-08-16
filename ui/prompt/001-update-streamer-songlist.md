# Update Streamer Songlist

The streamer songlist is coming out with a new version.

We have cut over from staging to prod, at: `https://streamersonglist.com/`

* Documentation of the new StreamerSongList is in: `E:\code\twitch-overlays\ui\prompt\docs`

Create new StreamerSongList clients/wrappers/etc for the new version. You can call it V2.

Example component using the wrapper: `E:\code\twitch-overlays\ui\src\components\TheSongeryOriginalMusicRaven\TheSongeryOriginalMusicRavenContainer.tsx`

Make a V2 version so it is easy to switch over when the time comes. Hardcode the real prod url now that the cutover has happened.

Here is the access token: `ESnBo-uE6a5m0xNasbrfH8goZoAQFcz_`

Hardcode it for now (just dont commit it), and we will figure out how to keep it safe later.