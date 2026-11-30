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

const spritesheetPattern = "TheSongeryOriginalMusicXmas-{n}.json";
const spritesheetCount = 3; // sheets in public/images/originalMusicRavenXmas (pack.mjs --ship checks this)
const spritesheetFiles = Array.from({ length: spritesheetCount }, (_, i) =>
  spritesheetPattern.replace("{n}", String(i))
);

// Animation configuration
const animationConfig = {
  path: "images/originalMusicRavenXmas",
  spritesheetFiles,
  totalFrames: 948,
  fps: 60,
  loop: false,
};

export interface IProps {}

export const TheSongeryOriginalMusicRavenXmas = (props: IProps) => {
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
          animationController.setFrame(0);
          animationController.playToFrame(726);
          setActivated(true);
        }
      }, 1000);
    } else if (activated && !isOriginal(currentListSongRef)) {
      if (animationController) {
        animationController.setFrame(727);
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
