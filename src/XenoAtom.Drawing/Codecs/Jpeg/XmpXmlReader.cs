// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace XenoAtom.Drawing.Codecs.Jpeg;

/// <summary>
/// Minimal, zero-allocation UTF-8 XML reader for XMP packets embedded in JPEG files.
/// Supports elements, arbitrary numbers of attributes, XML namespaces (default and prefixed), text, CDATA,
/// the five predefined entities and numeric character references, skips comments and processing instructions,
/// refuses <c>&lt;!DOCTYPE</c>, and bounds nesting depth. Never throws on malformed input.
/// </summary>
internal ref struct XmpXmlReader
{
    public const int MaxLength = 1 << 20;
    private const int MaxDepth = 64;
    private const int MaxNamespaces = 128;

    public enum Token : byte
    {
        End,
        StartElement,
        EndElement,
        Text,
        Error,
    }

    public readonly record struct ByteRange(int Start, int Length)
    {
        public bool IsEmpty => Length == 0;
        public ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> data) => data.Slice(Start, Length);
    }

    private readonly record struct NamespaceBinding(int Depth, ByteRange Prefix, ByteRange Uri);

    [InlineArray(MaxDepth)]
    private struct ElementStack { private ByteRange _e0; }

    [InlineArray(MaxNamespaces)]
    private struct NamespaceStack { private NamespaceBinding _e0; }

    private readonly ReadOnlySpan<byte> _data;
    private int _pos;
    private int _depth;
    private int _nsCount;
    private int _pendingPopDepth;
    private bool _pendingSelfClose;
    private bool _failed;
    private ByteRange _currentPrefix;
    private ByteRange _currentLocalName;
    private ByteRange _currentAttrRange;
    private ByteRange _currentText;
    private bool _currentTextIsCdata;
    private ElementStack _elements;
    private NamespaceStack _namespaces;

    public XmpXmlReader(ReadOnlySpan<byte> utf8)
    {
        // Trim UTF-8 BOM and trailing NUL padding written by some cameras.
        if (utf8.Length >= 3 && utf8[0] == 0xEF && utf8[1] == 0xBB && utf8[2] == 0xBF)
        {
            utf8 = utf8[3..];
        }
        utf8 = utf8.TrimEnd((byte)0);

        _data = utf8;
        _pos = 0;
        _depth = 0;
        _nsCount = 0;
        _pendingPopDepth = 0;
        _pendingSelfClose = false;
        _failed = utf8.Length > MaxLength;
        _currentPrefix = default;
        _currentLocalName = default;
        _currentAttrRange = default;
        _currentText = default;
        _currentTextIsCdata = false;
    }

    /// <summary>Gets the current nesting depth (1 for the root element).</summary>
    public readonly int Depth => _depth;

    /// <summary>Gets whether the current start element is self-closing (<c>&lt;tag/&gt;</c>).</summary>
    public readonly bool IsEmptyElement => _pendingSelfClose;

    /// <summary>Gets whether the current start or end element matches the given namespace URI and local name.</summary>
    public readonly bool IsElement(ReadOnlySpan<byte> namespaceUri, ReadOnlySpan<byte> localName)
        => _currentLocalName.Slice(_data).SequenceEqual(localName) && NamespaceMatches(_currentPrefix, namespaceUri, isAttribute: false);

    /// <summary>Gets whether the current start or end element is in the given namespace URI.</summary>
    public readonly bool IsInNamespace(ReadOnlySpan<byte> namespaceUri)
        => NamespaceMatches(_currentPrefix, namespaceUri, isAttribute: false);

    /// <summary>Gets the local name of the current start or end element.</summary>
    public readonly ReadOnlySpan<byte> LocalName => _currentLocalName.Slice(_data);

    /// <summary>Gets the raw UTF-8 text of the current <see cref="Token.Text"/> token.</summary>
    public readonly ReadOnlySpan<byte> RawText => _currentText.Slice(_data);

    /// <summary>Gets whether the current <see cref="Token.Text"/> token came from a CDATA section (no entity unescaping).</summary>
    public readonly bool IsCdata => _currentTextIsCdata;

    /// <summary>Finds an attribute on the current start element by namespace URI and local name.</summary>
    public readonly bool TryGetAttribute(ReadOnlySpan<byte> namespaceUri, ReadOnlySpan<byte> localName, out ReadOnlySpan<byte> rawValue)
    {
        var cursor = 0;
        while (TryReadNextAttribute(ref cursor, out var prefix, out var name, out var val))
        {
            if (name.Slice(_data).SequenceEqual(localName) && NamespaceMatches(prefix, namespaceUri, isAttribute: true))
            {
                rawValue = val.Slice(_data);
                return true;
            }
        }
        rawValue = default;
        return false;
    }

    /// <summary>Iterates non-namespace attributes on the current start element in a given namespace.</summary>
    public readonly bool TryNextAttribute(ref int cursor, ReadOnlySpan<byte> namespaceUri, out ReadOnlySpan<byte> localName, out ReadOnlySpan<byte> rawValue)
    {
        while (TryReadNextAttribute(ref cursor, out var prefix, out var name, out var val))
        {
            if (NamespaceMatches(prefix, namespaceUri, isAttribute: true))
            {
                localName = name.Slice(_data);
                rawValue = val.Slice(_data);
                return true;
            }
        }
        localName = default;
        rawValue = default;
        return false;
    }

    /// <summary>Advances to the next XML token.</summary>
    public Token Read()
    {
        if (_failed)
        {
            return Token.Error;
        }

        // Pop namespace bindings of the previous EndElement now that the caller has inspected it.
        if (_pendingPopDepth > 0)
        {
            while (_nsCount > 0 && _namespaces[_nsCount - 1].Depth >= _pendingPopDepth)
            {
                _nsCount--;
            }
            _pendingPopDepth = 0;
        }

        if (_pendingSelfClose)
        {
            _pendingSelfClose = false;
            _currentAttrRange = default;
            _pendingPopDepth = _depth;
            _depth--;
            return Token.EndElement;
        }

        while (_pos < _data.Length)
        {
            if (_data[_pos] == (byte)'<')
            {
                if (_pos + 1 >= _data.Length)
                {
                    return Fail();
                }

                var next = _data[_pos + 1];
                if (next == (byte)'?')
                {
                    if (!SkipProcessingInstruction())
                    {
                        return Fail();
                    }
                    continue;
                }
                if (next == (byte)'!')
                {
                    if (_data[_pos..].StartsWith("<!--"u8))
                    {
                        if (!SkipComment())
                        {
                            return Fail();
                        }
                        continue;
                    }
                    if (_data[_pos..].StartsWith("<![CDATA["u8))
                    {
                        if (_depth == 0)
                        {
                            return Fail();
                        }
                        return ReadCdata();
                    }
                    // Refuse <!DOCTYPE and any other markup declarations.
                    return Fail();
                }
                if (next == (byte)'/')
                {
                    return ReadEndElement();
                }
                return ReadStartElement();
            }

            var textStart = _pos;
            var lt = _data[_pos..].IndexOf((byte)'<');
            _pos = lt < 0 ? _data.Length : _pos + lt;
            var slice = _data.Slice(textStart, _pos - textStart);
            if (IsAllWhitespace(slice))
            {
                continue;
            }
            if (_depth == 0)
            {
                return Fail();
            }
            _currentText = new(textStart, slice.Length);
            _currentTextIsCdata = false;
            return Token.Text;
        }

        return _depth == 0 ? Token.End : Fail();
    }

    /// <summary>
    /// Unescapes XML character entities (<c>&amp;amp;</c>, <c>&amp;lt;</c>, <c>&amp;gt;</c>, <c>&amp;quot;</c>, <c>&amp;apos;</c>,
    /// decimal <c>&amp;#...;</c>, and hexadecimal <c>&amp;#x...;</c>) into <paramref name="destination"/>.
    /// </summary>
    public static bool TryUnescape(ReadOnlySpan<byte> raw, Span<byte> destination, out int written)
    {
        written = 0;
        var pos = 0;
        while (pos < raw.Length)
        {
            var amp = raw[pos..].IndexOf((byte)'&');
            var literalLen = amp < 0 ? raw.Length - pos : amp;
            if (literalLen > 0)
            {
                if (written + literalLen > destination.Length)
                {
                    return false;
                }
                raw.Slice(pos, literalLen).CopyTo(destination[written..]);
                written += literalLen;
                pos += literalLen;
            }
            if (amp < 0)
            {
                break;
            }

            var semi = raw[(pos + 1)..].IndexOf((byte)';');
            if (semi <= 0)
            {
                return false;
            }
            var entity = raw.Slice(pos + 1, semi);
            pos += semi + 2;

            if (entity.SequenceEqual("amp"u8))
            {
                if (!AppendByte(destination, ref written, (byte)'&')) return false;
            }
            else if (entity.SequenceEqual("lt"u8))
            {
                if (!AppendByte(destination, ref written, (byte)'<')) return false;
            }
            else if (entity.SequenceEqual("gt"u8))
            {
                if (!AppendByte(destination, ref written, (byte)'>')) return false;
            }
            else if (entity.SequenceEqual("quot"u8))
            {
                if (!AppendByte(destination, ref written, (byte)'"')) return false;
            }
            else if (entity.SequenceEqual("apos"u8))
            {
                if (!AppendByte(destination, ref written, (byte)'\'')) return false;
            }
            else if (entity.Length >= 2 && entity[0] == (byte)'#')
            {
                if (!TryParseCharRef(entity[1..], out var rune))
                {
                    return false;
                }
                if (!rune.TryEncodeToUtf8(destination[written..], out var runeLen))
                {
                    return false;
                }
                written += runeLen;
            }
            else
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Decodes an attribute or text value into a trimmed UTF-8 slice (fast path without copying when no entities appear).</summary>
    public static bool TryDecodeValue(ReadOnlySpan<byte> raw, bool isCdata, Span<byte> scratch, out ReadOnlySpan<byte> decoded)
    {
        if (isCdata || raw.IndexOf((byte)'&') < 0)
        {
            decoded = TrimWhitespace(raw);
            return true;
        }
        if (!TryUnescape(raw, scratch, out var written))
        {
            decoded = default;
            return false;
        }
        decoded = TrimWhitespace(scratch[..written]);
        return true;
    }

    /// <summary>Parses a finite <see cref="double"/> from a raw XML UTF-8 value (unescaping entities if present).</summary>
    public static bool TryParseDouble(ReadOnlySpan<byte> raw, bool isCdata, out double value)
    {
        Span<byte> scratch = stackalloc byte[128];
        if (!TryDecodeValue(raw, isCdata, scratch, out var decoded) || decoded.IsEmpty)
        {
            value = 0;
            return false;
        }
        return double.TryParse(decoded, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    /// <summary>Parses a non-negative <see cref="long"/> from a raw XML UTF-8 value.</summary>
    public static bool TryParseNonNegativeLong(ReadOnlySpan<byte> raw, bool isCdata, out long value)
    {
        Span<byte> scratch = stackalloc byte[64];
        if (!TryDecodeValue(raw, isCdata, scratch, out var decoded) || decoded.IsEmpty)
        {
            value = 0;
            return false;
        }
        return long.TryParse(decoded, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= 0;
    }

    /// <summary>Checks whether a raw XML value equals an ASCII token after trimming and entity unescaping.</summary>
    public static bool ValueEquals(ReadOnlySpan<byte> raw, bool isCdata, ReadOnlySpan<byte> expected)
    {
        Span<byte> scratch = stackalloc byte[128];
        return TryDecodeValue(raw, isCdata, scratch, out var decoded) && decoded.SequenceEqual(expected);
    }

    /// <summary>Checks whether a raw XML value equals an ASCII token case-insensitively.</summary>
    public static bool ValueEqualsAsciiIgnoreCase(ReadOnlySpan<byte> raw, bool isCdata, ReadOnlySpan<byte> expected)
    {
        Span<byte> scratch = stackalloc byte[128];
        if (!TryDecodeValue(raw, isCdata, scratch, out var decoded) || decoded.Length != expected.Length)
        {
            return false;
        }
        for (var i = 0; i < decoded.Length; i++)
        {
            var a = decoded[i];
            var b = expected[i];
            if (a != b && (a | 0x20) != (b | 0x20))
            {
                return false;
            }
            if (a != b && (uint)((b | 0x20) - 'a') > ('z' - 'a'))
            {
                return false;
            }
        }
        return true;
    }

    private readonly bool TryReadNextAttribute(ref int cursor, out ByteRange prefix, out ByteRange localName, out ByteRange rawValue)
    {
        var end = _currentAttrRange.Start + _currentAttrRange.Length;
        var pos = _currentAttrRange.Start + cursor;
        while (pos < end)
        {
            while (pos < end && IsWhitespace(_data[pos])) pos++;
            if (pos >= end)
            {
                break;
            }

            var nameStart = pos;
            while (pos < end && IsNameChar(_data[pos])) pos++;
            var rawName = new ByteRange(nameStart, pos - nameStart);

            while (pos < end && IsWhitespace(_data[pos])) pos++;
            pos++; // '='
            while (pos < end && IsWhitespace(_data[pos])) pos++;
            var quote = _data[pos++];
            var valStart = pos;
            var valLen = _data.Slice(pos, end - pos).IndexOf(quote);
            pos += valLen + 1;

            cursor = pos - _currentAttrRange.Start;
            SplitQualifiedName(rawName, out prefix, out localName);
            var rawNameSlice = rawName.Slice(_data);
            if (rawNameSlice.SequenceEqual("xmlns"u8) || prefix.Slice(_data).SequenceEqual("xmlns"u8))
            {
                continue;
            }
            rawValue = new(valStart, valLen);
            return true;
        }

        cursor = _currentAttrRange.Length;
        prefix = default;
        localName = default;
        rawValue = default;
        return false;
    }

    private Token ReadStartElement()
    {
        _pos++; // skip '<'
        if (!ReadName(out var rawName))
        {
            return Fail();
        }
        if (_depth >= MaxDepth)
        {
            return Fail();
        }

        _elements[_depth] = rawName;
        _depth++;
        var nsStartForElement = _nsCount;
        var attrSpanStart = _pos;
        var attrSpanEnd = _pos;
        var needSpaceBeforeAttr = true;

        while (true)
        {
            var beforeWs = _pos;
            SkipWhitespace();
            var hadSpace = _pos > beforeWs;
            if (_pos >= _data.Length)
            {
                return Fail();
            }

            var b = _data[_pos];
            if (b == (byte)'>')
            {
                attrSpanEnd = beforeWs;
                _pos++;
                _pendingSelfClose = false;
                break;
            }
            if (b == (byte)'/')
            {
                if (_pos + 1 >= _data.Length || _data[_pos + 1] != (byte)'>')
                {
                    return Fail();
                }
                attrSpanEnd = beforeWs;
                _pos += 2;
                _pendingSelfClose = true;
                break;
            }

            if (needSpaceBeforeAttr && !hadSpace)
            {
                return Fail();
            }
            needSpaceBeforeAttr = true;

            if (!ReadName(out var attrRawName))
            {
                return Fail();
            }
            SkipWhitespace();
            if (_pos >= _data.Length || _data[_pos] != (byte)'=')
            {
                return Fail();
            }
            _pos++;
            SkipWhitespace();
            if (_pos >= _data.Length || (_data[_pos] is not ((byte)'"' or (byte)'\'')))
            {
                return Fail();
            }
            var quote = _data[_pos++];
            var valStart = _pos;
            var valEnd = _data[_pos..].IndexOf(quote);
            if (valEnd < 0)
            {
                return Fail();
            }
            var valRange = new ByteRange(valStart, valEnd);
            if (valRange.Slice(_data).IndexOf((byte)'<') >= 0)
            {
                return Fail();
            }
            _pos += valEnd + 1;

            SplitQualifiedName(attrRawName, out var attrPrefix, out var attrLocal);
            var attrRawSlice = attrRawName.Slice(_data);
            if (attrRawSlice.SequenceEqual("xmlns"u8))
            {
                if (_nsCount >= MaxNamespaces)
                {
                    return Fail();
                }
                _namespaces[_nsCount++] = new(_depth, default, valRange);
            }
            else if (attrPrefix.Slice(_data).SequenceEqual("xmlns"u8))
            {
                if (attrLocal.IsEmpty || _nsCount >= MaxNamespaces)
                {
                    return Fail();
                }
                _namespaces[_nsCount++] = new(_depth, attrLocal, valRange);
            }
        }

        _currentAttrRange = new(attrSpanStart, Math.Max(0, attrSpanEnd - attrSpanStart));
        SplitQualifiedName(rawName, out _currentPrefix, out _currentLocalName);
        if (!_currentPrefix.IsEmpty && !HasNamespaceBinding(_currentPrefix))
        {
            _nsCount = nsStartForElement;
            return Fail();
        }
        return Token.StartElement;
    }

    private Token ReadEndElement()
    {
        _pos += 2; // skip "</"
        if (!ReadName(out var rawName))
        {
            return Fail();
        }
        SkipWhitespace();
        if (_pos >= _data.Length || _data[_pos] != (byte)'>')
        {
            return Fail();
        }
        _pos++;

        if (_depth == 0 || !_elements[_depth - 1].Slice(_data).SequenceEqual(rawName.Slice(_data)))
        {
            return Fail();
        }

        SplitQualifiedName(rawName, out _currentPrefix, out _currentLocalName);
        _currentAttrRange = default;
        _pendingPopDepth = _depth;
        _depth--;
        return Token.EndElement;
    }

    private Token ReadCdata()
    {
        _pos += 9; // skip "<![CDATA["
        var end = _data[_pos..].IndexOf("]]>"u8);
        if (end < 0)
        {
            return Fail();
        }
        _currentText = new(_pos, end);
        _currentTextIsCdata = true;
        _pos += end + 3;
        return Token.Text;
    }

    private bool SkipComment()
    {
        _pos += 4; // skip "<!--"
        var end = _data[_pos..].IndexOf("-->"u8);
        if (end < 0)
        {
            return false;
        }
        // XML 1.0 §2.5 forbids "--" inside comments.
        if (_data.Slice(_pos, end).IndexOf("--"u8) >= 0)
        {
            return false;
        }
        _pos += end + 3;
        return true;
    }

    private bool SkipProcessingInstruction()
    {
        _pos += 2; // skip "<?"
        var end = _data[_pos..].IndexOf("?>"u8);
        if (end < 0)
        {
            return false;
        }
        _pos += end + 2;
        return true;
    }

    private bool ReadName(out ByteRange range)
    {
        var start = _pos;
        if (_pos >= _data.Length || !IsNameStartChar(_data[_pos]))
        {
            range = default;
            return false;
        }
        _pos++;
        while (_pos < _data.Length && IsNameChar(_data[_pos]))
        {
            _pos++;
        }
        range = new(start, _pos - start);
        return true;
    }

    private readonly void SplitQualifiedName(ByteRange raw, out ByteRange prefix, out ByteRange localName)
    {
        var slice = raw.Slice(_data);
        var colon = slice.IndexOf((byte)':');
        if (colon < 0)
        {
            prefix = default;
            localName = raw;
        }
        else
        {
            prefix = new(raw.Start, colon);
            localName = new(raw.Start + colon + 1, raw.Length - colon - 1);
        }
    }

    private readonly bool HasNamespaceBinding(ByteRange prefix)
    {
        var prefixSlice = prefix.Slice(_data);
        if (prefixSlice.SequenceEqual("xml"u8))
        {
            return true;
        }
        for (var i = _nsCount - 1; i >= 0; i--)
        {
            if (_namespaces[i].Prefix.Slice(_data).SequenceEqual(prefixSlice))
            {
                return true;
            }
        }
        return false;
    }

    private readonly bool NamespaceMatches(ByteRange prefix, ReadOnlySpan<byte> expectedUri, bool isAttribute)
    {
        if (prefix.IsEmpty)
        {
            if (isAttribute)
            {
                return expectedUri.IsEmpty;
            }
            for (var i = _nsCount - 1; i >= 0; i--)
            {
                if (_namespaces[i].Prefix.IsEmpty)
                {
                    return ValueEquals(_namespaces[i].Uri.Slice(_data), isCdata: false, expectedUri);
                }
            }
            return expectedUri.IsEmpty;
        }

        var prefixSlice = prefix.Slice(_data);
        for (var i = _nsCount - 1; i >= 0; i--)
        {
            if (_namespaces[i].Prefix.Slice(_data).SequenceEqual(prefixSlice))
            {
                return ValueEquals(_namespaces[i].Uri.Slice(_data), isCdata: false, expectedUri);
            }
        }
        return false;
    }

    private void SkipWhitespace()
    {
        while (_pos < _data.Length && IsWhitespace(_data[_pos]))
        {
            _pos++;
        }
    }

    private Token Fail()
    {
        _failed = true;
        return Token.Error;
    }

    private static bool TryParseCharRef(ReadOnlySpan<byte> digits, out Rune rune)
    {
        rune = default;
        if (digits.IsEmpty)
        {
            return false;
        }

        uint codePoint = 0;
        if (digits[0] is (byte)'x' or (byte)'X')
        {
            if (digits.Length < 2)
            {
                return false;
            }
            for (var i = 1; i < digits.Length; i++)
            {
                var c = digits[i];
                uint d;
                if (c is >= (byte)'0' and <= (byte)'9') d = (uint)(c - '0');
                else if (c is >= (byte)'a' and <= (byte)'f') d = (uint)(c - 'a' + 10);
                else if (c is >= (byte)'A' and <= (byte)'F') d = (uint)(c - 'A' + 10);
                else return false;
                codePoint = codePoint * 16 + d;
                if (codePoint > 0x10FFFF)
                {
                    return false;
                }
            }
        }
        else
        {
            for (var i = 0; i < digits.Length; i++)
            {
                var c = digits[i];
                if (c is < (byte)'0' or > (byte)'9')
                {
                    return false;
                }
                codePoint = codePoint * 10 + (uint)(c - '0');
                if (codePoint > 0x10FFFF)
                {
                    return false;
                }
            }
        }

        // XML 1.0 §2.2 Char production rejects NUL and control characters other than HT/LF/CR.
        if (codePoint == 0 || (codePoint < 0x20 && codePoint is not (0x09 or 0x0A or 0x0D)))
        {
            return false;
        }
        return Rune.TryCreate(codePoint, out rune);
    }

    private static bool AppendByte(Span<byte> destination, ref int written, byte value)
    {
        if (written >= destination.Length)
        {
            return false;
        }
        destination[written++] = value;
        return true;
    }

    private static bool IsWhitespace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';

    private static bool IsAllWhitespace(ReadOnlySpan<byte> data)
    {
        foreach (var b in data)
        {
            if (!IsWhitespace(b))
            {
                return false;
            }
        }
        return true;
    }

    private static ReadOnlySpan<byte> TrimWhitespace(ReadOnlySpan<byte> data)
    {
        var start = 0;
        while (start < data.Length && IsWhitespace(data[start])) start++;
        var end = data.Length;
        while (end > start && IsWhitespace(data[end - 1])) end--;
        return data[start..end];
    }

    private static bool IsNameStartChar(byte b)
        => b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or (byte)'_' or (byte)':' or >= 0x80;

    private static bool IsNameChar(byte b)
        => IsNameStartChar(b) || b is >= (byte)'0' and <= (byte)'9' or (byte)'-' or (byte)'.';
}
