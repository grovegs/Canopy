import ctypes, os, re, signal, socket, struct, subprocess, sys, threading, time, zlib

WINDOWS = sys.platform == "win32"
UNITY = os.environ["UNITY_EDITOR"]
PROJECT = os.path.abspath("sandbox/UnityApplication")
OUT = os.path.abspath("try-output")
LOGS = os.path.join(os.environ["RUNNER_TEMP"], "unity-logs")
SECRETS = [os.environ.get(n, "") for n in ("UNITY_EMAIL", "UNITY_PASSWORD", "UNITY_LICENSE_KEY")]
SHOW = re.compile(r"error CS\d+|Exception|Direct3D|Renderer:|Vendor:|\[Vulkan|OpenGL|GfxDevice|Multiple Unity|Crash!!!|DllNotFound|Shader error|SharedPictures", re.I)
HIDE = re.compile(r"licen|token|serial|username|password|entitle|@", re.I)
os.makedirs(OUT, exist_ok=True)
os.makedirs(LOGS, exist_ok=True)


def show_log(path, limit=14):
    seen = []
    for line in open(path, encoding="utf-8", errors="replace") if os.path.exists(path) else []:
        line = line.strip()[:220]
        if SHOW.search(line) and not HIDE.search(line) and not any(s and s in line for s in SECRETS) and line not in seen:
            seen.append(line)
    for line in seen[:limit]:
        print("   log:", line)
    lines = open(path, encoding="utf-8", errors="replace").read().splitlines() if os.path.exists(path) else []
    for number, line in enumerate(lines):
        if re.match(r"\w*Exception: ", line):
            for text in lines[number:number + 14]:
                if text.strip() and not HIDE.search(text.replace("@", "")) and not any(s and s in text for s in SECRETS):
                    print("   stack:", text.strip()[:200])
            break


def stop(pid):
    if WINDOWS:
        subprocess.run(["taskkill", "/F", "/T", "/PID", str(pid)], capture_output=True)
    else:
        try:
            os.killpg(pid, signal.SIGKILL)
        except ProcessLookupError:
            pass


class HiddenDesktop:
    def __init__(self, name):
        from ctypes import wintypes as w
        self.w, self.u, self.k = w, ctypes.WinDLL("user32", use_last_error=True), ctypes.WinDLL("kernel32", use_last_error=True)
        self.u.CreateDesktopW.restype = w.HANDLE
        self.u.CreateDesktopW.argtypes = [w.LPCWSTR, w.LPCWSTR, ctypes.c_void_p, w.DWORD, w.DWORD, ctypes.c_void_p]
        self.name = name
        self.handle = self.u.CreateDesktopW(name, None, None, 0, 0x10000000, None)
        if not self.handle:
            raise OSError(ctypes.get_last_error(), "CreateDesktop")

    def start(self, args):
        w = self.w

        class Startup(ctypes.Structure):
            _fields_ = [("cb", w.DWORD), ("r", w.LPWSTR), ("desktop", w.LPWSTR), ("title", w.LPWSTR)] + [(n, w.DWORD) for n in "x y xs ys xc yc fill flags".split()] + [("show", w.WORD), ("cbr", w.WORD), ("lpr", ctypes.c_void_p), ("i", w.HANDLE), ("o", w.HANDLE), ("e", w.HANDLE)]

        class Info(ctypes.Structure):
            _fields_ = [("process", w.HANDLE), ("thread", w.HANDLE), ("pid", w.DWORD), ("tid", w.DWORD)]

        startup, info = Startup(), Info()
        startup.cb, startup.desktop = ctypes.sizeof(startup), self.name
        line = ctypes.create_unicode_buffer(subprocess.list2cmdline(args))
        if not self.k.CreateProcessW(None, line, None, None, False, 0, None, None, ctypes.byref(startup), ctypes.byref(info)):
            raise OSError(ctypes.get_last_error(), "CreateProcess")
        self.process = info.process
        return info.pid

    def wait(self, seconds):
        self.k.WaitForSingleObject.argtypes = [self.w.HANDLE, self.w.DWORD]
        return self.k.WaitForSingleObject(self.process, int(seconds * 1000)) == 0

    def windows(self, pid):
        found = []
        kind = ctypes.WINFUNCTYPE(self.w.BOOL, self.w.HWND, self.w.LPARAM)

        def visit(window, _):
            owner = self.w.DWORD()
            self.u.GetWindowThreadProcessId(self.w.HWND(window), ctypes.byref(owner))
            if owner.value == pid and self.u.IsWindowVisible(self.w.HWND(window)):
                found.append(window)
            return True

        self.u.EnumWindows(kind(visit), 0)
        user = len(found)
        found.clear()
        self.u.EnumDesktopWindows(self.w.HANDLE(self.handle), kind(visit), 0)
        return user, len(found)


