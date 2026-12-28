// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Tests.Codecs;

/// <summary>
/// Writes lossless WebP images for tests, straight from the specification. Everything that the format allows is chosen at random: the transforms and
/// their order, copies, the cache of colors, several groups of prefix codes, and how these are written. Nothing here is fast.
/// </summary>
internal sealed class Vp8LBuilder
{
    // Places near a pixel, as columns to the left and rows above, for the first distances
    private static readonly (int X, int Y)[] s_places =
    [
        (0, 1), (1, 0), (1, 1), (-1, 1), (0, 2), (2, 0), (1, 2), (-1, 2), (2, 1), (-2, 1), (2, 2), (-2, 2),
        (0, 3), (3, 0), (1, 3), (-1, 3), (3, 1), (-3, 1), (2, 3), (-2, 3), (3, 2), (-3, 2), (0, 4), (4, 0),
        (1, 4), (-1, 4), (4, 1), (-4, 1), (3, 3), (-3, 3), (2, 4), (-2, 4), (4, 2), (-4, 2), (0, 5), (3, 4),
        (-3, 4), (4, 3), (-4, 3), (5, 0), (1, 5), (-1, 5), (5, 1), (-5, 1), (2, 5), (-2, 5), (5, 2), (-5, 2),
        (4, 4), (-4, 4), (3, 5), (-3, 5), (5, 3), (-5, 3), (0, 6), (6, 0), (1, 6), (-1, 6), (6, 1), (-6, 1),
        (2, 6), (-2, 6), (6, 2), (-6, 2), (4, 5), (-4, 5), (5, 4), (-5, 4), (3, 6), (-3, 6), (6, 3), (-6, 3),
        (0, 7), (7, 0), (1, 7), (-1, 7), (5, 5), (-5, 5), (7, 1), (-7, 1), (4, 6), (-4, 6), (6, 4), (-6, 4),
        (2, 7), (-2, 7), (7, 2), (-7, 2), (3, 7), (-3, 7), (7, 3), (-7, 3), (5, 6), (-5, 6), (6, 5), (-6, 5),
        (8, 0), (4, 7), (-4, 7), (7, 4), (-7, 4), (8, 1), (8, 2), (6, 6), (-6, 6), (8, 3), (5, 7), (-5, 7),
        (7, 5), (-7, 5), (8, 4), (6, 7), (-6, 7), (7, 6), (-7, 6), (8, 5), (7, 7), (-7, 7), (8, 6), (8, 7),
    ];

    private readonly Random _random;
    private readonly List<byte> _bytes = [];
    private int _bitCount;

    private Vp8LBuilder(Random random) => _random = random;

    /// <summary>Creates the content of a chunk VP8L.</summary>
    /// <param name="random">Chooses how.</param>
    /// <param name="size">The size of the image.</param>
    /// <param name="pixels">The pixels, with alpha in the highest byte, and then red, green and blue.</param>
    /// <param name="hasAlpha">What the image says about its alpha.</param>
    public static byte[] Create(Random random, Size32 size, ReadOnlySpan<uint> pixels, bool hasAlpha)
    {
        var builder = new Vp8LBuilder(random);
        builder.Write(0x2F, 8);
        builder.Write(size.Width - 1, 14);
        builder.Write(size.Height - 1, 14);
        builder.Write(hasAlpha ? 1 : 0, 1);
        builder.Write(0, 3);
        builder.WriteImage(size, pixels.ToArray());
        return [.. builder._bytes];
    }

    /// <summary>Creates the alpha of a lossy image: the same without a header, and with the values in the green components.</summary>
    public static byte[] CreateAlpha(Random random, Size32 size, ReadOnlySpan<byte> values)
    {
        var builder = new Vp8LBuilder(random);
        var pixels = new uint[values.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (uint)values[i] << 8;
        }
        builder.WriteImage(size, pixels);
        return [.. builder._bytes];
    }

