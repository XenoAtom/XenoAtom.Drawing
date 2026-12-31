// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace XenoAtom.Drawing.Svg;

/// <summary>
/// Reads the part of XML that SVG files have: elements, attributes, texts, namespaces, and entities that are a text. It follows no link, and has a limit for all
/// that a short file can make long. It is much smaller in an application than the reader of .NET, which knows schemas, resolvers and more.
/// </summary>
/// <param name="text">The whole file.</param>
/// <param name="context">Where to say what is left out, and where the work counts.</param>
internal sealed class SvgXmlReader(string text, SvgContext context)
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const string LinkNamespace = "http://www.w3.org/1999/xlink";

    /// <summary>How deep elements can be in each other.</summary>
    private const int MaxDepth = 256;

    /// <summary>How deep entities can be in each other.</summary>
    private const int MaxEntityDepth = 8;

    /// <summary>The most characters that all entities of a file can become.</summary>
    private const int MaxEntityLength = 1 << 20;

    /// <summary>The most letters of a name. Names are compared very often.</summary>
    private const int MaxNameLength = 1024;

    /// <summary>What it costs to read an element and to keep it, before anybody draws it.</summary>
    private const int StepsOfElement = 32;

    /// <summary>The most prefixes that can be known at one place.</summary>
    private const int MaxPrefixCount = 256;

    // XML has no such characters, also not as a number. They show that a file is damaged, or is none of text
    private static readonly SearchValues<char> s_forbidden = SearchValues.Create(
        "\0\u0001\u0002\u0003\u0004\u0005\u0006\a\b\v\f\u000E\u000F\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F\uFFFE\uFFFF");

    private readonly Dictionary<string, string> _names = [];
    private readonly Dictionary<string, string?> _entities = []; // Without a value, it has elements

    // A default of SVG, so that a picture which was copied out of a page of HTML needs no namespace.
    private readonly List<(string Prefix, string Uri, int Depth)> _prefixes = [("", SvgNamespace, 0), ("xlink", LinkNamespace, 0), ("xml", "xml", 0)];
    private readonly List<(string Prefix, string Name, string Value)> _attributes = [];
    private readonly List<string> _openPrefixes = [];
    private readonly StringBuilder _builder = new();
    private int _position;
    private int _entityLength;
    private bool _hasOmittedEntity;
    private int _lineOfPosition = 1;
    private int _positionOfLine;

    /// <summary>Reads the root with all that is in it.</summary>
    /// <exception cref="InvalidDataException">The file breaks a rule of XML, or is over a limit.</exception>
    public SvgElement Read()
    {
        if (text.AsSpan().IndexOfAny(s_forbidden) is >= 0 and var forbidden)
        {
            throw Fail($"There is a character U+{(int)text[forbidden]:X4}, which no text has", forbidden);
        }
        SvgElement? root = null, current = null;
        var depth = 0;
        while (_position < text.Length)
        {
            var start = _position;
            var end = text.IndexOf('<', start);
            end = end < 0 ? text.Length : end;
            if (end > start)
            {
                AddText(current, text.AsSpan(start, end - start), start);
                _position = end;
                continue;
            }

            if (TrySkip("<!--"))
            {
                SkipTo("-->", "a comment");
            }
            else if (TrySkip("<?"))
            {
                var first = _position;
                SkipTo("?>", "an instruction");
                if (root is null)
                {
                    OmitStyleSheet(text.AsSpan(first..(_position - 2)), start);
                }
            }
            else if (TrySkip("<![CDATA["))
            {
                var first = _position;
                SkipTo("]]>", "a CDATA section");
                if (current is null)
                {
                    throw Fail("There is a text outside of the root element", start);
                }
                if (HasText(current))
                {
                    current.Add(text[first..(_position - 3)]);
                }
            }
            else if (TrySkip("<!DOCTYPE"))
            {
                if (root is not null)
                {
                    throw Fail("The document type comes after the root element", start);
                }
                ReadDocumentType();
            }
            else if (TrySkip("</"))
            {
                var (prefix, name) = ReadName();
                SkipSpaces();
                if (current is null || !TrySkip(">") || GetKind(prefix, name, start) is var kind && (kind.Name != current.Name || prefix != _openPrefixes[^1]))
                {
                    throw Fail(current is null ? "An end tag has no start tag" : $"The element '{current.Name}' of line {current.Line} does not end here", start);
                }
                current = current.Parent;
                _openPrefixes.RemoveAt(_openPrefixes.Count - 1);
                RemovePrefixes(depth--);
            }
            else
            {
                _position++;
                if (root is not null && current is null)
                {
                    throw Fail("There is a second root element", start);
                }
                if (++depth > MaxDepth)
                {
                    throw Fail($"More than {MaxDepth} elements are in each other", start);
                }
                var element = ReadElement(current, depth, start, out var isEmpty, out var openPrefix);
                root ??= element;
                current?.Add(element);
                if (isEmpty)
                {
                    RemovePrefixes(depth--);
                }
                else
                {
                    current = element;
                    _openPrefixes.Add(openPrefix);
                }
            }
        }
        return current is not null ? throw Fail($"The element '{current.Name}' of line {current.Line} has no end", text.Length)
            : root ?? throw Fail("There is no element", text.Length);
    }

    private SvgElement ReadElement(SvgElement? parent, int depth, int start, out bool isEmpty, out string prefix)
    {
        (prefix, var name) = ReadName();
        _attributes.Clear();
        while (true)
        {
            var hasSpace = SkipSpaces();
            isEmpty = TrySkip("/>");
            if (isEmpty || TrySkip(">"))
            {
                break;
            }
            if (!hasSpace)
            {
                throw Fail("There is no space before an attribute", _position);
            }
            var (attributePrefix, attributeName) = ReadName();
            var place = _position;
            SkipSpaces();
            if (!TrySkip("="))
            {
                throw Fail($"The attribute '{attributeName}' has no value", place);
            }
            SkipSpaces();
            var value = Decode(ReadQuoted(), _position, isAttribute: true);
            if (attributePrefix == "xmlns" || (attributePrefix == "" && attributeName == "xmlns"))
            {
                if (_prefixes.Count >= MaxPrefixCount)
                {
                    throw Fail($"There are more than {MaxPrefixCount} namespaces", place);
                }
                if (attributeName != "xml")
                {
                    if (_prefixes.Exists(other => other.Depth == depth && other.Prefix == (attributePrefix == "" ? "" : attributeName)))
                    {
                        throw Fail($"The attribute '{(attributePrefix == "" ? "xmlns" : $"xmlns:{attributeName}")}' is there twice", place);
                    }
                    _prefixes.Add((attributePrefix == "" ? "" : attributeName, value, depth));
                }
                continue;
            }
            _attributes.Add((attributePrefix, attributeName, value));
        }

        // Only now all prefixes are known
        var attributes = new List<(string, string)>(_attributes.Count);
        var names = _attributes.Count > 16 ? new HashSet<string>() : null;
        foreach (var (attributePrefix, attributeName, value) in _attributes)
        {
            var fullName = attributePrefix == "" ? attributeName : GetNamespace(attributePrefix) switch
            {
                LinkNamespace => attributeName == "href" ? "xlink:href" : null,
                "xml" => attributeName == "space" ? "xml:space" : null,
                _ => null,
            };
            if (fullName is not null)
            {
                if (names is null ? attributes.Exists(other => other.Item1 == fullName) : !names.Add(fullName))
                {
                    throw Fail($"The attribute '{fullName}' is there twice", start);
                }
                attributes.Add((fullName, value));
            }
        }
        var kind = GetKind(prefix, name, start);
        context.Spend(StepsOfElement + 8 * attributes.Count);
        return new(context, kind.Name, kind.IsSvg, parent, GetLine(start)) { Attributes = [.. attributes] };
    }

    private (string Name, bool IsSvg) GetKind(string prefix, string name, int start)
        => (name, (GetNamespace(prefix) ?? throw Fail($"The prefix '{prefix}' has no namespace", start)) == SvgNamespace);

    private string? GetNamespace(string prefix)
    {
        for (var i = _prefixes.Count - 1; i >= 0; i--)
        {
            if (_prefixes[i].Prefix == prefix)
            {
                return _prefixes[i].Uri;
            }
        }
        return null;
    }

    private void RemovePrefixes(int depth)
    {
        while (_prefixes[^1].Depth == depth)
        {
            _prefixes.RemoveAt(_prefixes.Count - 1);
        }
    }

    private void AddText(SvgElement? parent, ReadOnlySpan<char> part, int start)
    {
        if (parent is null)
        {
            if (!part.Trim(" \t\r\n\uFEFF").IsEmpty)
            {
                throw Fail("There is a text outside of the root element", start);
            }
        }
        else if (HasText(parent))
        {
            parent.Add(Decode(part, start, isAttribute: false));
        }
        else if (part.Contains('&'))
        {
            Decode(part, start, isAttribute: false); // An entity can have elements, and that has to be said
        }
    }

    private static bool HasText(SvgElement element) => element is { IsSvg: true, Name: "text" or "tspan" or "a" or "style" };

    private (string Prefix, string Name) ReadName()
    {
        var start = _position;
        var rest = text.AsSpan(start);
        var length = rest.IndexOfAny(" \t\r\n/>=<\"'&");
        length = length < 0 ? rest.Length : length;
        var name = rest[..length];
        if (name.IsEmpty || char.IsAsciiDigit(name[0]) || name[0] is '-' or '.' or ':')
        {
            throw Fail("There is no name", start);
        }
        if (length > MaxNameLength)
        {
            throw Fail($"A name has more than {MaxNameLength} letters", start);
        }
        _position += length;
        var colon = name.IndexOf(':');
        if (colon >= 0 && (colon == length - 1 || name[(colon + 1)..].Contains(':')))
        {
            throw Fail($"The name '{name}' has a colon at a wrong place", start);
        }
        return colon < 0 ? ("", GetShared(name)) : (GetShared(name[..colon]), GetShared(name[(colon + 1)..]));
    }

    // A file has few names, and each of them many times.
    private string GetShared(ReadOnlySpan<char> name)
    {
        var lookup = _names.GetAlternateLookup<ReadOnlySpan<char>>();
        if (!lookup.TryGetValue(name, out var shared))
        {
            shared = name.ToString();
            _names.Add(shared, shared);
        }
        return shared;
    }

    private ReadOnlySpan<char> ReadQuoted()
    {
        var start = _position;
        if (start >= text.Length || text[start] is not ('"' or '\''))
        {
            throw Fail("There is no quote before a value", start);
        }
        var end = text.IndexOf(text[start], start + 1);
        if (end < 0)
        {
            throw Fail("There is no quote after a value", start);
        }
        _position = end + 1;
        return text.AsSpan(start + 1, end - start - 1);
    }

    /// <summary>Replaces the entities, the ends of lines, and in an attribute all kinds of spaces.</summary>
    private string Decode(ReadOnlySpan<char> part, int place, bool isAttribute)
    {
        if (isAttribute && part.Contains('<'))
        {
            throw Fail("There is a '<' in a value", place);
        }
        if (part.IndexOfAny("&\r") < 0 && !(isAttribute && part.IndexOfAny("\t\n") >= 0))
        {
            return part.ToString();
        }
        _builder.Clear();
        Append(part, place, isAttribute, 0);
        return _builder.ToString();
    }

    private void Append(ReadOnlySpan<char> part, int place, bool isAttribute, int depth)
    {
        while (!part.IsEmpty)
        {
            var next = isAttribute ? part.IndexOfAny("&\r\t\n") : part.IndexOfAny("&\r");
            if (next < 0)
            {
                _builder.Append(part);
                return;
            }
            _builder.Append(part[..next]);
            if (part[next] != '&')
            {
                if (part[next] != '\r' || next + 1 == part.Length || part[next + 1] != '\n')
                {
                    _builder.Append(isAttribute ? ' ' : '\n');
                }
                part = part[(next + 1)..];
                continue;
            }

            part = part[(next + 1)..];
            var end = part.IndexOf(';');
            if (end <= 0)
            {
                throw Fail("A '&' starts no entity", place);
            }
            var name = part[..end];
            part = part[(end + 1)..];
            if (name[0] == '#')
            {
                AppendCharacter(name[1..], place);
                continue;
            }
            char? character = name switch { "amp" => '&', "lt" => '<', "gt" => '>', "quot" => '"', "apos" => '\'', _ => null };
            if (character is { } known)
            {
                _builder.Append(known);
                continue;
            }
            if (!_entities.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var value))
            {
                throw Fail($"The entity '{name}' is not in the file", place);
            }
            if (value is null)
            {
                if (!_hasOmittedEntity) // To count the lines takes time
                {
                    _hasOmittedEntity = true;
                    context.Omit("an entity with elements", GetLine(place));
                }
                continue;
            }
            _entityLength += value.Length;
            if (_entityLength > MaxEntityLength || depth == MaxEntityDepth)
            {
                throw Fail("The entities become too long, or are too deep in each other", place);
            }
            Append(value, place, isAttribute, depth + 1);
        }
    }

    private void AppendCharacter(ReadOnlySpan<char> number, int place)
    {
        var isHexadecimal = number is ['x', ..];
        if (!int.TryParse(isHexadecimal ? number[1..] : number, isHexadecimal ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || !Rune.TryCreate(value, out var rune) || (rune.IsBmp && s_forbidden.Contains((char)value)))
        {
            throw Fail($"There is no character '&#{number};'", place);
        }
        _builder.Append(rune);
    }

    // The link to a DTD is ignored, as in browsers. Only the entities count that stand in the file.
    private void ReadDocumentType()
    {
        while (_position < text.Length)
        {
            switch (text[_position])
            {
                case '"' or '\'':
                    ReadQuoted();
                    break;
                case '[':
                    _position++;
                    ReadDeclarations();
                    break;
                case '>':
                    _position++;
                    return;
                default:
                    _position++;
                    break;
            }
        }
        throw Fail("The document type has no end", text.Length);
    }

    private void ReadDeclarations()
    {
        while (_position < text.Length)
        {
            if (TrySkip("<!--"))
            {
                SkipTo("-->", "a comment");
            }
            else if (TrySkip("<?"))
            {
                SkipTo("?>", "an instruction");
            }
            else if (TrySkip("<!ENTITY"))
            {
                SkipSpaces();
                if (!TrySkip("%"))
                {
                    var (prefix, name) = ReadName();
                    SkipSpaces();
                    if (prefix == "" && _position < text.Length && text[_position] is '"' or '\'')
                    {
                        var value = ReadQuoted();
                        _entities.TryAdd(name, value.Contains('<') ? null : value.ToString()); // The first one counts
                    }
                }
                SkipDeclaration();
            }
            else if (TrySkip("<"))
            {
                SkipDeclaration();
            }
            else if (text[_position++] == ']')
            {
                return;
            }
        }
        throw Fail("The document type has no end", text.Length);
    }

    private void SkipDeclaration()
    {
        while (_position < text.Length && text[_position] != '>')
        {
            if (text[_position] is '"' or '\'')
            {
                ReadQuoted();
            }
            else
            {
                _position++;
            }
        }
        _position++;
    }

    private bool TrySkip(string token)
    {
        if (string.CompareOrdinal(text, _position, token, 0, token.Length) != 0)
        {
            return false;
        }
        _position += token.Length;
        return true;
    }

    // The reader never opens another file
    private void OmitStyleSheet(ReadOnlySpan<char> instruction, int start)
    {
        const string name = "xml-stylesheet";
        if (!instruction.StartsWith(name, StringComparison.Ordinal) || instruction.Length == name.Length || !SvgText.Spaces.Contains(instruction[name.Length]))
        {
            return;
        }
        var type = GetValue(instruction, "type");
        var media = GetValue(instruction, "media");
        if (type is "" or "text/css" && (media.IsEmpty || media.Contains("screen", StringComparison.OrdinalIgnoreCase) || media.Contains("all", StringComparison.OrdinalIgnoreCase) || media.Contains('(')))
        {
            context.Omit("a style sheet in another file", GetLine(start));
        }

        static ReadOnlySpan<char> GetValue(ReadOnlySpan<char> instruction, string name)
        {
            var start = instruction.IndexOf(name, StringComparison.Ordinal);
            var rest = start < 0 ? default : instruction[(start + name.Length)..].TrimStart(SvgText.Spaces);
            return rest is ['=', ..] && rest[1..].TrimStart(SvgText.Spaces) is ['"' or '\'', ..] value && value[1..].IndexOf(value[0]) is >= 0 and var end ? value.Slice(1, end) : default;
        }
    }

    private void SkipTo(string token, string what)
    {
        var end = text.IndexOf(token, _position, StringComparison.Ordinal);
        if (end < 0)
        {
            throw Fail($"There is no end of {what}", _position);
        }
        _position = end + token.Length;
    }

    private bool SkipSpaces()
    {
        var start = _position;
        while (_position < text.Length && text[_position] is ' ' or '\t' or '\r' or '\n')
        {
            _position++;
        }
        return _position > start;
    }

    // The places only go forward, except in a message.
    private int GetLine(int position)
    {
        if (position < _positionOfLine)
        {
            return 1 + CountLines(text.AsSpan(0, position));
        }
        _lineOfPosition += CountLines(text.AsSpan(_positionOfLine, position - _positionOfLine));
        _positionOfLine = position;
        return _lineOfPosition;
    }

    // Old files of a Mac end a line with only a \r.
    private static int CountLines(ReadOnlySpan<char> part) => part.Count('\n') + (part.Contains('\r') ? part.Count('\r') - part.Count("\r\n") : 0);

    private InvalidDataException Fail(string message, int position) => new($"The SVG file is damaged in line {GetLine(Math.Min(position, text.Length))}: {message}.");
}
