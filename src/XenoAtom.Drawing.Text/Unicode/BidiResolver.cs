// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using static XenoAtom.Drawing.Text.Unicode.BidiClass;

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>Finds the direction of each character of a paragraph, with the rules of UAX #9.</summary>
/// <remarks>
/// <para>A level is even for left to right and odd for right to left. A higher level is text inside of text with the other direction.</para>
/// <para>The time grows with the length of the text only, whatever is in it. An instance keeps its buffers for the next text, so it is for one
/// thread at a time.</para>
/// </remarks>
internal sealed class BidiResolver
{
    /// <summary>The highest level that characters can ask for. The rules can add 1 to it.</summary>
    public const int MaxDepth = 125;

    private const int MaxBrackets = 63;
    private const int None = -1;

    private const uint IsolateInitiators = 1u << (int)LRI | 1u << (int)RLI | 1u << (int)FSI;

    // Without one of these, a paragraph with the level 0 has no other level.
    private const uint Directional = IsolateInitiators | 1u << (int)R | 1u << (int)AL | 1u << (int)AN
        | 1u << (int)LRE | 1u << (int)LRO | 1u << (int)RLE | 1u << (int)RLO;

    private readonly record struct Status(int Level, BidiClass Override, bool IsIsolate);

    private readonly record struct LevelRun(int Start, int End);

    // The characters that rule X9 keeps: the current class, the level of the rules X, and the place in the text.
    private BidiClass[] _classes = [];
    private byte[] _levels = [];
    private int[] _positions = [];
    private int _count;
    private bool _hasBrackets;

    // For the place in the text of an isolate initiator, that of its PDI, and for a PDI, a number that is not None if it has an initiator.
    private int[] _isolates = [];

    private UnsafeList<LevelRun> _runs = new();
    private BidiClass[] _sequenceClasses = [];
    private int[] _sequencePositions = [];
    private int[] _bracketPairs = [];

    /// <summary>Finds the level of each character of a paragraph.</summary>
    /// <param name="text">The paragraph. A paragraph separator can only be at its end.</param>
    /// <param name="properties">The properties of the text.</param>
    /// <param name="paragraphLevel">The level of the paragraph, 0 or 1, or <see langword="null"/> to take the direction of the first strong character.</param>
    /// <param name="levels">Receives the level of each UTF-16 unit, without the rules for lines: see <see cref="ApplyLineRules"/>.</param>
    /// <returns>The level of the paragraph.</returns>
    public byte Resolve(ReadOnlySpan<char> text, ReadOnlySpan<CharacterProperties> properties, byte? paragraphLevel, Span<byte> levels)
    {
        levels = levels[..text.Length];
        var classes = 0u;
        foreach (var character in properties)
        {
            classes |= character.IsTrailingUnit ? 0 : 1u << (int)character.BidiClass;
        }

        if ((classes & IsolateInitiators) != 0)
        {
            MatchIsolates(properties);
        }
        var level = paragraphLevel ?? GetFirstStrongLevel(properties); // P2, P3
        if (level == 0 && (classes & Directional) == 0)
        {
            levels.Clear();
            return level;
        }

        ResolveExplicitLevels(properties, level);
        if (_count > 0)
        {
            ResolveSequences(text, properties, level, (classes & IsolateInitiators) != 0, levels);
        }

        // What rule X9 removes, and the second unit of a surrogate pair, have the level of the character before.
        var last = level;
        var position = 0;
        for (var i = 0; i < _count; i++)
        {
            levels[position.._positions[i]].Fill(last);
            last = levels[_positions[i]];
            position = _positions[i] + 1;
        }
        levels[position..].Fill(last);
        return level;
    }

    /// <summary>Gives spaces at the end of a line, and those before a tab, the level of the paragraph (L1).</summary>
    /// <param name="properties">The properties of the line.</param>
    /// <param name="paragraphLevel">The level of the paragraph.</param>
    /// <param name="levels">The levels of the line.</param>
    public static void ApplyLineRules(ReadOnlySpan<CharacterProperties> properties, byte paragraphLevel, Span<byte> levels)
    {
        var isReset = true;
        for (var i = properties.Length - 1; i >= 0; i--)
        {
            if (properties[i].IsTrailingUnit)
            {
                continue;
            }
            switch (properties[i].BidiClass)
            {
                case B or S:
                    isReset = true;
                    break;
                case WS or LRI or RLI or FSI or PDI or LRE or LRO or RLE or RLO or PDF or BN:
                    break;
                default:
                    isReset = false;
                    break;
            }
            if (isReset)
            {
                levels[i] = paragraphLevel;
                if (i + 1 < properties.Length && properties[i + 1].IsTrailingUnit)
                {
                    levels[i + 1] = paragraphLevel;
                }
            }
        }
    }

