import { useLocation } from "react-router";

export function useStreamer() {
    const query = useQuery();
    const streamer = query.get("streamer");
    return streamer;    
}

export function useAccessToken() {
    const query = useQuery();
    const token = query.get("token");
    return token;
}

export function useQuery() {
    return new URLSearchParams(useLocation().search);
}

/** Optional `?theme=` override (e.g. `xmas`), lower-cased; null when absent. */
export function useThemeOverride() {
    const query = useQuery();
    const theme = query.get("theme");
    return theme ? theme.toLowerCase() : null;
}
