// ABOUTME: Schedules read-only operation refreshes as fresh inbound circuit activities.
// ABOUTME: Keeps one callback outstanding and stops on disconnect, failure or disposal without replay.

export function create(dotNet) {
    let generation = null;
    let timer = null;
    let inFlight = false;
    let disposed = false;

    function schedule() {
        if (!disposed && generation !== null && !inFlight) {
            timer = setTimeout(refresh, 2000);
        }
    }

    async function refresh() {
        timer = null;
        if (disposed || generation === null || inFlight) return;
        inFlight = true;
        const current = generation;
        try {
            const keepRefreshing = await dotNet.invokeMethodAsync("RefreshOperationFromBrowserAsync", current);
            if (!keepRefreshing && generation === current) generation = null;
        } catch {
            // A failed circuit call is not safe to retry automatically after reconnect.
            generation = null;
        } finally {
            inFlight = false;
            schedule();
        }
    }

    return {
        watch(value) {
            clearTimeout(timer);
            timer = null;
            generation = Number.isSafeInteger(value) && value > 0 ? value : null;
            schedule();
        },
        dispose() {
            disposed = true;
            generation = null;
            clearTimeout(timer);
            timer = null;
            dotNet = null;
        }
    };
}
