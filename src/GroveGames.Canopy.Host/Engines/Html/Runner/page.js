(() => {
    const inputs = [
        "pointerdown",
        "pointermove",
        "pointerup",
        "mousedown",
        "mousemove",
        "mouseup",
        "click",
        "dblclick",
        "auxclick",
        "contextmenu",
        "wheel",
    ];
    const places = ["clientX", "clientY", "screenX", "screenY"];
    let locked = null;
    let place = {};
    let last = {};

    function change(element) {
        if (locked === element) {
            return;
        }

        locked = element;
        place = last;
        document.dispatchEvent(
            new Event("pointerlockchange", { bubbles: true }),
        );
    }

    function redirect(event) {
        if (!event.isTrusted) {
            return;
        }

        if (!locked?.isConnected) {
            change(null);
            last = Object.fromEntries(
                places.map((name) => [name, event[name]]),
            );
            return;
        }

        event.stopImmediatePropagation();
        const values = new Proxy(event, {
            get: (target, name) => place[name] ?? target[name],
        });

        if (!locked.dispatchEvent(new event.constructor(event.type, values))) {
            event.preventDefault();
        }
    }

    for (const name of ["movementX", "movementY"]) {
        const { get } = Object.getOwnPropertyDescriptor(
            MouseEvent.prototype,
            name,
        );
        Object.defineProperty(MouseEvent.prototype, name, {
            configurable: true,
            enumerable: true,
            get() {
                const value = get.call(this);
                return this.isTrusted ? value / devicePixelRatio : value;
            },
        });
    }

    Object.defineProperty(Document.prototype, "pointerLockElement", {
        configurable: true,
        enumerable: true,
        get() {
            return this === document ? locked : null;
        },
    });

    Element.prototype.requestPointerLock = function () {
        return new Promise((resolve) =>
            setTimeout(() => {
                change(this);
                resolve();
            }),
        );
    };

    Document.prototype.exitPointerLock = () => {
        setTimeout(() => change(null));
    };

    for (const name of inputs) {
        addEventListener(name, redirect, { capture: true, passive: false });
    }

    addEventListener(
        "keydown",
        (event) => event.key === "Escape" && change(null),
        true,
    );

    window.print = () => {};
})();
