const { app, BrowserWindow, Menu, session } = require("electron");
const fs = require("fs");
const net = require("net");
const path = require("path");
const { setTimeout: delay } = require("timers/promises");

const allowed = new Set([
    "clipboard-sanitized-write",
    "fullscreen",
    "keyboardLock",
    "pointerLock",
]);
const frame = (width, height) =>
    `data:text/html,${encodeURIComponent(`<body style="margin:0;background:#000;overflow:hidden"><webview src="about:blank" style="position:fixed;width:${width}px;height:${height}px"></webview>`)}`;
const patience = 2000;
const room = 2048;
const mark =
    "html::after { all: initial !important; content: '' !important; position: fixed !important; left: 0 !important; top: 0 !important; width: 8px !important; height: 8px !important; background: #f0f !important; z-index: 2147483647 !important }";
const whenDrawn = `new Promise((drawn) => {
    const draw = () => requestAnimationFrame(() => requestAnimationFrame(drawn));
    document.readyState === "complete" ? draw() : addEventListener("load", draw);
})`;
const whenFittedInside = ({ width }, zoom) => `new Promise((drawn) => {
    const check = () => {
        const isFitted =
            Math.abs(devicePixelRatio - ${zoom}) < 0.01 &&
            Math.abs(innerWidth * ${zoom} - ${width}) < ${zoom} + 1;
        isFitted ? drawn() : requestAnimationFrame(check);
    };
    check();
})`;
const whenFitted = ({ width, height }) => `(async () => {
    const next = () => new Promise((done) => {
        requestAnimationFrame(done);
        setTimeout(done, 100);
    });
    const { style } = document.querySelector("webview");
    style.width = "${width}px";
    style.height = "${height}px";
    await next();
    await next();
})()`;
const [port, secret] = process.env.CANOPY_PICTURES.split("/");
delete process.env.CANOPY_PICTURES;
const surfaces = process.env.CANOPY_SURFACES?.split("\n");
delete process.env.CANOPY_SURFACES;
let window = null;
let game = null;
let isDrawn = false;
let visits = 0;
let dialog = null;
let zoom = 1;
let newest = null;
let isWanted = true;
let isPaused = false;
let isResizing = false;
let isFitted = true;
let view = null;
let shown = null;
let whenPainted = null;
let showing = Promise.resolve();

app.setActivationPolicy?.("prohibited");
Menu.setApplicationMenu(null);
app.commandLine.appendSwitch("disable-features", "RenderDocument");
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

async function resize() {
    if (isResizing) {
        return;
    }

    isResizing = true;
    const contents = window.webContents;

    while (shown !== view) {
        const next = view;
        contents.stopPainting();
        game?.setZoomFactor(zoom);
        await contents.executeJavaScript(whenFitted(next));
        shown = next;

        if (isPaused) {
            continue;
        }

        isFitted = false;
        contents.startPainting();
        await waitForGame(whenFittedInside(next, zoom));
        await show();
        await paint(patience);
        isFitted = true;
        await paint(100);
    }

    isResizing = false;

    if (!isPaused) {
        contents.startPainting();
        contents.invalidate();
    }
}

function paint(limit) {
    const painted = new Promise((done) => {
        whenPainted = done;
    });
    window.webContents.invalidate();
    return Promise.race([painted, delay(limit)]);
}

function ask(method, parameters) {
    return Promise.race([
        game?.debugger
            .sendCommand(method, parameters)
            .catch(() => delay(patience)),
        delay(patience),
    ]);
}

function show() {
    showing = showing.then(prove).catch(() => {});
    return showing;
}

async function prove() {
    const end = Date.now() + patience;
    const style = await game.insertCSS(mark, { cssOrigin: "user" });
    await waitForMark(true, end);
    await game.removeInsertedCSS(style);
    await waitForMark(false, end);
    window.webContents.stopPainting();

    if (!isPaused) {
        window.webContents.startPainting();
    }
}

