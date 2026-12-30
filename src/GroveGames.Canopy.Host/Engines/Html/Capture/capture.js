const address = location.hash.slice(1);
const hasGraphicsCard = !!new OffscreenCanvas(1, 1).getContext("webgl", {
    failIfMajorPerformanceCaveat: true,
});
let track = null;
let wanted = null;
let shown = null;
let work = null;

function show(width, height) {
    wanted = width > 0 ? { width, height } : null;
    work ??= follow().finally(() => (work = null));
    return work;
}

async function follow() {
    while (wanted !== shown) {
        track?.stop();
        track = null;
        shown = wanted;

        if (shown) {
            track = await open(shown);
            send(track).catch((error) => console.error(String(error)));
        }
    }
}

async function open({ width, height }) {
    const own = await chrome.tabs.getCurrent();
    const others = (await chrome.tabs.query({})).filter(
        (tab) => tab.id < own.id,
    );
    const game = others.reduce((last, tab) => (tab.id > last.id ? tab : last));
    const source = await chrome.tabCapture.getMediaStreamId({
        targetTabId: game.id,
    });
    const stream = await navigator.mediaDevices.getUserMedia({
        audio: false,
        video: {
            mandatory: {
                chromeMediaSource: "tab",
                chromeMediaSourceId: source,
                minWidth: width,
                maxWidth: width,
                minHeight: height,
                maxHeight: height,
                maxFrameRate: 60,
            },
        },
    });
    return stream.getVideoTracks()[0];
}

async function send(source) {
    const frames = new MediaStreamTrackProcessor({
        track: source,
        maxBufferSize: 1,
    }).readable.getReader();
    let buffer = new ArrayBuffer(0);

    while (true) {
        const { value: frame, done } = await frames.read();

        if (done) {
            return;
        }

        try {
            const size = frame.allocationSize();

            if (buffer.byteLength !== size) {
                buffer = new ArrayBuffer(size);
            }

            await frame.copyTo(buffer);
            const { width, height } = frame.visibleRect;
            const path = `${width}/${height}/${frame.format}/${hasGraphicsCard ? frame.colorSpace.matrix : "smpte170m"}`;
            frame.close();
            await fetch(`${address}/${path}`, { method: "POST", body: buffer });
        } finally {
            frame.close();
        }
    }
}
