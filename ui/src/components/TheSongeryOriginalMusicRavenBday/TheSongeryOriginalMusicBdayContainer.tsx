import React from "react"
import { StreamerSongListContainerV2 } from "../StreamerSongListContainerV2"
import { TheSongeryOriginalMusicBday } from "./TheSongeryOriginalMusicBday"

export interface TheSongeryOriginalMusicBdayContainerProps {

}

export const TheSongeryOriginalMusicBdayContainer = (props: TheSongeryOriginalMusicBdayContainerProps) => {
    return <StreamerSongListContainerV2>
        <TheSongeryOriginalMusicBday />
    </StreamerSongListContainerV2>
}