/* global signalR */

const RETRY_MS = [0, 1000, 2000, 4000, 8000];
const BANNER_AFTER_MS = 1500;
const delayFor = attempt => RETRY_MS[Math.min(attempt, RETRY_MS.length - 1)];

/**
 * Keeps a connection to the room for as long as the page is open. Every push is the complete state, and the
 * server sends one on each connect, so there is nothing to catch up on after a drop.
 */
export function connectLive(code, { onState, onRemoved, banner }) {
    const connection = new signalR.HubConnectionBuilder()
        .withUrl(`/hubs/game?code=${encodeURIComponent(code)}`)
        .withAutomaticReconnect({ nextRetryDelayInMilliseconds: context => delayFor(context.previousRetryCount) })
        .configureLogging(signalR.LogLevel.None)
        .build();
    connection.keepAliveIntervalInMilliseconds = 5000;
    connection.serverTimeoutInMilliseconds = 15000;

    let stopped = false;
    let starting = false;
    let bannerTimer = 0;

    // A drop shorter than this needs no mention.
    const setOffline = offline => {
        clearTimeout(bannerTimer);
        if (offline) bannerTimer = setTimeout(() => { banner.hidden = false; }, BANNER_AFTER_MS);
        else banner.hidden = true;
    };

    async function start() {
        if (starting || stopped) return;
        starting = true;
        for (let attempt = 1; !stopped; attempt++) {
            try {
                await connection.start();
                setOffline(false);
                break;
            } catch {
                if (attempt === 1) setOffline(true);
                await new Promise(resolve => setTimeout(resolve, delayFor(attempt)));
            }
        }
        starting = false;
    }

    connection.on("State", onState);
    connection.on("Removed", () => {
        stopped = true;
        connection.stop();
        onRemoved();
    });
    connection.onreconnecting(() => setOffline(true));
    connection.onreconnected(() => setOffline(false));
    connection.onclose(() => { if (!stopped) start(); });
    start();

    return {
        /** Phones cut connections while locked. On return, retry now instead of waiting for the next attempt. */
        async wake() {
            if (connection.state === signalR.HubConnectionState.Reconnecting) await connection.stop();
            else if (connection.state === signalR.HubConnectionState.Disconnected) start();
        },
    };
}
