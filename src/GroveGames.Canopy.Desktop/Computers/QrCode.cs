using System.Text;

namespace GroveGames.Canopy.Desktop.Computers;

// A code that the camera of a phone reads, with 15% of it to spare for errors.
internal sealed class QrCode
{
    private const int MaxVersion = 20;
    // Any of the eight can be read. This one is a chessboard.
    private const int Mask = 0;

    private static ReadOnlySpan<byte> ErrorBytesPerBlock => [0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26];
    private static ReadOnlySpan<byte> Blocks => [0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16];

    private readonly int _version;
    private readonly int _size;
    private readonly bool[] _dark;
    private readonly bool[] _fixed;

    public int Size => _size;

    public bool this[int x, int y] => _dark[(y * _size) + x];

    public QrCode(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);

        var bytes = Encoding.UTF8.GetBytes(text);
        _version = FindVersion(bytes.Length);
        _size = (_version * 4) + 17;
        _dark = new bool[_size * _size];
        _fixed = new bool[_size * _size];
        DrawPatterns();
        DrawData(AddErrorBytes(Pack(bytes)));
    }

    private static int FindVersion(int length)
    {
        for (var version = 1; version <= MaxVersion; version++)
        {
            if (12 + (version > 9 ? 8 : 0) + (length * 8) <= CountDataBytes(version) * 8)
            {
                return version;
            }
        }

        throw new ArgumentException("The text is too long for a code.");
    }

    private static int CountBits(int version)
    {
        var bits = (((16 * version) + 128) * version) + 64;

        if (version >= 2)
        {
            var marks = (version / 7) + 2;
            bits -= (((25 * marks) - 10) * marks) - 55;
        }

        return version >= 7 ? bits - 36 : bits;
    }

    private static int CountDataBytes(int version)
    {
        return (CountBits(version) / 8) - (ErrorBytesPerBlock[version] * Blocks[version]);
    }

    private static byte Multiply(byte left, byte right)
    {
        var product = 0;

        for (var bit = 7; bit >= 0; bit--)
        {
            product = (product << 1) ^ ((product >> 7) * 0x11D);
            product ^= ((right >> bit) & 1) * left;
        }

        return (byte)product;
    }

    private static byte[] CreateDivisor(int degree)
    {
        var divisor = new byte[degree];
        divisor[^1] = 1;
        byte root = 1;

        for (var i = 0; i < degree; i++)
        {
            for (var j = 0; j < degree; j++)
            {
                divisor[j] = Multiply(divisor[j], root);

                if (j + 1 < degree)
                {
                    divisor[j] ^= divisor[j + 1];
                }
            }

            root = Multiply(root, 2);
        }

        return divisor;
    }

    private static byte[] Divide(ReadOnlySpan<byte> data, byte[] divisor)
    {
        var rest = new byte[divisor.Length];

        foreach (var value in data)
        {
            var factor = (byte)(value ^ rest[0]);
            rest.AsSpan(1).CopyTo(rest);
            rest[^1] = 0;

            for (var i = 0; i < rest.Length; i++)
            {
                rest[i] ^= Multiply(divisor[i], factor);
            }
        }

        return rest;
    }

    // The kind of data, its length, the data and a filler.
    private byte[] Pack(byte[] bytes)
    {
        var packed = new byte[CountDataBytes(_version)];
        var position = 0;
        Append(packed, ref position, 4, 4);
        Append(packed, ref position, bytes.Length, _version > 9 ? 16 : 8);

        foreach (var value in bytes)
        {
            Append(packed, ref position, value, 8);
        }

        position = Math.Min(position + 4, packed.Length * 8);

        for (var (i, isFirst) = ((position + 7) / 8, true); i < packed.Length; i++, isFirst = !isFirst)
        {
            packed[i] = isFirst ? (byte)0xEC : (byte)0x11;
        }

        return packed;
    }

    private static void Append(byte[] target, ref int position, int value, int bits)
    {
        for (var bit = bits - 1; bit >= 0; bit--, position++)
        {
            target[position / 8] |= (byte)(((value >> bit) & 1) << (7 - (position % 8)));
        }
    }

    // The bytes of all blocks take turns, so a stain hurts each of them only a little.
    private byte[] AddErrorBytes(byte[] data)
    {
        var total = CountBits(_version) / 8;
        var (count, errors) = ((int)Blocks[_version], (int)ErrorBytesPerBlock[_version]);
        var (shortCount, shortLength) = (count - (total % count), (total / count) - errors);
        var divisor = CreateDivisor(errors);
        var result = new byte[total];
        var start = 0;

        for (var block = 0; block < count; block++)
        {
            var length = shortLength + (block < shortCount ? 0 : 1);
            var part = data.AsSpan(start, length);
            var rest = Divide(part, divisor);
            start += length;

            for (var i = 0; i < length; i++)
            {
                result[(i * count) + block - (i == shortLength ? shortCount : 0)] = part[i];
            }

            for (var i = 0; i < errors; i++)
            {
                result[data.Length + (i * count) + block] = rest[i];
            }
        }

        return result;
    }

    private void DrawPatterns()
    {
        for (var i = 0; i < _size; i++)
        {
            Fix(6, i, i % 2 == 0);
            Fix(i, 6, i % 2 == 0);
        }

        DrawCorner(3, 3);
        DrawCorner(_size - 4, 3);
        DrawCorner(3, _size - 4);
        DrawMarks();
        DrawFormat();
        DrawVersion();
    }

    private void DrawCorner(int centerX, int centerY)
    {
        for (var y = -4; y <= 4; y++)
        {
            for (var x = -4; x <= 4; x++)
            {
                var distance = Math.Max(Math.Abs(x), Math.Abs(y));

                if (centerX + x >= 0 && centerX + x < _size && centerY + y >= 0 && centerY + y < _size)
                {
                    Fix(centerX + x, centerY + y, distance is not (2 or 4));
                }
            }
        }
    }

    private void DrawMarks()
    {
        if (_version == 1)
        {
            return;
        }

        var count = (_version / 7) + 2;
        var step = ((_version * 8) + (count * 3) + 5) / ((count * 4) - 4) * 2;

        for (var i = 0; i < count; i++)
        {
            for (var j = 0; j < count; j++)
            {
                // The corners are taken.
                if ((i == 0 && j == 0) || (i == 0 && j == count - 1) || (i == count - 1 && j == 0))
                {
                    continue;
                }

                DrawMark(i == 0 ? 6 : _size - 7 - ((count - 1 - i) * step), j == 0 ? 6 : _size - 7 - ((count - 1 - j) * step));
            }
        }
    }

    private void DrawMark(int centerX, int centerY)
    {
        for (var y = -2; y <= 2; y++)
        {
            for (var x = -2; x <= 2; x++)
            {
                Fix(centerX + x, centerY + y, Math.Max(Math.Abs(x), Math.Abs(y)) != 1);
            }
        }
    }

    private void DrawFormat()
    {
        var rest = Mask;

        for (var i = 0; i < 10; i++)
        {
            rest = (rest << 1) ^ ((rest >> 9) * 0x537);
        }

        var bits = ((Mask << 10) | rest) ^ 0x5412;

        for (var i = 0; i < 15; i++)
        {
            var isDark = ((bits >> i) & 1) == 1;
            var (x, y) = i switch
            {
                < 6 => (8, i),
                6 => (8, 7),
                7 => (8, 8),
                8 => (7, 8),
                _ => (14 - i, 8),
            };
            Fix(x, y, isDark);
            (x, y) = i < 8 ? (_size - 1 - i, 8) : (8, _size - 15 + i);
            Fix(x, y, isDark);
        }

        Fix(8, _size - 8, true);
    }

    private void DrawVersion()
    {
        if (_version < 7)
        {
            return;
        }

        var rest = _version;

        for (var i = 0; i < 12; i++)
        {
            rest = (rest << 1) ^ ((rest >> 11) * 0x1F25);
        }

        var bits = (_version << 12) | rest;

        for (var i = 0; i < 18; i++)
        {
            var isDark = ((bits >> i) & 1) == 1;
            Fix(_size - 11 + (i % 3), i / 3, isDark);
            Fix(i / 3, _size - 11 + (i % 3), isDark);
        }
    }

    // In pairs of columns from right to left, up and down in turn.
    private void DrawData(byte[] data)
    {
        var position = 0;

        for (var right = _size - 1; right >= 1; right -= 2)
        {
            if (right == 6)
            {
                right = 5;
            }

            for (var step = 0; step < _size * 2; step++)
            {
                var x = right - (step % 2);
                var y = ((right + 1) & 2) == 0 ? _size - 1 - (step / 2) : step / 2;

                if (_fixed[(y * _size) + x])
                {
                    continue;
                }

                var isDark = position < data.Length * 8 && ((data[position / 8] >> (7 - (position % 8))) & 1) == 1;
                _dark[(y * _size) + x] = isDark ^ ((x + y) % 2 == 0);
                position++;
            }
        }
    }

    private void Fix(int x, int y, bool isDark)
    {
        _dark[(y * _size) + x] = isDark;
        _fixed[(y * _size) + x] = true;
    }
}
