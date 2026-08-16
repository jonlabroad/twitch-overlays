import React, { useReducer } from "react"
import { useStreamerSongListEventsV2 } from "../hooks/streamersonglistHooksV2";
import { songListStateReducer } from "../state/SongListReducer";
import { defaultSongListState, SongListState } from "../state/SongListState";
import { SongListStateContext } from "../state/SongListStateContext";
import { useAccessToken, useStreamer } from "../util/Query";

export interface StreamerSongListContainerV2Props {
    children: JSX.Element | JSX.Element[]
}

export const StreamerSongListContainerV2 = (props: StreamerSongListContainerV2Props) => {
    const { children } = props;

    const [songListState, songListStateDispatch] = useReducer(songListStateReducer, {
        ...defaultSongListState,
    } as SongListState);

    const streamer = useStreamer() ?? "";
    const token = useAccessToken();

    useStreamerSongListEventsV2(streamer, token, songListStateDispatch);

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
