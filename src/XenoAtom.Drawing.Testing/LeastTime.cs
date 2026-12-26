// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Diagnostics;

namespace XenoAtom.Drawing.Testing;

/// <summary>Measures an action for a test that must find work that grows faster than its input.</summary>
public static class LeastTime
{
    /// <summary>
    /// Runs an action until it takes less than a limit, but not more than three times. Other tests use the same cores, so one run can take many times as long
    /// as another. An action that does too much is slow each time.
    /// </summary>
    /// <param name="limit">The limit in seconds.</param>
    /// <param name="action">The action, which must do the same each time.</param>
    /// <returns>The seconds of the fastest run.</returns>
    public static double Of(double limit, Action action)
    {
        var least = double.PositiveInfinity;
        for (var i = 0; i < 3 && !(least < limit); i++)
        {
            var start = Stopwatch.GetTimestamp();
            action();
            least = Math.Min(least, Stopwatch.GetElapsedTime(start).TotalSeconds);
        }
        return least;
    }
}