    /// <summary>Creates an image with one pixel, which uses the last one of many groups of prefix codes.</summary>
    public static byte[] CreateGroups(int count)
    {
        var builder = new Vp8LBuilder(new());
        builder.Write(0x2F, 8);
        builder.Write(0, 32); // One pixel without alpha
        builder.Write(0, 2); // No transform and no cache
        builder.Write(1, 4); // An image with the numbers of the groups, with one pixel
        builder.Write(0, 1); // No cache
        foreach (var value in new[] { count - 1 & 0xFF, count - 1 >> 8, 0, 0, 0 })
        {
            builder.Write(0b101, 3); // One symbol with 8 bits
            builder.Write(value, 8);
        }
        for (var i = 0; i < count * 5; i++)
        {
            builder.Write(0b0001, 4); // One symbol with 1 bit: 0
        }
        return [.. builder._bytes];
    }

    /// <summary>Creates a row of black pixels, of which every four have a group of prefix codes with 1025 entries in its tables.</summary>
    public static byte[] CreateTables(int groupCount)
    {
        var builder = new Vp8LBuilder(new());
        builder.Write(0x2F, 8);
        builder.Write(groupCount * 4 - 1, 14);
        builder.Write(0, 14);
        builder.Write(0, 4); // No alpha
        builder.Write(0, 2); // No transform and no cache
        builder.Write(1, 4); // An image with the numbers of the groups, with one pixel for four
        builder.Write(0, 1); // No cache
        builder.WriteUniformCode(256 + 24);
        builder.WriteUniformCode(256);
        for (var i = 0; i < 3; i++)
        {
            builder.Write(0b0001, 4); // One symbol with 1 bit: 0
        }
        for (var i = 0; i < groupCount; i++)
        {
            builder.Write(ReverseBits((byte)i), 8);
            builder.Write(ReverseBits((byte)(i >> 8)), 8);
        }
        for (var i = 0; i < groupCount; i++)
        {
            builder.WriteUniformCode(256 + 24);
            for (var j = 0; j < 3; j++)
            {
                builder.WriteUniformCode(256);
            }
            builder.Write(0b0001, 4);
        }
        builder._bytes.AddRange(new byte[groupCount * 4 * 4 + 1]); // The highest bit of a code comes first, so all of these symbols are 0
        return [.. builder._bytes];
    }

    /// <summary>Writes one row of literals with eight bits per color component and a single symbol for the alpha of the whole row.</summary>
    public static byte[] CreateWithConstantAlpha(ReadOnlySpan<uint> pixels)
    {
        var builder = new Vp8LBuilder(new());
        builder.Write(0x2F, 8);
        builder.Write(pixels.Length - 1, 14);
        builder.Write(0, 14);
        builder.Write(1, 4); // Alpha, even when all pixels are opaque
        builder.Write(0, 3); // No transform, cache or image of group numbers
        builder.WriteUniformCode(256 + 24);
        builder.WriteUniformCode(256);
        builder.WriteUniformCode(256);
        builder.Write(0b101, 3);
        builder.Write((int)(pixels[0] >> 24), 8);
        builder.Write(0b0001, 4); // One distance
        foreach (var pixel in pixels)
        {
            builder.Write(ReverseBits((byte)(pixel >> 8)), 8);
            builder.Write(ReverseBits((byte)(pixel >> 16)), 8);
            builder.Write(ReverseBits((byte)pixel), 8);
        }
        return [.. builder._bytes];
    }

    private static int ReverseBits(byte value) => (int)((value * 0x0202020202UL & 0x010884422010UL) % 1023);

    // A code whose first 256 symbols have 8 bits each
    private void WriteUniformCode(int symbolCount)
    {
        Write(0, 1); // Not one of the short forms
        Write(12 - 4, 4);
        for (var i = 0; i < 12; i++)
        {
            Write(i is 1 or 11 ? 1 : 0, 3); // The length 8 has the code 0, and many zeros have the code 1
        }
        Write(0, 1); // The lengths of all symbols follow
        for (var i = 0; i < 256; i++)
        {
            Write(0, 1);
        }
        if (symbolCount > 256)
        {
            Write(1, 1);
            Write(symbolCount - 256 - 11, 7);
        }
    }

