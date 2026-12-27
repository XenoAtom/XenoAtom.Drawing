// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing;

public sealed partial class BitmapRenderer
{
    private sealed partial class BitmapView
    {
        private static void Copy(SurfacePixels previous, WritableBitmap bitmap, Rect32 missing)
        {
            using var reader = ((WritableBitmap)previous.Image).LockRead();
            bitmap.Write(missing, reader.Pixels[Offset(bitmap, missing)..], bitmap.Stride);
        }

        private static int Offset(WritableBitmap bitmap, Rect32 area) => area.Top * bitmap.Stride + area.Left * bitmap.Format.BytesPerPixel;

        protected override void Write(SurfacePixels previous, SurfacePixels target, Rect32 area, ReadOnlySpan<byte> pixels, int stride, in SurfaceTransfer transfer)
        {
            var bitmap = (WritableBitmap)target.Image;
            if (previous != target && !target.Missing.IsEmpty && !area.Contains(target.Missing))
            {
                Copy(previous, bitmap, target.Missing);
            }
            using var writer = bitmap.LockWrite(area);
            transfer.Write(pixels, stride, writer.Target.Pixels[Offset(bitmap, area)..], bitmap.Stride);
        }

        protected override SurfaceReadBuffer CreateRead() => new BitmapRead();

        private sealed class BitmapRead : SurfaceReadBuffer
        {
            private byte[] _pixels = [];

            protected override bool Completed => true;

            protected override void Begin(SurfacePixels source, Rect32 area)
            {
                var bitmap = (WritableBitmap)source.Image;
                var row = area.Width * bitmap.Format.BytesPerPixel;
                var count = area.Height * row;
                if (_pixels.Length < count)
                {
                    _pixels = GC.AllocateUninitializedArray<byte>(count);
                }
                using var reader = bitmap.LockRead();
                BitmapMemory.CopyRows(reader.Pixels[Offset(bitmap, area)..], bitmap.Stride, _pixels, row, row, area.Height);
            }

            protected override void Copy(in SurfaceTransfer transfer, Span<byte> pixels, int stride)
                => transfer.Read(_pixels, transfer.StorageRowLength, pixels, stride);

            protected override void Release() => _pixels = [];
        }
    }
}
