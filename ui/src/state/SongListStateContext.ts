import { createContext } from "react";
import { defaultSongListState, SongListStateContextType } from "./SongListState";

export const SongListStateContext = createContext<SongListStateContextType>({
    dispatch: undefined,
    state: defaultSongListState,
});
