// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Helpers;

/// <summary>Arrays that get a new object only when a frame needs more than all frames before.</summary>
internal static class ObjectArray
{
    /// <summary>
    /// Makes an array longer by one object. An array that has all places first and gets its objects later would keep an empty place for good, if there is
    /// no memory for one of them. Here it stays as it was, and the next frame tries again.
    /// </summary>
    /// <param name="items">The array. It is replaced by another one.</param>
    /// <param name="item">The object for the new place at the end.</param>
    public static void Add<T>(ref T[] items, T item) where T : class
    {
        var result = new T[items.Length + 1];
        items.CopyTo(result, 0);
        result[^1] = item;
        items = result;
    }
}
