import React, { useReducer } from "react"
import { useStreamerSongListEvents } from "../hooks/streamersonglistHooks";
import { songListStateReducer } from "../state/SongListReducer";
import { defaultSongListState, SongListState } from "../state/SongListState";
import { SongListStateContext } from "../state/SongListStateContext";
import { useStreamer } from "../util/Query";

export interface StreamerSongListContainerProps {
    children: JSX.Element | JSX.Element[]
}

export const StreamerSongListContainer = (props: StreamerSongListContainerProps) => {
    const { children } = props;

    const [songListState, songListStateDispatch] = useReducer(songListStateReducer, {
        ...defaultSongListState,
    } as SongListState);

    const streamer = useStreamer() ?? "";
    console.log({ streamer });

    useStreamerSongListEvents(streamer, songListStateDispatch);

    return <React.Fragment>
        <SongListStateContext.Provider
            value={{
                state: songListState,
                dispatch: songListStateDispatch,
            }}
        >
            {children}
        </SongListStateContext.Provider>
    </React.Fragment>
}