const { app, BrowserWindow, Menu, session } = require("electron");
const fs = require("fs");
const net = require("net");
const path = require("path");

const allowed = new Set([
    "clipboard-sanitized-write",
    "fullscreen",
    "keyboardLock",
    "pointerLock",
]);
const [port, secret] = process.env.CANOPY_PICTURES.split("/");
delete process.env.CANOPY_PICTURES;
let page = null;
let dialog = null;
let zoom = 1;
let newest = null;
let isWanted = true;

app.setActivationPolicy?.("prohibited");
Menu.setApplicationMenu(null);
fs.rmSync(path.join(app.getPath("userData"), "Preferences"), { force: true });

const canopy = net.connect({
    host: "127.0.0.1",
    port: Number(port),
    noDelay: true,
});
canopy.on("error", () => app.exit());
canopy.on("close", () => app.exit());
canopy.write(secret);

function send() {
    if (!newest || !isWanted) {
        return;
    }

    const { width, height } = newest.getSize();
    const head = Buffer.alloc(8);
    head.writeInt32LE(width, 0);
    head.writeInt32LE(height, 4);
    isWanted = false;
    canopy.write(head);
    canopy.write(newest.toBitmap());
    newest = null;
}

function open(width, height) {
    const own = session.defaultSession;
    own.setPermissionCheckHandler((_, permission) => allowed.has(permission));
    own.setPermissionRequestHandler((_, permission, answer) =>
        answer(allowed.has(permission)),
    );
    own.on("will-download", (event) => event.preventDefault());

    const window = new BrowserWindow({
        width,
        height,
        show: false,
        useContentSize: true,
        enableLargerThanScreen: true,
        webPreferences: {
            offscreen: { deviceScaleFactor: 1 },
            zoomFactor: zoom,
            backgroundThrottling: false,
            disableHtmlFullscreenWindowResize: true,
            sandbox: true,
        },
    });
    window.setContentSize(width, height);
    const contents = window.webContents;
    contents.setFrameRate(60);
    contents.setWindowOpenHandler(() => ({ action: "deny" }));
    contents.removeAllListeners("-run-dialog");
    contents.on("-run-dialog", (_dialog, answer) => {
        dialog = answer;
    });
    contents.on("will-prevent-unload", (event) => event.preventDefault());
    contents.on("did-navigate", () => contents.setZoomFactor(zoom));
    contents.on("paint", (_event, _area, image) => {
        if (image.isEmpty()) {
            contents.invalidate();
            return;
        }

        newest = image;
        send();
    });
    contents.on("destroyed", () => app.exit());
    window.loadURL("about:blank");
    return window;
}

const commands = {
    view(width, height, scale) {
        zoom = scale;

        if (!page) {
            page = open(width, height);
            return;
        }

        page.webContents.setZoomFactor(zoom);
        page.setContentSize(width, height);
        page.webContents.invalidate();
    },
    pause() {
        newest = null;
        page.webContents.stopPainting();
    },
    resume() {
        page.webContents.startPainting();
        page.webContents.invalidate();
    },
    next() {
        isWanted = true;
        send();
    },
};

app.whenReady().then(() => {
    let rest = "";
    canopy.setEncoding("ascii");
    canopy.on("data", (text) => {
        const lines = (rest + text).split("\n");
        rest = lines.pop();

        for (const line of lines) {
            const [name, ...values] = line.split(" ");
            commands[name](...values.map(Number));
        }
    });
});
