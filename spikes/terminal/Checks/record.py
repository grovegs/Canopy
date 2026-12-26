"""Raw-mode program for the checks: writes PRELUDE to the terminal, then every byte it receives to OUT."""
import os, signal, sys, tty
out, prelude = open(sys.argv[1], "wb", buffering=0), sys.argv[2].encode().decode("unicode_escape").encode("latin-1")
tty.setraw(0)
def size(*_):
    s = os.get_terminal_size(1)
    os.write(1, f"\r\nSIZE {s.columns}x{s.lines}\r\n".encode())
signal.signal(signal.SIGWINCH, size)
os.write(1, prelude + b"READY\r\n")
while True:
    try:
        data = os.read(0, 65536)
    except InterruptedError:
        continue
    if not data:
        break
    out.write(data)
