// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;

namespace XenoAtom.Drawing.Svg;

/// <summary>Puts the values of variables where a value of CSS has <c>var(--name)</c>.</summary>
internal static class SvgVariables
{
    private const string Function = "var(";

    /// <summary>How long a value can become. Each variable can have the one before it twice.</summary>
    private const int MaxLength = 1 << 16;

    private const int MaxDepth = 64;

    public static bool IsIn(string text) => text.Contains(Function, StringComparison.OrdinalIgnoreCase);

    /// <summary>Replaces all variables, or gives <c>null</c> if one of them has no value.</summary>
    /// <param name="text">The value.</param>
    /// <param name="style">The style of the element that says it.</param>
    /// <param name="open">The variable whose value it is, with those that ask for it.</param>
    public static string? Replace(ReadOnlySpan<char> text, SvgStyle style, Open? open)
    {
        if (open is { Depth: > MaxDepth } || IsCircle(open))
        {
            return null;
        }
        var builder = new StringBuilder();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is '"' or '\'')
            {
                i += SvgText.GetQuotedLength(text[i..]) - 1;
                continue;
            }
            if (!text[i..].StartsWith(Function, StringComparison.OrdinalIgnoreCase) || (i > 0 && (char.IsAsciiLetterOrDigit(text[i - 1]) || text[i - 1] is '-' or '_' or '\\' or >= '\u0080')))
            {
                continue;
            }
            style.Spend(16);
            builder.Append(text[start..i]);
            var rest = text[(i + Function.Length)..];
            var end = SvgText.IndexOfOutside(rest, ')');
            if (end < 0)
            {
                return null;
            }
            start = text.Length - rest.Length + end + 1;
            i = start - 1;

            var values = rest[..end];
            var comma = SvgText.IndexOfOutside(values, ',');
            var name = (comma < 0 ? values : values[..comma]).Trim(SvgText.Spaces).ToString();
            if (!SvgStyle.IsVariable(name))
            {
                return null;
            }
            var value = style.FindVariable(name, open);
            if (open is { IsCircle: true })
            {
                return null; // Also the value after the comma does not help
            }
            value ??= comma < 0 ? null : Replace(values[(comma + 1)..], style, open);
            if (value is null || builder.Length + value.Length > MaxLength)
            {
                return null;
            }
            builder.Append(value);
        }
        style.Spend(builder.Length);
        return builder.Append(text[start..]).ToString();
    }

    // Each variable of the circle has no value
    private static bool IsCircle(Open? open)
    {
        for (var around = open?.Outside; around is not null; around = around.Outside)
        {
            if (around.Style != open!.Style || around.Name != open.Name)
            {
                continue;
            }
            for (var part = open; part != around; part = part.Outside!)
            {
                part.IsCircle = true;
            }
            around.IsCircle = true;
            return true;
        }
        return false;
    }

    /// <summary>A variable whose value is being read.</summary>
    /// <param name="style">The style of the element that says it.</param>
    /// <param name="name">Its name.</param>
    /// <param name="outside">The one that asks for it.</param>
    public sealed class Open(SvgStyle style, string name, Open? outside)
    {
        public SvgStyle Style => style;

        public string Name => name;

        public Open? Outside => outside;

        public int Depth { get; } = outside is null ? 1 : outside.Depth + 1;

        /// <summary>Gets or sets whether its value needs itself.</summary>
        public bool IsCircle { get; set; }
    }
}
