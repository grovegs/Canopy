import socket
import struct
import sys

server = socket.create_server(("127.0.0.1", int(sys.argv[1])))
connection, _ = server.accept()
count = 0


def take(length):
    data = bytearray(length)
    view = memoryview(data)
    read = 0
    while read < length:
        part = connection.recv_into(view[read:])
        if part == 0:
            return None
        read += part
    return data


while (header := take(4)) is not None:
    picture = take(struct.unpack("<i", header)[0])
    if picture is None:
        break
    count += 1
    if count == 30:
        open(sys.argv[2], "wb").write(picture)

print("received", count)