    /// <summary>Finds the end of a paragraph: the place after its separator, or the end of the text.</summary>
    public static int FindParagraphEnd(ReadOnlySpan<CharacterProperties> properties, int start)
    {
        for (var i = start; i < properties.Length; i++)
        {
            if (!properties[i].IsTrailingUnit && properties[i].BidiClass == B)
            {
                var isPair = properties[i].LineBreak == LineBreakClass.CR && i + 1 < properties.Length && properties[i + 1].LineBreak == LineBreakClass.LF;
                return isPair ? i + 2 : i + 1;
            }
        }
        return properties.Length;
    }

    /// <summary>Finds the order from left to right of the characters or runs of a line (L2).</summary>
    /// <param name="levels">The level of each one.</param>
    /// <param name="order">Receives the index of the one at each place, from left to right.</param>
    public static void GetVisualOrder(ReadOnlySpan<byte> levels, Span<int> order)
    {
        var highest = 0;
        var lowestOdd = int.MaxValue;
        for (var i = 0; i < levels.Length; i++)
        {
            order[i] = i;
            highest = Math.Max(highest, levels[i]);
            lowestOdd = Math.Min(lowestOdd, levels[i] | 1);
        }

        // All that is at this level or higher is together in the order, because each pass before turned a part of it only.
        for (var level = highest; level >= lowestOdd; level--)
        {
            for (var start = 0; start < levels.Length; start++)
            {
                if (levels[start] >= level)
                {
                    var end = start + 1;
                    while (end < levels.Length && levels[end] >= level)
                    {
                        end++;
                    }
                    order[start..end].Reverse();
                    start = end;
                }
            }
        }
    }

    // BD9
    private void MatchIsolates(ReadOnlySpan<CharacterProperties> properties)
    {
        EnsureLength(ref _isolates, properties.Length);
        var isolates = _isolates.AsSpan(0, properties.Length);

        // While an initiator is open, it has the place of the one around it.
        var open = None;
        for (var i = 0; i < properties.Length; i++)
        {
            switch (properties[i].IsTrailingUnit ? BN : properties[i].BidiClass)
            {
                case LRI or RLI or FSI:
                    isolates[i] = open;
                    open = i;
                    break;
                case PDI when open == None:
                    isolates[i] = None;
                    break;
                case PDI:
                    var around = isolates[open];
                    isolates[open] = i;
                    isolates[i] = open;
                    open = around;
                    break;
                case B:
                    CloseAll(isolates);
                    break;
            }
        }
        CloseAll(isolates);

        void CloseAll(Span<int> isolates)
        {
            while (open != None)
            {
                var around = isolates[open];
                isolates[open] = None;
                open = around;
            }
        }
    }

    /// <summary>Gets the direction of the first strong character of a paragraph that is not in an isolate (P2), or <see cref="TextDirection.Automatic"/>.</summary>
    public static TextDirection GetDirection(ReadOnlySpan<CharacterProperties> properties)
    {
        // After an isolate that nothing closes, there is only text inside of it.
        var isolates = 0;
        foreach (var character in properties)
        {
            switch (character.IsTrailingUnit ? BN : character.BidiClass)
            {
                case L when isolates == 0:
                    return TextDirection.LeftToRight;
                case R or AL when isolates == 0:
                    return TextDirection.RightToLeft;
                case LRI or RLI or FSI:
                    isolates++;
                    break;
                case PDI when isolates > 0:
                    isolates--;
                    break;
                case B:
                    return TextDirection.Automatic;
            }
        }
        return TextDirection.Automatic;
    }

    // P2 and P3, for a paragraph or for what is after an FSI. A character is read at most twice, because the isolates inside are skipped.
    private byte GetFirstStrongLevel(ReadOnlySpan<CharacterProperties> properties, int start = 0)
    {
        for (var i = start; i < properties.Length; i++)
        {
            if (properties[i].IsTrailingUnit)
            {
                continue;
            }
            switch (properties[i].BidiClass)
            {
                case L:
                    return 0;
                case R or AL:
                    return 1;
                case LRI or RLI or FSI when _isolates[i] != None:
                    i = _isolates[i];
                    break;
                case LRI or RLI or FSI or B:
                    return 0;
                case PDI when start > 0: // The end of the FSI
                    return 0;
            }
        }
        return 0;
    }

