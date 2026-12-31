// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using XenoAtom.Collections;

namespace XenoAtom.Drawing.Gpu;

internal sealed partial class GpuRenderer
{
    private SurfaceStore? _surfaces;

    /// <summary>See the member with this name of the public renderer.</summary>
    public DrawingSurface CreateSurface(Size32 size) => CreateSurface(size, default);

    /// <summary>See the member with this name of the public renderer.</summary>
    public DrawingSurface CreateSurface(Size32 size, in SurfaceOptions options)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, typeof(PublicRenderer));
        return new(new TextureSurface(this, size, options));
    }

    private sealed partial class TextureSurface : SurfaceView
    {
        private readonly GpuRenderer _renderer;
        private readonly SurfaceStore _store;

        public TextureSurface(GpuRenderer renderer, Size32 size, in SurfaceOptions options) : base(size, options)
        {
            var limit = renderer._device.Adapter.Limits.MaxRenderTargetSize;
            if (size.Width > limit || size.Height > limit)
            {
                throw new ArgumentOutOfRangeException(nameof(size), size, $"This device can draw into at most {limit} pixels in each direction.");
            }
            using var calls = GpuBackend.BeginCalls();
            _renderer = renderer;
            _store = renderer._surfaces ??= renderer._objects.Add(new SurfaceStore(renderer._device));
            var pixels = CreatePixels();
            var commands = _store.Commands;
            try
            {
                commands.Begin(CommandBufferBeginFlags.OneTime);
                commands.SetFramebuffer(pixels.Target.Framebuffer);
                commands.ClearColorTarget(0, IsOpaque ? RgbaFloat.Black : default);
                commands.End();
                renderer._device.Submit(commands);
                Current = pixels;
            }
            catch
            {
                pixels.EndRead();
                throw;
            }
            finally
            {
                commands.Reset();
            }
        }

        protected override SurfaceTexture CreatePixels() => _store.Create(Size, Options);

        protected override RenderResult Render(SurfacePixels previous, SurfacePixels target, in PictureContent content)
        {
            using var calls = GpuBackend.BeginCalls();
            var next = ((SurfaceTexture)target).Target;
            var commands = _store.Commands;
            try
            {
                commands.Begin(CommandBufferBeginFlags.OneTime);
                if (previous != target && !target.Missing.IsEmpty)
                {
                    var all = new Rect32(Point32.Zero, Size);
                    if (PictureBackground.Clears(content, all))
                    {
                        // On an opaque surface the erase leaves alpha alone. Give it one even on a new texture.
                        commands.SetFramebuffer(next.Framebuffer);
                        commands.ClearColorTarget(0, IsOpaque ? RgbaFloat.Black : default);
                    }
                    else if (PictureBackground.Find(content, Matrix3x2F64.Identity, all) is null)
                    {
                        CopyRect(commands, ((SurfaceTexture)previous).Target.Texture, next.Texture, target.Missing);
                    }
                }
                var result = _renderer.Render(commands, next.Framebuffer, content, RenderOptions, slots: null, surface: Options);
                if (result.IsComplete)
                {
                    commands.End();
                    _renderer._device.Submit(commands);
                }
                return result;
            }
            finally
            {
                commands.Reset(); // An incomplete recording never reaches the queue.
            }
        }
    }

    // A snapshot can outlive its surface. Even if nobody disposes it, the renderer still owns its texture.
    internal sealed partial class SurfaceStore(GraphicsDevice device) : IDisposable
    {
        private readonly Lock _lock = new();
        private UnsafeList<WorkingTarget> _targets = new();

        public CommandBuffer Commands { get; } = device.CreateCommandBuffer();

        public SurfaceTexture Create(Size32 size, SurfaceOptions options)
        {
            var encoded = options.BlendSpace.IsEncoded();
            var format = options.IsFloat16 ? PixelFormat.R16_G16_B16_A16_Float
                : encoded ? PixelFormat.R8_G8_B8_A8_UNorm : PixelFormat.R8_G8_B8_A8_UNorm_SRgb;
            var target = new WorkingTarget(device, (uint)size.Width, (uint)size.Height, format, hasDepth: false);
            try
            {
                // Even with full alpha, a UNorm texture needs the sampler to decode the numbers of sRGB.
                var alpha = encoded ? BitmapAlpha.PremultipliedEncoded : BitmapAlpha.PremultipliedLinear;
                var pixels = new SurfaceTexture(this, target, options.IsOpaque, alpha, SurfaceView.GetImageColors(options), new());
                lock (_lock)
                {
                    _targets.Add(target);
                }
                return pixels;
            }
            catch
            {
                target.Dispose();
                throw;
            }
        }

        public void Release(WorkingTarget target)
        {
            lock (_lock)
            {
                if (!target.Texture.IsDisposed)
                {
                    _targets.RemoveAt(_targets.AsSpan().IndexOf(target));
                    target.Dispose();
                }
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                Commands.Dispose();
                foreach (var target in _targets.AsSpan())
                {
                    target.Dispose();
                }
                _targets.Clear();
                foreach (var staging in _staging.AsSpan())
                {
                    staging.Dispose();
                }
                _staging.Clear();
            }
        }
    }

    internal sealed class SurfaceTexture(SurfaceStore store, WorkingTarget target, bool isOpaque, BitmapAlpha alpha, ImageColors colors, SurfaceReaders readers)
        : SurfacePixels(new TextureImage(target.Texture, alpha) { SurfaceReaders = readers, SurfaceColors = colors })
    {
        public WorkingTarget Target { get; } = target;
        internal override bool IsOpaque => isOpaque;
        public override bool CanWrite => base.CanWrite && !readers.HasAny();
        public override void CheckAlive() => ObjectDisposedException.ThrowIf(Target.Texture.IsDisposed, typeof(PublicRenderer));
        protected override void Release() => store.Release(Target);
    }
}

// A command buffer can be submitted late or more than once. Two renderers on a device can draw the same snapshot at once.
// The image cache keeps this list without keeping the surface itself.
internal sealed class SurfaceReaders
{
    private readonly Lock _lock = new();
    private ReaderList _readers = new();

    public bool HasAny()
    {
        lock (_lock)
        {
            return _readers.HasAny();
        }
    }

    public void Add(RecordingToken recording)
    {
        lock (_lock)
        {
            _readers.Add(recording);
        }
    }
}