    /// <summary>Creates random pixels that a transform, a copy or the cache can make small.</summary>
    public static uint[] CreatePixels(Random random, Size32 size)
    {
        var pixels = new uint[size.Width * size.Height];
        var kind = random.Next(5);
        var colors = Enumerable.Range(0, random.Next(5) switch { 0 => 1, 1 => 2, 2 => random.Next(1, 5), 3 => random.Next(1, 17), _ => random.Next(1, 257) }).Select(_ => NextColor()).ToArray();
        for (var i = 0; i < pixels.Length; i++)
        {
            var (y, x) = Math.DivRem(i, size.Width);
            pixels[i] = kind switch
            {
                0 => NextColor(),
                1 => colors[random.Next(colors.Length)],
                2 => colors[(x / 3 + y / 2 * 5) % colors.Length],
                3 => (uint)(x * 3 + y) << 24 | (uint)(x * 2 + random.Next(4) & 0xFF) << 16 | (uint)(y * 3 + x & 0xFF) << 8 | (uint)(x + y + random.Next(3) & 0xFF),
                _ => i > 40 && random.Next(30) > 0 ? pixels[i - 37] : NextColor(),
            };
        }
        return pixels;

        uint NextColor() => (uint)random.NextInt64(1L << 32) | (random.Next(2) == 0 ? 0xFF000000 : 0);
    }

    private static int GetSquareCount(int length, int bits) => (length + (1 << bits) - 1) >> bits;

    private void Write(int value, int count)
    {
        for (var i = 0; i < count; i++, _bitCount++)
        {
            if (_bitCount % 8 == 0)
            {
                _bytes.Add(0);
            }
            _bytes[^1] |= (byte)((value >> i & 1) << (_bitCount % 8));
        }
    }

    private void WriteImage(Size32 size, uint[] pixels)
    {
        var width = size.Width;
        foreach (var kind in Enumerable.Range(0, 4).OrderBy(_ => _random.Next()).Take(_random.Next(5)).ToArray())
        {
            var bits = _random.Next(2, 10);
            var squares = new Size32(GetSquareCount(width, bits), GetSquareCount(size.Height, bits));
            var values = new uint[squares.Width * squares.Height];
            var source = pixels;
            switch (kind)
            {
                case 0:
                    WriteKind();
                    Write(bits - 2, 3);
                    for (var i = 0; i < values.Length; i++)
                    {
                        values[i] = 0xFF000000 | (uint)_random.Next(14) << 8;
                    }
                    WriteCoded(squares.Width, values, isMain: false);
                    pixels = [.. source.Select((pixel, i) => Subtract(pixel, Predict(source, width, i, (int)(values[i / width / (1 << bits) * squares.Width + i % width / (1 << bits)] >> 8 & 15))))];
                    break;

                case 1:
                    WriteKind();
                    Write(bits - 2, 3);
                    for (var i = 0; i < values.Length; i++)
                    {
                        values[i] = _random.Next(5) == 0 ? 0xFF000000 : (uint)_random.NextInt64(1L << 32);
                    }
                    WriteCoded(squares.Width, values, isMain: false);
                    pixels = [.. source.Select((pixel, i) => SubtractColors(pixel, values[i / width / (1 << bits) * squares.Width + i % width / (1 << bits)]))];
                    break;

                case 2:
                    WriteKind();
                    pixels = [.. source.Select(pixel => Subtract(pixel, (pixel >> 8 & 0xFF) * 0x00010001))];
                    break;

                case 3 when source.Distinct().Count() <= 256:
                    WriteKind();
                    var palette = source.Distinct().OrderBy(_ => _random.Next()).ToArray();
                    Write(palette.Length - 1, 8);
                    WriteCoded(palette.Length, [.. palette.Select((color, i) => i == 0 ? color : Subtract(color, palette[i - 1]))], isMain: false);
                    var indices = palette.Select(static (color, i) => (color, i)).ToDictionary(static pair => pair.color, static pair => (uint)pair.i);
                    var together = palette.Length switch { <= 2 => 3, <= 4 => 2, <= 16 => 1, _ => 0 };
                    var packedWidth = GetSquareCount(width, together);
                    pixels = new uint[packedWidth * size.Height];
                    Array.Fill(pixels, 0xFF000000);
                    for (var i = 0; i < source.Length; i++)
                    {
                        var (y, x) = Math.DivRem(i, width);
                        pixels[y * packedWidth + (x >> together)] |= indices[source[i]] << (8 + (x & (1 << together) - 1) * (8 >> together));
                    }
                    width = packedWidth;
                    break;
            }

            void WriteKind()
            {
                Write(1, 1);
                Write(kind, 2);
            }
        }
        Write(0, 1);
        WriteCoded(width, pixels, isMain: true);
    }

