import React, { useContext, useEffect, useRef, useState } from "react";
import { SongListStateContext } from "../../state/SongListStateContext";
import {
  PixiSpritesheetAnimation,
  PixiAnimationController
} from "../../util/PixiSpritesheetAnimation";

function isOriginal(currentListSongRef: any) {
  return (
    currentListSongRef.current &&
    (currentListSongRef.current.artist === "Hoagie Man" ||
      currentListSongRef.current.artist.toLowerCase().includes("the songery"))
  );
}

const spritesheetPattern = "TheSongeryOriginalMusicBdayHat-{n}.json";
const spritesheetCount = 7;
const spritesheetFiles = Array.from({ length: spritesheetCount }, (_, i) =>
  spritesheetPattern.replace("{n}", String(i))
);

// Bday atlas has 475 frames total (vs. Raven's 1000); hold/outro frames scaled proportionally from Raven's 726/727.
const totalFrames = 475;
const holdFrame = 360;
const outroStartFrame = 361;
const startFrame = 0;

// Animation configuration
const animationConfig = {
  path: "images/originalMusicRavenBdayHat",
  spritesheetFiles,
  totalFrames,
  fps: 30,
  loop: false,
};

export interface TheSongeryOriginalMusicBdayProps {}

export const TheSongeryOriginalMusicBday = (props: TheSongeryOriginalMusicBdayProps) => {
  const canvasRef = useRef<HTMLDivElement>(null);
  const animationRef = useRef<PixiSpritesheetAnimation | null>(null);
  const [animationController, setAnimationController] =
    useState<PixiAnimationController | null>(null);

  const [activated, setActivated] = useState(false);

  const songListContext = useContext(SongListStateContext);
  const currentListSongRef = useRef(
    songListContext.state.songQueue?.nowPlaying?.song,
  );

  const currentListSong = songListContext.state.songQueue?.nowPlaying?.song;

  // Initialize PixiJS Animation
  useEffect(() => {
    if (!canvasRef.current) return;

    const containerElement = canvasRef.current;

    const initAnimation = async () => {
      // Create animation instance
      const animation = new PixiSpritesheetAnimation(animationConfig);

      animationRef.current = animation;

      // Initialize and get controller
      const controller = await animation.initialize(containerElement);
      setAnimationController(controller);

      // Expose to window for external control (e.g., WebSocket)
      (window as any).ravenAnimationController = controller;
    };

    initAnimation();

    // Cleanup
    return () => {
      if (animationRef.current) {
        animationRef.current.destroy();
        animationRef.current = null;
      }
    };
  }, []);

  useEffect(() => {
    currentListSongRef.current = currentListSong;
  }, [currentListSong]);

  useEffect(() => {
    // Queue refetches produce a new `currentListSong` object on every event, re-running this
    // effect while the same song is still playing. Without clearing the previous timer, stale
    // scheduled callbacks fire later with an outdated `activated` closure and restart the intro.
    let timer: ReturnType<typeof setTimeout> | undefined;

    if (!activated && isOriginal(currentListSongRef)) {
      timer = setTimeout(() => {
        if (animationController?.initialized) {
          animationController.setFrame(startFrame);
          animationController.playToFrame(holdFrame);
          setActivated(true);
        }
      }, 1000);
    } else if (activated && !isOriginal(currentListSongRef)) {
      if (animationController) {
        animationController.setFrame(outroStartFrame);
        animationController.play();
        setActivated(false);
      }
    }

    return () => {
      if (timer) {
        clearTimeout(timer);
      }
    };
  }, [currentListSong, animationController, activated]);

  return <div ref={canvasRef} style={{ width: "100%", height: "100%" }} />;
};