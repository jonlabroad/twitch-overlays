import axios from "axios";
import { GetQueueResponse, GetStreamerResponse, SongListSong } from "./StreamerSongListClient";

// Minimal shapes for the fields of the new API's responses that we actually map from.
export interface StreamerDetailsV2 {
    id: number
    userId: number | null
    platforms: {
        twitch?: { username: string, platformID: string }
    }
}

export interface QueueSongV2 {
    title: string
    artist: string
}

export interface QueueDetailsV2 {
    id: number
    note: string | null
    nonlistSong: string | null
    createdAt: string
    songId: number | null
    streamerId: number
    position: number
    song: QueueSongV2
}

export interface NowPlayingDetailsV2 {
    id: number
    note: string | null
    nonlistSong: string | null
    createdAt: string
    songId: number | null
    streamerId: number
    song: QueueSongV2
}

export interface QueueResponseBodyV2 {
    items: QueueDetailsV2[] | null
    playing: NowPlayingDetailsV2 | null
    total: number
}

export default class StreamerSongListClientV2 {
    private static baseUrl = "https://api.streamersonglist.com";

    // Dev fallback: a long-lived personal access token for HoagieMan5000's own streamer account
    // (generated in the SSL dashboard), used when no `?token=` URL param is present.
    private static devFallbackToken = "ESnBo-uE6a5m0xNasbrfH8goZoAQFcz_";

    private readonly accessToken: string;

    constructor(accessToken?: string | null) {
        this.accessToken = accessToken || StreamerSongListClientV2.devFallbackToken;
    }

    private get authHeaders() {
        // The staging API uses a custom "Streamer" auth scheme, not the standard OAuth "Bearer".
        return { Authorization: `Streamer ${this.accessToken}` };
    }

    public async getTwitchStreamer(username: string): Promise<GetStreamerResponse> {
        const response = await axios.get<StreamerDetailsV2>(`${StreamerSongListClientV2.baseUrl}/streamers`, {
            headers: this.authHeaders,
            params: {
                streamer_name: username.toLowerCase(),
                platform: "twitch",
            },
        });

        const streamer = response.data;
        return {
            id: streamer.id,
            userId: streamer.userId ?? 0,
            name: streamer.platforms?.twitch?.username ?? username,
        };
    }

    public async getQueue(streamerId: number): Promise<GetQueueResponse> {
        const response = await axios.get<QueueResponseBodyV2>(`${StreamerSongListClientV2.baseUrl}/queue`, {
            headers: this.authHeaders,
            params: {
                streamer_id: streamerId,
            },
        });

        const toSongListSong = (item: QueueDetailsV2 | NowPlayingDetailsV2, position: number): SongListSong => ({
            id: item.id,
            note: item.note ?? "",
            botRequestBy: "",
            nonlistSong: item.nonlistSong ?? "",
            donationAmount: 0,
            createdAt: item.createdAt,
            songId: item.songId ?? 0,
            streamerId: item.streamerId,
            position,
            song: {
                id: item.songId ?? 0,
                artist: item.song.artist,
                title: item.song.title,
                attributeIds: [],
                createdAt: item.createdAt,
            },
        });

        // V1 consumers expect the currently-playing song at list[0]; V2 returns it separately as `playing`.
        const list: SongListSong[] = [
            ...(response.data.playing ? [toSongListSong(response.data.playing, 0)] : []),
            ...(response.data.items ?? []).map((item) => toSongListSong(item, item.position)),
        ];

        return {
            list,
            status: {} as GetQueueResponse["status"],
        };
    }
}
