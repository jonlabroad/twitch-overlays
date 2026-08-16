import React from "react"
import { StreamerSongListContainerV2 } from "../StreamerSongListContainerV2"
import { CurrentSongery } from "./CurrentSongery"

export interface CurrentSongeryContainerProps {

}

export const CurrentSongeryContainer = (props: CurrentSongeryContainerProps) => {
    return <StreamerSongListContainerV2>
        <CurrentSongery />
    </StreamerSongListContainerV2>
}