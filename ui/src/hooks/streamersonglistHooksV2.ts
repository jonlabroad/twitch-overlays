import { useEffect, useRef, useState } from 'react';
import { Centrifuge } from 'centrifuge';
import StreamerSongListClientV2 from '../service/StreamerSongListClientV2';
import { UpdateSongQueueAction } from '../state/SongListReducer';

const EVENTS_URL = "wss://events.streamersonglist.com/connection/websocket";
const QUEUE_EVENT_TYPES = ["queue_add", "queue_remove", "queue_update"];

export const useStreamerSongListEventsV2 = (streamer: string, token: string | null | undefined, dispatch: any) => {
    const centrifugeRef = useRef<Centrifuge | undefined>(undefined);

    const [streamerId, setStreamerId] = useState<number | undefined>(undefined);

    const getQueue = async (id: number) => {
        const client = new StreamerSongListClientV2(token);
        const queue = await client.getQueue(id);

        dispatch({
            type: "update_songqueue",
            queue
        } as UpdateSongQueueAction);

        return queue;
    }

    useEffect(() => {
        async function getStreamer() {
            if (streamer) {
                const client = new StreamerSongListClientV2(token);
                const sslInfo = await client.getTwitchStreamer(streamer);
                setStreamerId(sslInfo.id);
            }
        }
        getStreamer();
    }, [streamer, token]);

    useEffect(() => {
        if (streamerId) {
            getQueue(streamerId);
        }
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [streamerId]);

    useEffect(() => {
        if (!streamerId) {
            return;
        }

        console.log({ streamerId });
        console.log("Connecting to SSL events");
        const centrifuge = new Centrifuge(EVENTS_URL);
        centrifugeRef.current = centrifuge;

        // Full queue refetch on any queue event, mirroring the V1 socket.io behavior.
        const sub = centrifuge.newSubscription(`streamer:${streamerId}-queue`);
        sub.on('publication', (ctx: any) => {
            const event = ctx?.data as { type?: string } | undefined;
            if (event?.type && QUEUE_EVENT_TYPES.includes(event.type)) {
                console.log(event.type);
                getQueue(streamerId);
            }
        });
        sub.subscribe();
        centrifuge.connect();

        return () => {
            sub.unsubscribe();
            centrifuge.disconnect();
        };
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [streamerId]);
}
