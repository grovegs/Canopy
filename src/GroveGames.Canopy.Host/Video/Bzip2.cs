namespace GroveGames.Canopy.Host.Video;

// .NET has no bzip2, and Windows has no program for it.
internal static class Bzip2
{
    private const int BlockUnit = 100_000;
    private const int GroupSize = 50;
    private const int BlockMark = 0x314159;
    private const int BlockMarkEnd = 0x265359;
    private const int MaxLength = 20;

    public static byte[] Decompress(byte[] archive)
    {
        ArgumentNullException.ThrowIfNull(archive);

        var bits = new Bzip2Bits(archive);

        if (bits.Read(24) != 0x425A68)
        {
            throw Damaged();
        }

        var level = bits.Read(8) - '0';

        if (level is < 1 or > 9)
        {
            throw Damaged();
        }

        using var output = new MemoryStream(archive.Length * 3);
        var block = new uint[level * BlockUnit];

        while (bits.Read(24) == BlockMark && bits.Read(24) == BlockMarkEnd)
        {
            bits.Read(32);
            ReadBlock(bits, block, output);
        }

        return output.ToArray();
    }

    private static InvalidDataException Damaged()
    {
        return new InvalidDataException("The archive is damaged.");
    }

    private static void ReadBlock(Bzip2Bits bits, uint[] block, MemoryStream output)
    {
        if (bits.Read(1) != 0)
        {
            throw Damaged();
        }

        var start = bits.Read(24);
        var bytes = ReadUsedBytes(bits);
        var symbols = bytes.Length + 2;
        var tableCount = bits.Read(3);
        var selectors = ReadSelectors(bits, tableCount);
        var tables = ReadTables(bits, tableCount, symbols);
        Span<int> counts = stackalloc int[256];
        counts.Clear();
        var length = ReadSymbols(bits, block, bytes, selectors, tables, counts);

        if (start >= length)
        {
            throw Damaged();
        }

        Restore(block, length, start, counts, output);
    }

    private static byte[] ReadUsedBytes(Bzip2Bits bits)
    {
        var groups = bits.Read(16);
        var bytes = new List<byte>(256);

        for (var group = 0; group < 16; group++)
        {
            if ((groups & (0x8000 >> group)) == 0)
            {
                continue;
            }

            var used = bits.Read(16);

            for (var i = 0; i < 16; i++)
            {
                if ((used & (0x8000 >> i)) != 0)
                {
                    bytes.Add((byte)(group * 16 + i));
                }
            }
        }

        return bytes.Count > 0 ? [.. bytes] : throw Damaged();
    }

    private static byte[] ReadSelectors(Bzip2Bits bits, int tableCount)
    {
        var selectors = new byte[bits.Read(15)];
        byte[] recent = [0, 1, 2, 3, 4, 5];

        for (var i = 0; i < selectors.Length; i++)
        {
            var index = 0;

            while (bits.Read(1) == 1)
            {
                if (++index >= tableCount)
                {
                    throw Damaged();
                }
            }

            selectors[i] = MoveToFront(recent, index);
        }

        return selectors;
    }

    private static Bzip2Table[] ReadTables(Bzip2Bits bits, int count, int symbols)
    {
        var tables = new Bzip2Table[count];
        Span<byte> lengths = stackalloc byte[258];

        for (var table = 0; table < count; table++)
        {
            var length = bits.Read(5);

            for (var symbol = 0; symbol < symbols; symbol++)
            {
                while (bits.Read(1) == 1)
                {
                    length += bits.Read(1) == 0 ? 1 : -1;
                }

                if (length is < 1 or > MaxLength)
                {
                    throw Damaged();
                }

                lengths[symbol] = (byte)length;
            }

            tables[table] = new Bzip2Table(lengths[..symbols]);
        }

        return tables;
    }

    private static int ReadSymbols(Bzip2Bits bits, uint[] block, byte[] recent, byte[] selectors, Bzip2Table[] tables, Span<int> counts)
    {
        var end = recent.Length + 1;
        var length = 0;
        var run = 0;
        var weight = 1;

        for (var read = 0; ; read++)
        {
            if (read / GroupSize >= selectors.Length)
            {
                throw Damaged();
            }

            var symbol = tables[selectors[read / GroupSize]].Read(bits);

            if (symbol <= 1)
            {
                run += weight << symbol;
                weight <<= 1;

                if (run > block.Length)
                {
                    throw Damaged();
                }

                continue;
            }

            if (length + run + (symbol == end ? 0 : 1) > block.Length)
            {
                throw Damaged();
            }

            block.AsSpan(length, run).Fill(recent[0]);
            counts[recent[0]] += run;
            length += run;
            run = 0;
            weight = 1;

            if (symbol == end)
            {
                return length;
            }

            var value = MoveToFront(recent, symbol - 1);
            block[length++] = value;
            counts[value]++;
        }
    }

    // Each entry keeps its byte in the lowest 8 bits and the place of the next one above them.
    private static void Restore(uint[] block, int length, int start, Span<int> counts, MemoryStream output)
    {
        var sum = 0;

        for (var i = 0; i < counts.Length; i++)
        {
            (counts[i], sum) = (sum, sum + counts[i]);
        }

        for (var i = 0; i < length; i++)
        {
            block[counts[(byte)block[i]]++] |= (uint)i << 8;
        }

        var place = block[start] >> 8;
        var last = -1;
        var same = 0;

        for (var i = 0; i < length; i++)
        {
            var entry = block[place];
            var value = (byte)entry;
            place = entry >> 8;

            if (same == 4)
            {
                for (var repeat = 0; repeat < value; repeat++)
                {
                    output.WriteByte((byte)last);
                }

                same = 0;
                last = -1;
                continue;
            }

            same = value == last ? same + 1 : 1;
            last = value;
            output.WriteByte(value);
        }
    }

    private static byte MoveToFront(byte[] recent, int index)
    {
        var value = recent[index];
        Array.Copy(recent, 0, recent, 1, index);
        recent[0] = value;
        return value;
    }
}