async function waitForMark(isExpected, end) {
    while (Date.now() < end) {
        const corner = await Promise.race([
            window.webContents.capturePage({ x: 0, y: 0, width: 4, height: 4 }),
            delay(Math.max(0, end - Date.now())),
        ]);

        if (corner && !corner.isEmpty()) {
            const [blue, green, red] = corner.toBitmap();

            if ((red > 200 && blue > 200 && green < 60) === isExpected) {
                return;
            }
        }

        await delay(8);
    }
}

function waitForGame(expression) {
    return ask("Runtime.evaluate", { awaitPromise: true, expression });
}

function open() {
    const own = session.defaultSession;
    own.setPermissionCheckHandler((_, permission) => allowed.has(permission));
    own.setPermissionRequestHandler((_, permission, answer) =>
        answer(allowed.has(permission)),
    );
    own.on("will-download", (event) => event.preventDefault());

    shown = view;
    window = new BrowserWindow({
        width: room,
        height: room,
        show: false,
        useContentSize: true,
        enableLargerThanScreen: true,
        webPreferences: {
            offscreen: {
                deviceScaleFactor: 1,
                useSharedTexture: Boolean(surfaces),
            },
            backgroundThrottling: false,
            disableHtmlFullscreenWindowResize: true,
            sandbox: true,
            webviewTag: true,
        },
    });
    window.setContentSize(room, room);
    const contents = window.webContents;
    contents.setFrameRate(60);
    contents.on("will-attach-webview", (_event, preferences) => {
        preferences.backgroundThrottling = false;
        preferences.disableHtmlFullscreenWindowResize = true;
        preferences.sandbox = true;
        preferences.zoomFactor = zoom;
    });
    contents.on("did-attach-webview", async (_event, attached) => {
        start(attached);
        contents.debugger.attach();
        await contents.debugger.sendCommand(
            "Emulation.setFocusEmulationEnabled",
            { enabled: true },
        );
        await contents.executeJavaScript(
            'document.querySelector("webview").focus()',
        );
    });
    const share = surfaces
        ? require("./surfaces").connect(...surfaces, contents)
        : null;
    contents.on("paint", (event, _area, image) => {
        whenPainted?.();

        if (!isDrawn || !isFitted) {
            event.texture?.release();
            return;
        }

        if (event.texture) {
            share(event.texture, shown);
            return;
        }

        if (image.isEmpty()) {
            contents.invalidate();
            return;
        }

        newest = image.crop({ x: 0, y: 0, ...shown });
        send();
    });
    contents.on("destroyed", () => app.exit());
    window.loadURL(frame(shown.width, shown.height));
}

function start(contents) {
    game = contents;
    game.setZoomFactor(zoom);
    game.setWindowOpenHandler(() => ({ action: "deny" }));
    game.removeAllListeners("-run-dialog");
    game.on("-run-dialog", (_dialog, answer) => {
        dialog = answer;
    });
    game.on("will-prevent-unload", (event) => event.preventDefault());
    game.debugger.attach();
    game.on("did-navigate", async (_event, url) => {
        game.setZoomFactor(zoom);

        if (url === "about:blank") {
            return;
        }

        const visit = ++visits;
        isDrawn = false;
        await waitForGame(whenDrawn);
        await show();

        if (visit !== visits) {
            return;
        }

        isDrawn = true;
        window.webContents.invalidate();
    });
    game.on("destroyed", () => app.exit());
}

const commands = {
    view(width, height, scale) {
        const fit = Math.min(1, room / width, room / height);
        zoom = scale * fit;
        view =
            fit === 1
                ? { width, height }
                : {
                      width: Math.floor((width * fit) / 2) * 2,
                      height: Math.floor((height * fit) / 2) * 2,
                  };

        if (!window) {
            open();
            return;
        }

        resize();
    },
    reload() {
        game?.reloadIgnoringCache();
    },
    pause() {
        isPaused = true;
        newest = null;
        window.webContents.stopPainting();
    },
    resume() {
        isPaused = false;

        if (isResizing) {
            return;
        }

        window.webContents.startPainting();
        window.webContents.invalidate();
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