    private static uint Combine(uint a, uint b, Func<int, int, int> combine)
        => (uint)(combine((byte)a, (byte)b) & 0xFF) | (uint)(combine((byte)(a >> 8), (byte)(b >> 8)) & 0xFF) << 8
            | (uint)(combine((byte)(a >> 16), (byte)(b >> 16)) & 0xFF) << 16 | (uint)(combine((byte)(a >> 24), (byte)(b >> 24)) & 0xFF) << 24;

    private static uint Subtract(uint a, uint b) => Combine(a, b, static (a, b) => a - b);

    private static uint Average(uint a, uint b) => Combine(a, b, static (a, b) => (a + b) / 2);

    // What the decoder expects at a place, from the pixels before it
    private static uint Predict(uint[] pixels, int width, int i, int mode)
    {
        var (y, x) = Math.DivRem(i, width);
        if (i == 0)
        {
            return 0xFF000000;
        }
        if (y == 0)
        {
            return pixels[i - 1];
        }
        if (x == 0)
        {
            return pixels[i - width];
        }

        var (left, above, corner, right) = (pixels[i - 1], pixels[i - width], pixels[i - width - 1], pixels[i - width + 1]);
        return mode switch
        {
            0 => 0xFF000000,
            1 => left,
            2 => above,
            3 => right,
            4 => corner,
            5 => Average(Average(left, right), above),
            6 => Average(left, corner),
            7 => Average(left, above),
            8 => Average(corner, above),
            9 => Average(above, right),
            10 => Average(Average(left, corner), Average(above, right)),
            11 => GetDistance(above, corner) < GetDistance(left, corner) ? left : above,
            12 => Join(Combine(left, above, corner, static (left, above, corner) => left + above - corner)),
            _ => Join(Combine(left, above, corner, static (left, above, corner) => (left + above) / 2 + ((left + above) / 2 - corner) / 2)),
        };

        static int GetDistance(uint a, uint b) => Enumerable.Range(0, 4).Sum(i => Math.Abs((int)(a >> i * 8 & 0xFF) - (int)(b >> i * 8 & 0xFF)));

        static int[] Combine(uint a, uint b, uint c, Func<int, int, int, int> combine)
            => [.. Enumerable.Range(0, 4).Select(i => Math.Clamp(combine((int)(a >> i * 8 & 0xFF), (int)(b >> i * 8 & 0xFF), (int)(c >> i * 8 & 0xFF)), 0, 255))];

        static uint Join(int[] components) => components.Select(static (component, i) => (uint)component << i * 8).Aggregate(static (a, b) => a | b);
    }

    private static uint SubtractColors(uint pixel, uint factors)
    {
        var (red, green, blue) = ((sbyte)(pixel >> 16), (sbyte)(pixel >> 8), (sbyte)pixel);
        var newRed = red - ((sbyte)factors * green >> 5);
        var newBlue = blue - ((sbyte)(factors >> 8) * green >> 5) - ((sbyte)(factors >> 16) * red >> 5);
        return pixel & 0xFF00FF00 | (uint)(newRed & 0xFF) << 16 | (uint)(newBlue & 0xFF);
    }

