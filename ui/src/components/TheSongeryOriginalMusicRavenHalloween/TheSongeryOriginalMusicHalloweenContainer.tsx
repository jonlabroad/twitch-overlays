import React from "react"
import { StreamerSongListContainerV2 } from "../StreamerSongListContainerV2"
import { TheSongeryOriginalMusicHalloween } from "./TheSongeryOriginalMusicHalloween"

export interface TheSongeryOriginalMusicHalloweenContainerProps {

}

export const TheSongeryOriginalMusicHalloweenContainer = (props: TheSongeryOriginalMusicHalloweenContainerProps) => {
    return <StreamerSongListContainerV2>
        <TheSongeryOriginalMusicHalloween />
    </StreamerSongListContainerV2>
}