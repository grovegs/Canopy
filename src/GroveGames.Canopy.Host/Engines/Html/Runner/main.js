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
const frame = `data:text/html,${encodeURIComponent('<body style="margin:0;background:#000"><webview src="about:blank" style="position:fixed;width:100%;height:100%"></webview>')}`;
const patience = 2000;
const whenDrawn = `new Promise((drawn) => {
    const draw = () => requestAnimationFrame(() => requestAnimationFrame(drawn));
    document.readyState === "complete" ? draw() : addEventListener("load", draw);
})`;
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

function open(width, height) {
    const own = session.defaultSession;
    own.setPermissionCheckHandler((_, permission) => allowed.has(permission));
    own.setPermissionRequestHandler((_, permission, answer) =>
        answer(allowed.has(permission)),
    );
    own.on("will-download", (event) => event.preventDefault());

    window = new BrowserWindow({
        width,
        height,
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
    window.setContentSize(width, height);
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
        if (!isDrawn) {
            event.texture?.release();
            return;
        }

        if (event.texture) {
            share(event.texture);
            return;
        }

        if (image.isEmpty()) {
            contents.invalidate();
            return;
        }

        newest = image;
        send();
    });
    contents.on("destroyed", () => app.exit());
    window.loadURL(frame);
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
        await Promise.race([
            game.debugger
                .sendCommand("Runtime.evaluate", {
                    awaitPromise: true,
                    expression: whenDrawn,
                })
                .catch(() => delay(patience)),
            delay(patience),
        ]);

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
        zoom = scale;

        if (!window) {
            open(width, height);
            return;
        }

        game?.setZoomFactor(zoom);
        window.setContentSize(width, height);
        window.webContents.invalidate();
    },
    reload() {
        game?.reloadIgnoringCache();
    },
    pause() {
        newest = null;
        window.webContents.stopPainting();
    },
    resume() {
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
