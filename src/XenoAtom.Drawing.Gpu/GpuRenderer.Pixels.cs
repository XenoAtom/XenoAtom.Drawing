// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;
using XenoAtom.Drawing.Helpers;

namespace XenoAtom.Drawing.Gpu;

internal sealed partial class GpuRenderer
{
    private sealed partial class TextureSurface
    {
        protected override void Write(SurfacePixels previous, SurfacePixels target, Rect32 area, ReadOnlySpan<byte> pixels, int stride, in SurfaceTransfer transfer)
        {
            using var calls = GpuBackend.BeginCalls();
            using var bytes = new PooledBuffer<byte>(transfer.StorageRowLength * area.Height);
            transfer.Write(pixels, stride, bytes.Span, transfer.StorageRowLength);
            var next = ((SurfaceTexture)target).Target.Texture;
            if (previous != target && !target.Missing.IsEmpty && !area.Contains(target.Missing))
            {
                var commands = _store.Commands;
                try
                {
                    commands.Begin(CommandBufferBeginFlags.OneTime);
                    CopyRect(commands, ((SurfaceTexture)previous).Target.Texture, next, target.Missing);
                    commands.End();
                    _renderer._device.Submit(commands);
                }
                finally
                {
                    commands.Reset();
                }
            }

            // UpdateTexture copies the bytes before it returns. The next submission sees the change.
            _renderer._device.UpdateTexture<byte>(next, bytes.Span, (uint)area.Left, (uint)area.Top, 0, (uint)area.Width, (uint)area.Height, 1, 0, 0);
        }

        protected override SurfaceReadBuffer CreateRead() => new TextureRead(_store, _renderer._device);
    }

    internal sealed partial class SurfaceStore
    {
        private UnsafeList<Texture> _staging = new();

        public Texture CreateStaging(Size32 size, PixelFormat format)
        {
            var texture = device.CreateTexture(TextureDescription.Texture2D((uint)size.Width, (uint)size.Height, 1, 1, format, TextureUsage.Staging));
            try
            {
                lock (_lock)
                {
                    _staging.Add(texture);
                }
                return texture;
            }
            catch
            {
                texture.Dispose();
                throw;
            }
        }

        public void Release(Texture texture)
        {
            lock (_lock)
            {
                if (!texture.IsDisposed)
                {
                    _staging.RemoveAt(_staging.AsSpan().IndexOf(texture));
                    texture.Dispose();
                }
            }
        }
    }

    private sealed class TextureRead(SurfaceStore store, GraphicsDevice device) : SurfaceReadBuffer
    {
        private Texture? _staging;
        private SubmissionToken _submitted;

        protected override bool Completed
        {
            get
            {
                ObjectDisposedException.ThrowIf(_staging is { IsDisposed: true }, typeof(PublicRenderer));
                return _submitted.IsCompleted;
            }
        }

        // A wide strip and a tall one can each keep their texture without ever needing a large square.
        protected override bool Fits(Rect32 area) => _staging is null || _staging.Width >= area.Width && _staging.Height >= area.Height;

        protected override void Begin(SurfacePixels source, Rect32 area)
        {
            using var calls = GpuBackend.BeginCalls();
            var texture = ((SurfaceTexture)source).Target.Texture;
            _staging ??= store.CreateStaging(area.Size, texture.Format);
            var commands = store.Commands;
            try
            {
                commands.Begin(CommandBufferBeginFlags.OneTime);
                commands.CopyTexture(texture, (uint)area.Left, (uint)area.Top, 0, 0, 0,
                    _staging, 0, 0, 0, 0, 0, (uint)area.Width, (uint)area.Height, 1, 1);
                commands.End();
                _submitted = device.Submit(commands);
            }
            finally
            {
                commands.Reset();
            }
        }

        protected override void Copy(in SurfaceTransfer transfer, Span<byte> pixels, int stride)
        {
            var texture = _staging!;
            ObjectDisposedException.ThrowIf(texture.IsDisposed, typeof(PublicRenderer));
            _submitted.Wait();
            var mapped = device.Map<byte>(texture, MapMode.Read);
            try
            {
                transfer.Read(mapped.Span, checked((int)mapped.MappedResource.RowPitch), pixels, stride);
            }
            finally
            {
                device.Unmap(texture);
            }
        }

        protected override void Release()
        {
            if (_staging is { } texture)
            {
                _staging = null;
                store.Release(texture);
            }
        }
    }
}
