import struct
import sys

data = open(sys.argv[1], "rb").read()
mark, width, height, stride = struct.unpack("<4sIII", data[:16])
rows = height + (height + 1) // 2
print(mark, width, height, stride, "length ok" if len(data) - 16 == stride * rows else "length wrong")
light = data[16 : 16 + stride * height]
colors = data[16 + stride * height :]
pixels = bytearray()
for y in range(0, height, 2):
    for x in range(0, width, 2):
        base = (light[y * stride + x] - 16) * 1.164
        place = y // 2 * stride + x
        u, v = colors[place] - 128, colors[place + 1] - 128
        for value in (base + 1.596 * v, base - 0.392 * u - 0.813 * v, base + 2.017 * u):
            pixels.append(max(0, min(255, int(value))))
open(sys.argv[2], "wb").write(b"P6 %d %d 255\n" % ((width + 1) // 2, (height + 1) // 2) + pixels)
