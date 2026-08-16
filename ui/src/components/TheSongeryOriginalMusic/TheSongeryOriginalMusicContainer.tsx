import React from "react"
import { StreamerSongListContainerV2 } from "../StreamerSongListContainerV2"
import { TheSongeryOriginalMusic } from "./TheSongeryOriginalMusic"

export interface TheSongeryOriginalMusicContainerProps {

}

export const TheSongeryOriginalMusicContainer = (props: TheSongeryOriginalMusicContainerProps) => {
    return <StreamerSongListContainerV2>
        <TheSongeryOriginalMusic />
    </StreamerSongListContainerV2>
}