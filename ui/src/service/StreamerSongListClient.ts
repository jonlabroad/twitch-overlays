import axios from "axios";

export interface GetStreamerResponse {
    id: number
    userId: number
    name: string
}

export interface SongInfo {
    artist: string
    attributeIds: any[]
    createdAt: string
    id: number
    title: string
}

export interface SongListSong {
        id: number
        note: string
        botRequestBy: string
        nonlistSong: string
        donationAmount: number
        createdAt: string
        songId: number
        streamerId: number
        position: number
        song: SongInfo
}

export interface GetQueueResponse {
    list: SongListSong[],
    // The song actually playing right now, independent of queue position; null when nothing is playing.
    nowPlaying: SongListSong | null,
    status: {
        string: number
    },
}

export default class StreamerSongListClient {
    private static baseUrl = "https://api.streamersonglist.com";

    public async getTwitchStreamer(username: string): Promise<GetStreamerResponse> {
        const response = await axios.get(`${StreamerSongListClient.baseUrl}/v1/streamers/${username.toLowerCase()}?platform=twitch`);
        return response.data;
    }

    public async getQueue(streamerId: number): Promise<GetQueueResponse> {
        const response = await axios.get(`${StreamerSongListClient.baseUrl}/v1/streamers/${streamerId}/queue`);
        const data = response.data as GetQueueResponse;
        // V1's API puts the currently-playing song at list[0]; there's no separate now-playing field.
        return { ...data, nowPlaying: data.list[0] ?? null };
    }
}
