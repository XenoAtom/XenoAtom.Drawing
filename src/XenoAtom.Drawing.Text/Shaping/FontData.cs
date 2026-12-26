// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.IO.MemoryMappedFiles;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Text.WebFonts;
using static XenoAtom.Interop.harfbuzz;

namespace XenoAtom.Drawing.Text.Shaping;

/// <summary>
/// Gives the bytes of a font to HarfBuzz, without a copy unless they have to be unpacked. They stay in place until HarfBuzz releases them.
/// </summary>
internal static unsafe class FontData
{
    /// <summary>Creates a blob for bytes that the caller does not change any more.</summary>
    /// <exception cref="InvalidDataException">The data cannot be unpacked, or is too large.</exception>
    public static hb_blob_t Create(ReadOnlyMemory<byte> data, FontLoadOptions options)
    {
        if (WebFont.IsPacked(data.Span))
        {
            data = WebFont.Unpack(data.Span, options.MaxUnpackedBytes);
        }

        var memory = new PinnedMemory(data);
        return Create((byte*)memory.Handle.Pointer, data.Length, memory);
    }

    /// <summary>Creates a blob for a file, which is mapped into the memory: only what is used is read.</summary>
    /// <exception cref="InvalidDataException">The file is empty, too large, or cannot be unpacked.</exception>
    public static hb_blob_t Create(string path, FontLoadOptions options)
    {
        var file = new MappedFile(path);
        var data = new ReadOnlySpan<byte>(file.Pointer, file.Length);
        if (!WebFont.IsPacked(data))
        {
            return Create(file.Pointer, file.Length, file);
        }

        using (file)
        {
            return Create(WebFont.Unpack(data, options.MaxUnpackedBytes), options);
        }
    }

    private static hb_blob_t Create(byte* data, int length, IDisposable owner)
    {
        GCHandle<IDisposable> handle = default;
        try
        {
            // Once called, HarfBuzz calls Release even when it cannot create the blob.
            handle = new(owner);
            return hb_blob_create(data, (uint)length, hb_memory_mode_t.HB_MEMORY_MODE_READONLY,
                (void*)GCHandle<IDisposable>.ToIntPtr(handle), new hb_destroy_func_t(&Release));
        }
        catch
        {
            // The call itself can fail, e.g. when the native library is missing.
            handle.Dispose();
            owner.Dispose();
            throw;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Release(void* state)
    {
        try
        {
            using var handle = GCHandle<IDisposable>.FromIntPtr((nint)state);
            handle.Target.Dispose();
        }
        catch
        {
            // The memory of the caller can come from a class of its own. No exception may go through native code.
        }
    }

    private sealed class PinnedMemory : IDisposable
    {
        // For an already pinned array the handle has only a pointer, not a reference to the array.
        private readonly ReadOnlyMemory<byte> _data;
        public MemoryHandle Handle;

        public PinnedMemory(ReadOnlyMemory<byte> data)
        {
            _data = data;
            Handle = _data.Pin();
        }

        public void Dispose() => Handle.Dispose();
    }

    private sealed class MappedFile : IDisposable
    {
        private readonly MemoryMappedViewAccessor _view;

        public MappedFile(string path)
        {
            // Without HarfBuzz, whose own function for files takes the name in the code page of the process on Windows.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, bufferSize: 0);
            Length = stream.Length switch
            {
                0 => throw new InvalidDataException($"The file '{path}' is empty."),
                > int.MaxValue => throw new InvalidDataException($"The file '{path}' has more than 2 GB, too many for a font."),
                var length => (int)length,
            };

            // The view stays when the file is closed.
            using var file = MemoryMappedFile.CreateFromFile(stream, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true);
            _view = file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            byte* pointer = null;
            _view.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
            Pointer = pointer + _view.PointerOffset;
        }

        public byte* Pointer { get; }

        public int Length { get; }

        public void Dispose()
        {
            _view.SafeMemoryMappedViewHandle.ReleasePointer();
            _view.Dispose();
        }
    }
}