    // X1 to X9
    private void ResolveExplicitLevels(ReadOnlySpan<CharacterProperties> properties, byte paragraphLevel)
    {
        EnsureLength(ref _classes, properties.Length);
        EnsureLength(ref _levels, properties.Length);
        EnsureLength(ref _positions, properties.Length);
        _count = 0;
        _hasBrackets = false;

        Span<Status> stack = stackalloc Status[MaxDepth + 2];
        var depth = 0;
        stack[0] = new Status(paragraphLevel, ON, false);
        var overflowIsolates = 0;
        var overflowEmbeddings = 0;
        var validIsolates = 0;
        for (var i = 0; i < properties.Length; i++)
        {
            var character = properties[i];
            if (character.IsTrailingUnit)
            {
                continue;
            }

            var bidiClass = character.BidiClass;
            switch (bidiClass)
            {
                case BN:
                    break;

                case RLE or LRE or RLO or LRO: // X2 to X5
                {
                    var level = GetNextLevel(stack[depth].Level, isRightToLeft: bidiClass is RLE or RLO);
                    if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                    {
                        stack[++depth] = new Status(level, bidiClass switch { RLO => R, LRO => L, _ => ON }, false);
                    }
                    else if (overflowIsolates == 0)
                    {
                        overflowEmbeddings++;
                    }
                    break;
                }

                case RLI or LRI or FSI: // X5a to X5c
                {
                    Keep(i, bidiClass, stack[depth]);
                    var isRightToLeft = bidiClass == RLI || bidiClass == FSI && GetFirstStrongLevel(properties, i + 1) == 1;
                    var level = GetNextLevel(stack[depth].Level, isRightToLeft);
                    if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                    {
                        validIsolates++;
                        stack[++depth] = new Status(level, ON, true);
                    }
                    else
                    {
                        overflowIsolates++;
                    }
                    break;
                }

                case PDI: // X6a
                    if (overflowIsolates > 0)
                    {
                        overflowIsolates--;
                    }
                    else if (validIsolates > 0)
                    {
                        overflowEmbeddings = 0;
                        while (!stack[depth].IsIsolate)
                        {
                            depth--;
                        }
                        depth--;
                        validIsolates--;
                    }
                    Keep(i, bidiClass, stack[depth]);
                    break;

                case PDF: // X7
                    if (overflowIsolates > 0)
                    {
                        break;
                    }
                    if (overflowEmbeddings > 0)
                    {
                        overflowEmbeddings--;
                    }
                    else if (depth > 0 && !stack[depth].IsIsolate)
                    {
                        depth--;
                    }
                    break;

                case B: // X8
                    depth = 0;
                    overflowIsolates = 0;
                    overflowEmbeddings = 0;
                    validIsolates = 0;
                    Keep(i, bidiClass, stack[0]);
                    break;

                default: // X6
                    _hasBrackets |= character.BracketOffset != 0;
                    Keep(i, bidiClass, stack[depth]);
                    break;
            }
        }
    }

    private void Keep(int position, BidiClass bidiClass, Status status)
    {
        _classes[_count] = status.Override == ON ? bidiClass : status.Override;
        _levels[_count] = (byte)status.Level;
        _positions[_count] = position;
        _count++;
    }

    private static int GetNextLevel(int level, bool isRightToLeft) => isRightToLeft ? level + 1 | 1 : level + 2 & ~1;