def receive(server, box):
    try:
        connection, _ = server.accept()
    except OSError:
        return

    def take(length):
        data = bytearray(length)
        view, read = memoryview(data), 0
        while read < length:
            part = connection.recv_into(view[read:])
            if part == 0:
                return None
            read += part
        return data

    try:
        while (header := take(4)) is not None:
            picture = take(struct.unpack("<i", header)[0])
            if picture is None:
                break
            box["count"] += 1
            if box["count"] <= 30:
                box["picture"] = picture
    except OSError:
        pass


def write_png(data, path):
    _, width, height, stride = struct.unpack("<4sIII", data[:16])
    light, colors, rows = data[16:16 + stride * height], data[16 + stride * height:], []
    for y in range(0, height, 2):
        row = bytearray(1)
        for x in range(0, width - 1, 2):
            base, place = (light[y * stride + x] - 16) * 1.164, y // 2 * stride + x
            u, v = colors[place] - 128, colors[place + 1] - 128
            row += bytes(max(0, min(255, int(c))) for c in (base + 1.596 * v, base - 0.392 * u - 0.813 * v, base + 2.017 * u))
        rows.append(bytes(row))
    chunk = lambda n, d: struct.pack(">I", len(d)) + n + d + struct.pack(">I", zlib.crc32(n + d))
    head = struct.pack(">IIBBBBB", (len(rows[0]) - 1) // 3, len(rows), 8, 2, 0, 0, 0)
    open(path, "wb").write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", head) + chunk(b"IDAT", zlib.compress(b"".join(rows))) + chunk(b"IEND", b""))
    print("   picture: %dx%d, light %d to %d" % (width, height, min(light), max(light)))


def run(name, extra, size="1280x720", hidden=False, mode="shared", limit=210):
    server = socket.create_server(("127.0.0.1", 0))
    box = {"count": 0, "picture": None}
    thread = threading.Thread(target=receive, args=(server, box), daemon=True)
    thread.start()
    result, log = os.path.join(OUT, name + ".txt"), os.path.join(LOGS, name + ".log")
    os.environ.update(UNITY_DONOTSTARTBUGREPORTER="1", CANOPY_TRY_PORT=str(server.getsockname()[1]), CANOPY_TRY_TICK="signal", CANOPY_TRY_SECONDS="6", CANOPY_TRY_RESULT=result, CANOPY_TRY_SIZE=size, CANOPY_TRY_MODE=mode)
    args = [UNITY, "-projectPath", PROJECT, "-executeMethod", "SharedPicturesTry.Run", "-logFile", log, *extra]
    started, ended = time.time(), True
    if hidden:
        desktop = HiddenDesktop("CanopyTry")
        pid = desktop.start(args)
        ended = desktop.wait(35)
        print("   windows on the user's desktop, on the hidden one:", desktop.windows(pid) if not ended else "ended early")
        ended = ended or desktop.wait(limit - 35)
    else:
        process = subprocess.Popen(args, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, start_new_session=not WINDOWS)
        pid = process.pid
        try:
            process.wait(limit)
        except subprocess.TimeoutExpired:
            ended = False
    if not ended:
        stop(pid)
    server.close()
    thread.join(3)
    print("==", name, "ended" if ended else "STOPPED after the limit", "in %d s, pictures %d" % (time.time() - started, box["count"]))
    print("  ", open(result).read().strip() if os.path.exists(result) else "NO RESULT")
    if box["picture"]:
        write_png(box["picture"], os.path.join(OUT, name + ".png"))
    show_log(log)
    sys.stdout.flush()


def license(give_back):
    log = os.path.join(LOGS, "license.log")
    args = [UNITY, "-batchmode", "-nographics", "-quit", "-username", SECRETS[0], "-password", SECRETS[1], "-logFile", log]
    args += ["-returnlicense"] if give_back else ["-serial", SECRETS[2]]
    code = subprocess.run(args, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=400).returncode
    print("license", "returned" if give_back else "activated", "exit", code)
    return code


if sys.argv[1] == "return":
    license(True)
elif sys.argv[1] == "activate":
    sys.exit(license(False))
elif sys.argv[1] == "import":
    log = os.path.join(LOGS, "import.log")
    started = time.time()
    code = subprocess.run([UNITY, "-batchmode", "-quit", "-projectPath", PROJECT, "-logFile", log], stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=1500).returncode
    print("import exit", code, "in %d s" % (time.time() - started))
    show_log(log, 25)
    sys.exit(code)
elif WINDOWS:
    run("windows-batch-d3d11-portrait", ["-batchmode", "-force-d3d11"], "1178x2556", limit=150)
    run("windows-batch-d3d12", ["-batchmode", "-force-d3d12"], limit=150)
    run("windows-batch-default", ["-batchmode"], limit=150)
    run("windows-batch-off", ["-batchmode"], mode="off", limit=150)
else:
    run("linux-batch-opengl-portrait", ["-batchmode", "-force-glcore"], "1178x2556", limit=150)
    run("linux-batch-default", ["-batchmode"], limit=150)
    run("linux-batch-off", ["-batchmode"], mode="off", limit=150)
