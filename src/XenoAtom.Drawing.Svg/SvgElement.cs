// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Svg;

/// <summary>
/// An element of the file. The tree does not change after it is read. A <c>use</c> or a link can read the same element very often, so what takes time here
/// counts as work: all that reads a long value or many elements pays for it, and cannot forget to.
/// </summary>
/// <param name="context">Where the work counts.</param>
/// <param name="name">The name without its prefix.</param>
/// <param name="isSvg">Whether it is an element of SVG. Others are only there because a selector can name them, and something of SVG can be in them.</param>
/// <param name="parent">The element around it, or <c>null</c> for the root.</param>
/// <param name="line">The line in the file, from 1.</param>
internal sealed class SvgElement(SvgContext context, string name, bool isSvg, SvgElement? parent, int line)
{
    /// <summary>How many letters a value can have, and how many attributes an element, before they count as work.</summary>
    private const int FreeLength = 64;

    private List<object>? _nodes;
    private string? _link;

    public string Name { get; } = name;

    public bool IsSvg { get; } = isSvg;

    public SvgElement? Parent { get; } = parent;

    public int Line { get; } = line;

    /// <summary>Gets the attributes: the ones without a prefix, <c>xlink:href</c> and those of <c>xml</c>. The others mean nothing for the picture.</summary>
    public (string Name, string Value)[] Attributes { get; init; } = [];

    /// <summary>Gets the elements and the strings in it. Only an element that can show a text, or that is a style sheet, has strings.</summary>
    public IReadOnlyList<object> Nodes => _nodes ?? (IReadOnlyList<object>)[];

    /// <summary>Gets the elements of SVG in it.</summary>
    public IEnumerable<SvgElement> Elements
    {
        get
        {
            foreach (var node in Nodes)
            {
                context.Spend(4);
                if (node is SvgElement { IsSvg: true } element)
                {
                    yield return element;
                }
            }
        }
    }

    /// <summary>Gets an attribute, or <c>null</c> if it is missing. A long one counts as the work to read it.</summary>
    public string? this[string name]
    {
        get
        {
            var value = Find(name);
            if (value is { Length: > FreeLength })
            {
                context.Spend(2 * value.Length);
            }
            return value;
        }
    }

    /// <summary>Gets to which element or file it links, or an empty text. The attribute without a prefix is the newer one, and counts first.</summary>
    /// <remarks>It can be a whole image, so only a link to an element counts as work.</remarks>
    public string Link
    {
        get
        {
            _link ??= (Find("href") ?? Find("xlink:href"))?.Trim([.. SvgText.Spaces]) ?? "";
            if (_link is ['#', ..] and { Length: > FreeLength })
            {
                context.Spend(_link.Length);
            }
            return _link;
        }
    }

    /// <summary>Gets or sets what the element says itself about its properties, if somebody has asked.</summary>
    public IReadOnlyDictionary<string, SvgStyle.Declared>? Values { get; set; }

    /// <summary>Gets or sets the path of the attribute <c>d</c> or <c>points</c>, if somebody has asked. A <c>use</c> can show it many times.</summary>
    public SvgShape? Shape { get; set; }

    /// <summary>Gets or sets the image to which it links, if somebody has asked, or <see cref="SvgImage.Missing"/>.</summary>
    public SvgImage? Image { get; set; }

    public void Add(object node) => (_nodes ??= []).Add(node);

    /// <summary>Gets an attribute without counting its length, for who only compares it, or reads it once for the whole file.</summary>
    public string? Find(string name)
    {
        if (Attributes.Length > FreeLength)
        {
            context.Spend(Attributes.Length / 4);
        }
        foreach (var attribute in Attributes)
        {
            if (attribute.Name == name)
            {
                return attribute.Value;
            }
        }
        return null;
    }
}
