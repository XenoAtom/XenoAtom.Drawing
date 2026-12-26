// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Text.Unicode;

/// <summary>Cuts a text where its script changes, as UAX #24 advises in its section 5.</summary>
/// <remarks>
/// <para>A cluster has one script. Characters without a script, such as spaces and digits, join the run before them, or the first one at the start of
/// the text. A character that several scripts use (<c>Script_Extensions</c>) stays in the run as long as one script fits all.</para>
/// <para>A bracket that closes has the script of the one that opened: in "gamma (γ) is", both are Latin.</para>
/// </remarks>
internal static class ScriptItemizer
{
    // Deeper brackets are characters without a script.
    private const int MaxBrackets = 32;

    /// <summary>Adds the runs of a text to a list.</summary>
    /// <param name="text">The text.</param>
    /// <param name="properties">Its properties.</param>
    /// <param name="boundaries">Its clusters.</param>
    /// <param name="runs">The list. It is cleared first.</param>
    public static void Find(ReadOnlySpan<char> text, ReadOnlySpan<CharacterProperties> properties, ReadOnlySpan<TextBoundaries> boundaries, ref UnsafeList<ScriptRun> runs)
    {
        runs.Clear();
        if (text.IsEmpty)
        {
            return;
        }

        Span<(char Closing, int Run)> brackets = stackalloc (char, int)[MaxBrackets];
        var bracketCount = 0;

        // The run that is not finished: its scripts, and the one that a character of it has as its own.
        var runStart = 0;
        var runScripts = default(ScriptSet);
        var ownScript = UnicodeScript.Common;
        var onlyScript = UnicodeScript.Common; // When the run can only have this one, most characters need no work.

        int end;
        for (var start = 0; start < text.Length; start = end)
        {
            end = start + 1;
            while ((boundaries[end] & TextBoundaries.Cluster) == 0)
            {
                end++;
            }

            var first = properties[start];
            if (first.Script == onlyScript && first.Script > UnicodeScript.Unknown && first.ScriptExtensions == 0)
            {
                continue;
            }
            if (first.Script <= UnicodeScript.Unknown && first.ScriptExtensions == 0 && first.BracketOffset == 0 && end == start + 1)
            {
                continue; // Such as a space: it joins any run.
            }

            var (scripts, clusterScript) = GetScripts(properties[start..end]);
            if (first.BracketOffset != 0)
            {
                var closing = UnicodeData.GetClosingBracket(text[start], first);
                if (first.IsOpeningBracket)
                {
                    if (bracketCount < MaxBrackets)
                    {
                        brackets[bracketCount++] = (closing, runs.Count);
                    }
                }
                else
                {
                    var opening = bracketCount - 1;
                    while (opening >= 0 && brackets[opening].Closing != closing)
                    {
                        opening--;
                    }
                    if (opening >= 0)
                    {
                        bracketCount = opening;
                        if (brackets[opening].Run < runs.Count)
                        {
                            clusterScript = runs[brackets[opening].Run].Script;
                            scripts = new ScriptSet(clusterScript);
                        }
                    }
                }
            }

            if (scripts.IsEmpty)
            {
                continue;
            }

            var common = runScripts.IsEmpty ? scripts : runScripts.Intersect(scripts);
            if (common.IsEmpty)
            {
                runs.Add(new ScriptRun(runStart, start, GetScript(runScripts, ownScript, runs.AsSpan())));
                runStart = start;
                common = scripts;
            }
            runScripts = common;
            if (clusterScript > UnicodeScript.Unknown && !runScripts.Contains(ownScript))
            {
                ownScript = clusterScript;
            }
            onlyScript = first.ScriptExtensions == 0 && runScripts.Contains(first.Script) ? first.Script : UnicodeScript.Common;
        }
        runs.Add(new ScriptRun(runStart, text.Length, runScripts.IsEmpty ? UnicodeScript.Common : GetScript(runScripts, ownScript, runs.AsSpan())));
    }

    // The scripts of a cluster are those of its first character with a script, or else those of its first character that names some.
    private static (ScriptSet Scripts, UnicodeScript Script) GetScripts(ReadOnlySpan<CharacterProperties> cluster)
    {
        var extensions = 0;
        foreach (var properties in cluster)
        {
            if (properties.IsTrailingUnit)
            {
                continue;
            }
            if (properties.Script > UnicodeScript.Unknown)
            {
                var scripts = properties.ScriptExtensions == 0
                    ? new ScriptSet(properties.Script)
                    : new ScriptSet(UnicodeData.GetScriptExtensions(properties.ScriptExtensions));
                return (scripts, properties.Script);
            }
            if (extensions == 0)
            {
                extensions = properties.ScriptExtensions;
            }
        }
        return (new ScriptSet(UnicodeData.GetScriptExtensions(extensions)), UnicodeScript.Common);
    }

    private static UnicodeScript GetScript(ScriptSet scripts, UnicodeScript ownScript, ReadOnlySpan<ScriptRun> runs) =>
        scripts.Contains(ownScript) ? ownScript
        : !runs.IsEmpty && scripts.Contains(runs[^1].Script) ? runs[^1].Script
        : scripts.First();
}
