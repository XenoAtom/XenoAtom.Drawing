// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Helpers;

/// <summary>Clears fields of objects with many fields.</summary>
internal static class FieldHelper
{
    /// <summary>Sets a field to its default, where an assignment can damage the memory of the process.</summary>
    /// <remarks>
    /// <para>
    /// The JIT of .NET 11 for ARM64, also in NativeAOT, has a fault: https://github.com/dotnet/runtime/issues/134067. To clear a struct far from the start of
    /// an object, it first calculates the address, and does not tell the garbage collector. If a collection moves the object just then, the zeros go to its
    /// old place, where another object can be. Here the address is an argument, which the collector knows, and the struct begins at it. So this must stay a
    /// call.
    /// </para>
    /// <para>
    /// A test reads the machine code of all methods and names each field that needs this. An assignment is right again when no runtime with the fault is
    /// supported: it is repaired in .NET 12, and https://github.com/dotnet/runtime/pull/139630 is for .NET 11.
    /// </para>
    /// </remarks>
    /// <param name="field">The field.</param>
    /// <typeparam name="T">The type of the field.</typeparam>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Clear<T>(ref T field) => field = default!;
}