    // One pixel, or a copy of many
    private readonly record struct Token(int Group, int Green, int Red, int Blue, int Alpha, int Length, int Distance);

    private void WriteCoded(int width, uint[] pixels, bool isMain)
    {
        var cacheBits = _random.Next(2) * _random.Next(1, 12);
        Write(cacheBits > 0 ? 1 : 0, 1);
        if (cacheBits > 0)
        {
            Write(cacheBits, 4);
        }

        // Which group of codes each square has. Some groups can be left out.
        var (groupCount, squareBits, columnCount) = (1, 0, 0);
        uint[] groups = [];
        if (isMain)
        {
            var hasGroups = _random.Next(2) == 0;
            Write(hasGroups ? 1 : 0, 1);
            if (hasGroups)
            {
                squareBits = _random.Next(2, 10);
                Write(squareBits - 2, 3);
                columnCount = GetSquareCount(width, squareBits);
                groups = new uint[columnCount * GetSquareCount(pixels.Length / width, squareBits)];
                var largest = _random.Next(2) == 0 ? 3 : 300;
                for (var i = 0; i < groups.Length; i++)
                {
                    groups[i] = (uint)_random.Next(largest);
                }
                groupCount = (int)groups.Max() + 1;
                WriteCoded(columnCount, [.. groups.Select(group => group << 8 | (uint)_random.Next(256) << 24)], isMain: false);
            }
        }

        var tokens = CreateTokens(width, pixels, cacheBits, i => groups.Length == 0 ? 0 : (int)groups[(i / width >> squareBits) * columnCount + (i % width >> squareBits)]);
        var greenCount = 256 + 24 + (cacheBits > 0 ? 1 << cacheBits : 0);
        var codes = new (int Code, int Length)[groupCount, 5][];
        for (var group = 0; group < groupCount; group++)
        {
            var own = tokens.Where(token => token.Group == group).ToArray();
            var literals = own.Where(static token => token.Alpha >= 0).ToArray();
            codes[group, 0] = WriteCode(greenCount, own.Select(static token => token.Green));
            codes[group, 1] = WriteCode(256, literals.Select(static token => token.Red));
            codes[group, 2] = WriteCode(256, literals.Select(static token => token.Blue));
            codes[group, 3] = WriteCode(256, literals.Select(static token => token.Alpha));
            codes[group, 4] = WriteCode(40, own.Where(static token => token.Length > 0).Select(static token => GetPrefix(token.Distance).Symbol));
        }

        foreach (var token in tokens)
        {
            WriteSymbol(codes[token.Group, 0], token.Green);
            if (token.Alpha >= 0)
            {
                WriteSymbol(codes[token.Group, 1], token.Red);
                WriteSymbol(codes[token.Group, 2], token.Blue);
                WriteSymbol(codes[token.Group, 3], token.Alpha);
            }
            else if (token.Length > 0)
            {
                var (_, value, count) = GetPrefix(token.Length);
                Write(value, count);
                var (symbol, distance, distanceCount) = GetPrefix(token.Distance);
                WriteSymbol(codes[token.Group, 4], symbol);
                Write(distance, distanceCount);
            }
        }
    }

