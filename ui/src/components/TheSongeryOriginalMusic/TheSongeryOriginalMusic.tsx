import React, { useContext, useEffect, useRef, useState } from "react"
import { AnimateCC, GetAnimationObjectParameter } from "react-adobe-animate"
import { SongListStateContext } from "../../state/SongListStateContext";

const delay = 1.5;

function isOriginal(currentListSongRef: any) {
    return currentListSongRef.current && (currentListSongRef.current.artist === "Hoagie Man" || currentListSongRef.current.artist.toLowerCase().includes("the songery"));
}

export interface TheSongeryOriginalMusicProps {
}

export const TheSongeryOriginalMusic = (props: TheSongeryOriginalMusicProps) => {
    const [animationObject, getAnimationObject] = useState<GetAnimationObjectParameter | null>(null);

    const [activated, setActivated] = useState(false);

    const songListContext = useContext(SongListStateContext);
    const currentListSongRef = useRef(songListContext.state.songQueue?.nowPlaying?.song);

    const currentListSong = songListContext.state.songQueue?.nowPlaying?.song;

    useEffect(() => {
        currentListSongRef.current = currentListSong;
    }, [currentListSong])

    useEffect(() => {
        // Queue refetches produce a new `currentListSong` object on every event, re-running this
        // effect while the same song is still playing. Without clearing the previous timer, stale
        // scheduled callbacks fire later with an outdated `activated` closure and restart the intro.
        let timer: ReturnType<typeof setTimeout> | undefined;

        if (!activated && isOriginal(currentListSongRef)) {
            timer = setTimeout(() => {
                if (animationObject?.initialized) {
                    animationObject.start();
                    setActivated(true);
                }
            }, 1000);
        } else if (activated && !isOriginal(currentListSongRef)) {
            animationObject.reverse();
            setActivated(false);
        }

        return () => {
            if (timer) {
                clearTimeout(timer);
            }
        };
    }, [currentListSong, animationObject]);

    return <React.Fragment>
        <AnimateCC
            animationName="logoAnimHtmlYellow"
            getAnimationObject={getAnimationObject}
            paused={false}
        />
    </React.Fragment>
};