    // X10
    private void ResolveSequences(ReadOnlySpan<char> text, ReadOnlySpan<CharacterProperties> properties, byte paragraphLevel, bool hasIsolates, Span<byte> levels)
    {
        _runs.Clear();
        for (var start = 0; start < _count;)
        {
            var end = start + 1;
            while (end < _count && _levels[end] == _levels[start])
            {
                end++;
            }
            if (hasIsolates && HasInitiator(properties, _positions[start]))
            {
                _isolates[_positions[start]] = _runs.Count; // Now the way from an initiator to the run of its PDI is short.
            }
            _runs.Add(new LevelRun(start, end));
            start = end;
        }

        if (hasIsolates)
        {
            EnsureLength(ref _sequenceClasses, _count);
            EnsureLength(ref _sequencePositions, _count);
        }
        if (_hasBrackets)
        {
            EnsureLength(ref _bracketPairs, _count);
        }

        foreach (var first in _runs)
        {
            var classes = _classes.AsSpan(first.Start..first.End);
            ReadOnlySpan<int> positions = _positions.AsSpan(first.Start..first.End);
            var last = first;
            var isOpen = false; // An isolate starts at the end and has no end.
            if (hasIsolates)
            {
                if (HasInitiator(properties, _positions[first.Start]))
                {
                    continue; // It belongs to the sequence of its initiator.
                }

                // BD13: the runs before, inside of and after an isolate follow each other in one sequence without the text of the isolate.
                var length = 0;
                while (IsInitiator(properties[_positions[last.End - 1]]))
                {
                    var end = _isolates[_positions[last.End - 1]];
                    if (end == None)
                    {
                        isOpen = true;
                        break;
                    }
                    Append(last, ref length);
                    last = _runs[_isolates[end]];
                }
                if (length > 0)
                {
                    Append(last, ref length);
                    classes = _sequenceClasses.AsSpan(0, length);
                    positions = _sequencePositions.AsSpan(0, length);
                }
            }

            int level = _levels[first.Start];
            int levelBefore = first.Start > 0 ? _levels[first.Start - 1] : paragraphLevel;
            int levelAfter = last.End < _count && !isOpen ? _levels[last.End] : paragraphLevel;
            var startOfSequence = GetDirection(Math.Max(level, levelBefore));
            var endOfSequence = GetDirection(Math.Max(level, levelAfter));

            ResolveWeakClasses(classes, startOfSequence);
            if (_hasBrackets)
            {
                ResolveBrackets(text, properties, classes, positions, GetDirection(level), startOfSequence);
            }
            ResolveNeutralClasses(classes, GetDirection(level), startOfSequence, endOfSequence);

            // I1, I2
            for (var i = 0; i < classes.Length; i++)
            {
                var raise = (level & 1) == 0
                    ? classes[i] switch { L => 0, R => 1, _ => 2 }
                    : classes[i] == R ? 0 : 1;
                levels[positions[i]] = (byte)(level + raise);
            }
        }

        void Append(LevelRun run, ref int length)
        {
            _classes.AsSpan(run.Start..run.End).CopyTo(_sequenceClasses.AsSpan(length));
            _positions.AsSpan(run.Start..run.End).CopyTo(_sequencePositions.AsSpan(length));
            length += run.End - run.Start;
        }
    }

    private bool HasInitiator(ReadOnlySpan<CharacterProperties> properties, int position) =>
        properties[position].BidiClass == PDI && _isolates[position] != None;

    private static bool IsInitiator(CharacterProperties character) => character.BidiClass is LRI or RLI or FSI;

    private static BidiClass GetDirection(int level) => (level & 1) == 0 ? L : R;

    private static void ResolveWeakClasses(Span<BidiClass> classes, BidiClass startOfSequence)
    {
        // W1 to W3
        var before = startOfSequence;
        var strong = startOfSequence;
        foreach (ref var current in classes)
        {
            if (current == NSM)
            {
                current = before is LRI or RLI or FSI or PDI ? ON : before;
            }
            before = current;
            switch (current)
            {
                case L or R:
                    strong = current;
                    break;
                case AL:
                    strong = AL;
                    current = R;
                    break;
                case EN when strong == AL:
                    current = AN;
                    break;
            }
        }

        // W4 to W7. The class before is the one that W4 left.
        before = startOfSequence;
        strong = startOfSequence;
        for (var i = 0; i < classes.Length; i++)
        {
            var current = classes[i];
            switch (current)
            {
                case L or R:
                    strong = current;
                    before = current;
                    break;

                case EN:
                    classes[i] = strong == L ? L : EN;
                    before = EN;
                    break;

                case ES or CS:
                    var after = i + 1 < classes.Length ? classes[i + 1] : ON;
                    current = before == after && (before == EN || before == AN && current == CS) ? before : ON;
                    classes[i] = current == EN && strong == L ? L : current;
                    before = current;
                    break;

                case ET:
                    var end = i + 1;
                    while (end < classes.Length && classes[end] == ET)
                    {
                        end++;
                    }
                    var isNumber = before == EN || end < classes.Length && classes[end] == EN;
                    classes[i..end].Fill(!isNumber ? ON : strong == L ? L : EN);
                    before = ET;
                    i = end - 1;
                    break;

                default:
                    before = current;
                    break;
            }
        }
    }