    private List<Token> CreateTokens(int width, uint[] pixels, int cacheBits, Func<int, int> getGroup)
    {
        var tokens = new List<Token>();
        var cache = new uint[1 << cacheBits];
        var copies = _random.Next(3);
        for (var i = 0; i < pixels.Length;)
        {
            var start = i;
            var group = getGroup(i);
            var distance = i == 0 || copies == 0 ? 0 : Math.Min(Math.Min(i, (1 << 20) - s_places.Length), _random.Next(4) switch { 0 => 1, 1 => width, 2 => _random.Next(1, 40), _ => _random.Next(1, i + 1) });
            var length = 0;
            while (distance > 0 && length < 4096 && i + length < pixels.Length && pixels[i + length] == pixels[i + length - distance])
            {
                length++;
            }
            if (length > 0 && _random.Next(10) > 0)
            {
                length = _random.Next(3) == 0 ? _random.Next(1, length + 1) : length;
                i += length;
                var places = Enumerable.Range(0, s_places.Length).Where(place => Math.Max(1, s_places[place].X + (long)s_places[place].Y * width) == distance).ToArray();
                var number = places.Length > 0 && _random.Next(4) > 0 ? places[_random.Next(places.Length)] + 1 : distance + s_places.Length;
                tokens.Add(new(group, 256 + GetPrefix(length).Symbol, -1, -1, -1, length, number));
            }
            else
            {
                var pixel = pixels[i++];
                var isCached = cacheBits > 0 && cache[Hash(pixel)] == pixel && _random.Next(10) > 0;
                tokens.Add(isCached ? new(group, 256 + 24 + Hash(pixel), -1, -1, -1, 0, 0)
                    : new(group, (int)(pixel >> 8 & 0xFF), (int)(pixel >> 16 & 0xFF), (int)(pixel & 0xFF), (int)(pixel >> 24), 0, 0));
            }
            for (; cacheBits > 0 && start < i; start++)
            {
                cache[Hash(pixels[start])] = pixels[start];
            }
        }
        return tokens;

        int Hash(uint pixel) => (int)(pixel * 0x1E35A7BD >> (32 - cacheBits));
    }

    // The highest two bits of a number are a symbol. The others follow as they are.
    private static (int Symbol, int Bits, int Count) GetPrefix(int number)
    {
        var value = number - 1;
        if (value < 4)
        {
            return (value, 0, 0);
        }
        var highest = BitOperations.Log2((uint)value);
        return (2 * highest + (value >> (highest - 1) & 1), value & (1 << (highest - 1)) - 1, highest - 1);
    }

    // The first bit of a code comes first.
    private void WriteSymbol((int Code, int Length)[] codes, int symbol)
    {
        var (code, length) = codes[symbol];
        for (var i = length - 1; i >= 0; i--)
        {
            Write(code >> i & 1, 1);
        }
    }

    private (int Code, int Length)[] WriteCode(int symbolCount, IEnumerable<int> symbols)
    {
        var counts = new long[symbolCount];
        foreach (var symbol in symbols)
        {
            counts[symbol]++;
        }
        var used = Enumerable.Range(0, symbolCount).Where(symbol => counts[symbol] > 0).ToArray();
        if (used.Length == 0)
        {
            used = [_random.Next(symbolCount)];
        }

        int[] lengths;
        if (used.Length <= 2 && used[^1] < 256 && _random.Next(4) > 0)
        {
            Write(1, 1);
            Write(used.Length - 1, 1);
            used = [.. used.OrderBy(_ => _random.Next())];
            var isShort = used[0] < 2 && _random.Next(2) == 0;
            Write(isShort ? 0 : 1, 1);
            Write(used[0], isShort ? 1 : 8);
            if (used.Length == 2)
            {
                Write(used[1], 8);
            }
            lengths = new int[symbolCount];
            Array.ForEach(used, symbol => lengths[symbol] = 1);
        }
        else
        {
            // Some symbols that are never used, and counts that give long codes
            for (var i = _random.Next(2) * _random.Next(20); i > 0; i--)
            {
                used = [.. used.Append(_random.Next(symbolCount)).Distinct()];
            }
            var skew = _random.Next(3) == 0 ? _random.Next(1, 30) : 0;
            Array.ForEach(used, symbol => counts[symbol] = Math.Max(1, counts[symbol]) << _random.Next(skew + 1));
            lengths = CreateLengths(counts, 15);
            Write(0, 1);
            WriteLengths(lengths);
        }
        return CreateCodes(lengths);
    }

