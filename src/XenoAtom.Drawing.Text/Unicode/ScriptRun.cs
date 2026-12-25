// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>A part of a text with one script.</summary>
/// <param name="Start">The first UTF-16 unit.</param>
/// <param name="End">The unit after the last one.</param>
/// <param name="Script">The script. It is <see cref="UnicodeScript.Common"/> only if the whole text has no character of a script.</param>
internal readonly record struct ScriptRun(int Start, int End, UnicodeScript Script);