    // N0
    private void ResolveBrackets(
        ReadOnlySpan<char> text,
        ReadOnlySpan<CharacterProperties> properties,
        Span<BidiClass> classes,
        ReadOnlySpan<int> positions,
        BidiClass embedding,
        BidiClass startOfSequence)
    {
        // BD16. For a bracket that opens, the place of its partner if there is a character with the direction of the embedding between them, and that
        // number negated if there are only others. 0 if there is no partner, or nothing with a direction between them.
        var pairs = _bracketPairs.AsSpan(0, classes.Length);
        pairs.Clear();
        Span<(char Closing, int Position, int EmbeddingCount, int OppositeCount)> stack = stackalloc (char, int, int, int)[MaxBrackets];
        var depth = 0;
        var embeddingCount = 0;
        var oppositeCount = 0;
        var hasPairs = false;
        for (var i = 0; i < classes.Length; i++)
        {
            if (classes[i] != ON)
            {
                if (TryGetStrongDirection(classes[i], out var direction))
                {
                    embeddingCount += direction == embedding ? 1 : 0;
                    oppositeCount += direction == embedding ? 0 : 1;
                }
                continue;
            }

            var character = properties[positions[i]];
            if (character.BracketOffset == 0)
            {
                continue;
            }
            var closing = UnicodeData.GetClosingBracket(text[positions[i]], character);
            if (character.IsOpeningBracket)
            {
                if (depth == MaxBrackets)
                {
                    return;
                }
                stack[depth++] = (closing, i, embeddingCount, oppositeCount);
                continue;
            }
            for (var opening = depth - 1; opening >= 0; opening--)
            {
                if (stack[opening].Closing == closing)
                {
                    pairs[stack[opening].Position] = embeddingCount > stack[opening].EmbeddingCount ? i : oppositeCount > stack[opening].OppositeCount ? -i : 0;
                    depth = opening;
                    hasPairs = true;
                    break;
                }
            }
        }
        if (!hasPairs)
        {
            return;
        }

        // The pairs in the order of the brackets that open. All before the current one is final, so the last strong direction needs no search.
        var strong = startOfSequence;
        for (var i = 0; i < classes.Length; i++)
        {
            if (pairs[i] != 0)
            {
                var direction = pairs[i] > 0 ? embedding : strong;
                SetBracket(properties, classes, positions, i, direction);
                SetBracket(properties, classes, positions, Math.Abs(pairs[i]), direction);
            }
            if (TryGetStrongDirection(classes[i], out var current))
            {
                strong = current;
            }
        }
    }

    // Marks have the class of the bracket before them.
    private static void SetBracket(
        ReadOnlySpan<CharacterProperties> properties,
        Span<BidiClass> classes,
        ReadOnlySpan<int> positions,
        int bracket,
        BidiClass direction)
    {
        classes[bracket] = direction;
        for (var i = bracket + 1; i < classes.Length && properties[positions[i]].BidiClass == NSM; i++)
        {
            classes[i] = direction;
        }
    }

    // N1, N2
    private static void ResolveNeutralClasses(Span<BidiClass> classes, BidiClass embedding, BidiClass startOfSequence, BidiClass endOfSequence)
    {
        var before = startOfSequence;
        for (var i = 0; i < classes.Length; i++)
        {
            if (TryGetStrongDirection(classes[i], out var direction))
            {
                before = direction;
                continue;
            }

            var end = i + 1;
            var after = endOfSequence;
            while (end < classes.Length)
            {
                if (TryGetStrongDirection(classes[end], out direction))
                {
                    after = direction;
                    break;
                }
                end++;
            }
            classes[i..end].Fill(before == after ? before : embedding);
            i = end - 1;
        }
    }

    // Numbers count as right to left here.
    private static bool TryGetStrongDirection(BidiClass bidiClass, out BidiClass direction)
    {
        direction = bidiClass == L ? L : R;
        return bidiClass is L or R or EN or AN;
    }

    private static void EnsureLength<T>(ref T[] array, int length)
    {
        if (array.Length < length)
        {
            array = new T[Math.Max(length, Math.Min(array.Length * 2L, Array.MaxLength))];
        }
    }
}