    private void WriteLengths(int[] lengths)
    {
        // Lengths, and runs of the last one that is not 0, or of 0
        var symbols = new List<(int Symbol, int Bits, int Count)>();
        var previous = 8;
        for (var i = 0; i < lengths.Length;)
        {
            var length = lengths[i];
            var run = 1;
            while (i + run < lengths.Length && lengths[i + run] == length)
            {
                run++;
            }
            if (length == 0 && run >= 3 && _random.Next(8) > 0)
            {
                run = Math.Min(run, run > 10 ? 138 : 10);
                symbols.Add(run > 10 ? (18, run - 11, 7) : (17, run - 3, 3));
            }
            else if (length == previous && run >= 3 && _random.Next(8) > 0)
            {
                run = Math.Min(run, 6);
                symbols.Add((16, run - 3, 2));
            }
            else
            {
                run = 1;
                symbols.Add((length, 0, 0));
                previous = length > 0 ? length : previous;
            }
            i += run;
        }

        // The end can be left out if it is empty.
        var count = symbols.Count;
        while (count > 2 && symbols[count - 1].Symbol is 0 or 17 or 18)
        {
            count--;
        }
        var isCut = count >= 2 && count < symbols.Count && _random.Next(4) > 0;
        symbols = isCut ? symbols[..count] : symbols;

        var counts = new long[19];
        symbols.ForEach(symbol => counts[symbol.Symbol]++);
        var own = CreateLengths(counts, 7);
        int[] order = [17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];
        var last = Math.Max(4, Array.FindLastIndex(order, symbol => own[symbol] > 0) + 1);
        Write(last - 4, 4);
        foreach (var symbol in order[..last])
        {
            Write(own[symbol], 3);
        }
        Write(isCut ? 1 : 0, 1);
        if (isCut)
        {
            var bits = Enumerable.Range(0, 8).First(bits => count - 2 < 1 << (2 + 2 * bits));
            Write(bits, 3);
            Write(count - 2, 2 + 2 * bits);
        }

        var codes = CreateCodes(own);
        foreach (var (symbol, value, bitCount) in symbols)
        {
            WriteSymbol(codes, symbol);
            Write(value, bitCount);
        }
    }

    // The code of Huffman. If a length is too large, the counts come closer to each other.
    private static int[] CreateLengths(long[] counts, int maxLength)
    {
        var lengths = new int[counts.Length];
        while (true)
        {
            var nodes = new PriorityQueue<int[], long>(Enumerable.Range(0, counts.Length).Where(symbol => counts[symbol] > 0).Select(symbol => (new[] { symbol }, counts[symbol])));
            Array.Clear(lengths);
            if (nodes.Count == 1)
            {
                lengths[nodes.Dequeue()[0]] = 1;
                return lengths;
            }
            while (nodes.Count > 1)
            {
                nodes.TryDequeue(out var first, out var firstCount);
                nodes.TryDequeue(out var second, out var secondCount);
                int[] both = [.. first!, .. second!];
                Array.ForEach(both, symbol => lengths[symbol]++);
                nodes.Enqueue(both, firstCount + secondCount);
            }
            if (lengths.Max() <= maxLength)
            {
                return lengths;
            }
            counts = [.. counts.Select(static count => (count + 1) / 2)];
        }
    }

    // Shorter codes come first, and then symbols in their order. A single symbol needs no bits.
    private static (int Code, int Length)[] CreateCodes(int[] lengths)
    {
        var codes = new (int Code, int Length)[lengths.Length];
        if (lengths.Count(static length => length > 0) == 1)
        {
            return codes;
        }
        var code = 0;
        for (var length = 1; length <= 15; length++, code <<= 1)
        {
            for (var symbol = 0; symbol < lengths.Length; symbol++)
            {
                if (lengths[symbol] == length)
                {
                    codes[symbol] = (code++, length);
                }
            }
        }
        return codes;
    }
}
