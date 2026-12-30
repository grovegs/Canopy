const net = require("net");
const pictures = require("./pictures.node");

const slots = 3;
const messageSize = 24;
const patience = 30;
const kinds = { surfaces: 1, frame: 2, welcome: 10, release: 11 };

exports.connect = (path, service, contents) => {
    const canopy = net.connect({ path });
    const busy = new Array(slots).fill(false);
    const copies = [];
    let pool = null;
    let waiting = null;
    let view = null;
    let skipped = 0;
    let isWelcome = false;
    let rest = Buffer.alloc(0);

    function send(kind, a, b) {
        const message = Buffer.alloc(messageSize);
        message.writeUInt32LE(kind, 0);
        message.writeUInt32LE(a, 4);
        message.writeUInt32LE(b, 8);
        canopy.write(message);
    }

    function keep(texture) {
        waiting?.release();
        waiting = texture;
    }

    function show() {
        if (!waiting || !isWelcome) {
            return;
        }

        const { visibleRect } = waiting.textureInfo;
        const { width, height } = view;

        if (visibleRect.width < width || visibleRect.height < height) {
            keep(null);
            return;
        }

        if (pool?.width !== width || pool?.height !== height) {
            if (!pictures.resize(width, height)) {
                keep(null);
                return;
            }

            pool = { width, height };
            busy.fill(false);
            send(kinds.surfaces, width, height);
        }

        const slot = busy.indexOf(false);

        if (slot < 0) {
            return;
        }

        const texture = waiting;
        waiting = null;
        skipped = 0;

        if (
            !pictures.copy(
                texture.textureInfo.handle.ioSurface,
                slot,
                visibleRect.x,
                visibleRect.y,
            )
        ) {
            texture.release();
            return;
        }

        busy[slot] = true;
        copies.push({ texture, slot, pool });
    }

    function receive(kind, slot) {
        if (kind === kinds.welcome) {
            isWelcome = true;
        } else if (kind === kinds.release) {
            busy[slot] = false;

            if (skipped >= patience) {
                skipped = 0;
                contents.startPainting();
                contents.invalidate();
            }
        }

        show();
    }

    pictures.start(service, () => {
        const { texture, slot, pool: owner } = copies.shift();
        texture.release();

        if (owner === pool) {
            send(kinds.frame, slot, 0);
        }
    });
    canopy.on("error", () => {});
    canopy.on("data", (data) => {
        rest = Buffer.concat([rest, data]);

        while (rest.length >= messageSize) {
            receive(rest.readUInt32LE(0), rest.readUInt32LE(4));
            rest = rest.subarray(messageSize);
        }
    });

    return (texture, size) => {
        view = size;
        keep(texture);
        show();

        if (waiting && ++skipped === patience) {
            keep(null);
            contents.stopPainting();
        }
    };
};
