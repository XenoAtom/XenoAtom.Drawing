using System.Runtime.InteropServices;
using XenoAtom.Drawing;
using XenoAtom.Drawing.Vulkan;

namespace Gallery.Pages;

/// <summary>One picture with three photos that arrive in parts, a video and an animation in several places.</summary>
internal sealed class LiveImagesPage : Page
{
    private const double FramesPerSecond = 24;

    private static readonly RectF64 s_videoPlace = RectF64.FromSize(365, 95, 384, 216);

    private readonly Photo[] _photos = [new(SampleImages.Balloons, 0, 0.5), new(SampleImages.Beach, 0, 1), new(SampleImages.City, 0.1, 2.6)];
    private readonly RoadVideo _road = new();
    private readonly VideoImage _video;
    private readonly ImageSlot _videoSlot = new(RoadVideo.Size);
    private readonly WritableBitmap[] _frames = SampleImages.LoadFrames("day.gif");
    private readonly ImageSlot _day;
    private readonly GeometryPath _play = GeometryPath.Parse("M0-6L10 0L0 6Z");
    private readonly Picture _picture;
    private int _lastFrame = -1;

    public LiveImagesPage()
    {
        // Without a GPU the Gallery saves just one frame. Convert that frame to a bitmap.
        _video = new VideoImage(RoadVideo.Size, RoadVideo.Format) { Fallback = _road.Convert((int)(PageDrawer.Seconds * FramesPerSecond)) };
        _day = new ImageSlot(_frames[0].Size);
        _picture = Record();
        _videoSlot.SetContent(_video);
    }

    public override bool IsAnimated => true;

    public override void Dispose()
    {
        foreach (var photo in _photos)
        {
            photo.Dispose();
        }
    }

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        foreach (var photo in _photos)
        {
            photo.Load(seconds);
        }
        var position = seconds * FramesPerSecond % RoadVideo.FrameCount;
        var frame = (int)position;
        if (frame != _lastFrame)
        {
            _video.SetPlanes(_road.GetPlanes(frame));
            _lastFrame = frame;
        }
        // Each frame of day.gif lasts half a second.
        _day.SetContent(_frames[(int)(seconds * 2) % _frames.Length]);

        recorder.Draw(_picture);
        for (var i = 0; i < _photos.Length; i++)
        {
            var bar = RectF64.FromSize(214, 184 + i * 116, 92, 5);
            recorder.FillRoundedRect(new RoundedRectF64(bar, 2.5), Palette.Line);
            recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(bar.Left, bar.Top, Math.Max(bar.Width * _photos[i].Share, 5), bar.Height), 2.5), _photos[i].Share == 1 ? Palette.Teal : Palette.Indigo);
        }

        // The playhead moves with the clock, even between two frames of the video.
        var (left, right, y) = (s_videoPlace.Left + 34, s_videoPlace.Right - 16, s_videoPlace.Bottom - 17);
        var x = double.Lerp(left, right, position / RoadVideo.FrameCount);
        recorder.StrokeLine(new(left, y), new(right, y), new Stroke(3) { Cap = LineCap.Round }, Colors.White.WithAlpha(0.4));
        recorder.StrokeLine(new(left, y), new(x, y), new Stroke(3) { Cap = LineCap.Round }, Colors.White);
        recorder.FillEllipse(GetCircle(new(x, y), 5), Colors.White);
    }

    private Picture Record()
    {
        var recorder = new PictureRecorder();
        DrawCard(recorder, new RectF64(32, 84, 330, 470));
        DrawCard(recorder, new RectF64(346, 84, 768, 340));
        DrawCard(recorder, new RectF64(346, 354, 768, 470));
        recorder.Draw(Captions.Create("Images that arrive and change", "Record the picture once. Each `ImageSlot` keeps its place as new pixels arrive.",
            ("JPEG rows replace the blurry preview", 181, 446), ("A `VideoImage` plays in its slot at 24 frames per second", 557, 316),
            ("One animated GIF plays in three places", 557, 446)));

        for (var i = 0; i < _photos.Length; i++)
        {
            // Until the rows of the file are there, the tiny copy fills the place
            var place = RectF64.FromSize(44, 96 + i * 116, 156, 104);
            using (recorder.Clip(new RoundedRectF64(place, 8)))
            {
                recorder.DrawImage(_photos[i].TinyCopy, place, new ImageOptions { Filter = ImageFilter.Cubic });
                recorder.DrawImage(_photos[i].Slot, place, new ImageOptions { Filter = ImageFilter.LinearMipmap });
            }
            recorder.FillEllipse(GetCircle(new(225, place.Top + 14), 11), Color.Lerp(Palette.Line, Palette.Sky, 0.3));
            ReadOnlySpan<double> lines = [62, 104, 104, 78];
            for (var line = 0; line < lines.Length; line++)
            {
                recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(line == 0 ? 243 : 214, place.Top + 10 + line * 16 + (line > 0 ? 6 : 0), lines[line], 8), 4), Palette.Line);
            }
        }

        using (recorder.Clip(new RoundedRectF64(s_videoPlace, 8)))
        {
            recorder.DrawImage(_videoSlot, s_videoPlace);
            recorder.FillRect(s_videoPlace, new LinearGradient(new(0, s_videoPlace.Bottom - 60), new(0, s_videoPlace.Bottom), Colors.Black.WithAlpha(0), Colors.Black.WithAlpha(0.55)));
        }
        recorder.Fill(_play, Colors.White, Matrix3x2F64.CreateTranslation(s_videoPlace.Left + 14, s_videoPlace.Bottom - 17));

        // Each pixel of the animation becomes a square
        recorder.DrawImage(_day, RectF64.FromSize(366, 367, 110, 70), new ImageOptions { Filter = ImageFilter.Nearest });
        recorder.FillEllipse(GetCircle(new(527, 402), 35), new ImagePattern(_day) { Filter = ImageFilter.Nearest, Transform = Matrix3x2F64.CreateScale(2.5) * Matrix3x2F64.CreateTranslation(472, 367) });
        recorder.FillRect(RectF64.FromSize(573, 374, 176, 56), new ImagePattern(_day) { Filter = ImageFilter.Nearest, TileX = ImageTile.Repeat, TileY = ImageTile.Repeat, Transform = Matrix3x2F64.CreateTranslation(573, 374) });
        return recorder.Finish();
    }

    /// <summary>A photo whose file arrives in parts.</summary>
    private sealed class Photo(Bitmap image, double start, double length) : IDisposable
    {
        private readonly byte[] _file = image.Encode(new JpegEncodeOptions { Quality = 85 });
        private BitmapDecoder? _decoder;
        private WritableBitmap? _pixels;
        private int _count;

        /// <summary>Gets the place of the photo in the picture.</summary>
        public ImageSlot Slot { get; } = new(image.Size);

        /// <summary>Gets the preview that shows through the empty part of the slot.</summary>
        public Bitmap TinyCopy { get; } = CreateTinyCopy(image);

        /// <summary>Gets which part of the file is there.</summary>
        public double Share => (double)_count / _file.Length;

        public void Dispose() => CloseDecoder();

        private void CloseDecoder()
        {
            _decoder?.Dispose();
            _decoder = null;
        }

        public void Load(double seconds)
        {
            // Simulate the bytes that have arrived since the page opened.
            var count = (int)(_file.Length * Math.Clamp((seconds - start) / length, 0, 1));
            if (count < _count)
            {
                CloseDecoder();
                _count = 0;
                Slot.SetContent(null);
            }
            if (count == _count)
            {
                return;
            }
            _decoder ??= BitmapCodecs.Jpeg.CreateDecoder(new BitmapDecodeOptions { AllowIncomplete = true });
            var status = _decoder.Update(_file.AsSpan(_count..count), isFinalBlock: count == _file.Length);
            _count = count;
            if (status != BitmapDecodeStatus.NeedsHeader)
            {
                _pixels ??= _decoder.CreateTarget();
                Slot.SetContent(_pixels, _decoder.Decode(0, _pixels).Available); // Only the rows that are there
            }
            if (count == _file.Length)
            {
                CloseDecoder();
            }
        }

        private static Bitmap CreateTinyCopy(Bitmap image)
        {
            var recorder = new PictureRecorder();
            recorder.DrawImage(image, new RectF64(0, 0, 12, 8), new ImageOptions { Filter = ImageFilter.LinearMipmap });
            return recorder.ToBitmap(12, 8);
        }
    }

    /// <summary>A loop of a van on a mountain road. The sample makes the video planes itself.</summary>
    private sealed class RoadVideo
    {
        public const int FrameCount = 48;

        private readonly byte[]?[] _frames = new byte[FrameCount][];
        private readonly PictureRecorder _recorder = new();
        private readonly Picture _van = Scenery.CreateVan();
        private readonly GeometryPath _mountains = Scenery.CreateRidge([new(0, 140), new(70, 86), new(130, 130), new(215, 60), new(300, 136), new(365, 94), new(480, 140)], 270, 0.35, 12);
        private readonly GeometryPath _hills = CreateHills();
        private readonly GeometryPath[] _pines = [Scenery.CreatePine(5), Scenery.CreatePine(6), Scenery.CreatePine(7)];

        public static Size32 Size { get; } = new(480, 270);

        public static VideoFormat Format { get; } = new() { ChromaPosition = ChromaPosition.Center };

        /// <summary>Gets the two planes of an NV12 frame. Each square of 2 × 2 pixels shares one pair of color differences.</summary>
        public VideoPlanes GetPlanes(int index)
        {
            // Each one is only made once
            var frame = _frames[index] ??= Encode(Draw((double)index / FrameCount));
            var count = Size.Width * Size.Height;
            return new VideoPlanes(frame.AsSpan(0, count), Size.Width, frame.AsSpan(count), Size.Width);
        }

        /// <summary>Converts a frame without a GPU.</summary>
        public Bitmap Convert(int index)
        {
            var bitmap = new WritableBitmap(Size, Format.BitmapFormat, BitmapAlpha.Opaque);
            new VideoConverter(Size, Format).Convert(GetPlanes(index), bitmap);
            return bitmap.ToBitmap();
        }

        // After the last frame comes the first one again. So each thing moves by a multiple of the distance after which it repeats.
        private Bitmap Draw(double time)
        {
            var recorder = _recorder;
            recorder.Clear();
            var all = new RectF64(0, 0, Size.Width, Size.Height);
            recorder.FillRect(all, new LinearGradient(new(0, 0), new(0, 190), [new(0, Color.Parse("#4a63c4")), new(0.6, Color.Parse("#f2a7a6")), new(1, Color.Parse("#ffe1a6"))]));
            recorder.FillRect(all, Scenery.CreateGlow(new(330, 100), 190, Color.Parse("#fff3c4")));
            recorder.FillEllipse(GetCircle(new(330, 100), 17), Color.Parse("#fffbe8"));
            recorder.Fill(_mountains, Color.Parse("#8f7fc0"));
            recorder.Fill(_hills, Color.Parse("#5d6fa8"), Matrix3x2F64.CreateTranslation(-240 * time, -12));
            recorder.Fill(_hills, Color.Parse("#2f6f73"), Matrix3x2F64.CreateScale(1, 0.8) * Matrix3x2F64.CreateTranslation(-90 - 240 * time, 50));

            var random = new Random(3);
            for (var i = 0; i < 18; i++)
            {
                var x = i * 480 / 18.0 + 14 * random.NextDouble() - 480 * time;
                var place = Matrix3x2F64.CreateScale(46 + 34 * random.NextDouble());
                recorder.Fill(_pines[i % 3], Color.Parse("#173f48"), place * Matrix3x2F64.CreateTranslation(x, 200));
                recorder.Fill(_pines[i % 3], Color.Parse("#173f48"), place * Matrix3x2F64.CreateTranslation(x + 480, 200));
            }

            recorder.FillRect(new RectF64(0, 198, 480, 270), Color.Parse("#343a58"));
            recorder.FillRect(new RectF64(0, 198, 480, 201), Color.Parse("#e8dcc4"));
            for (double x = -60 * (time * 8 % 1); x < 480; x += 60)
            {
                recorder.FillRect(RectF64.FromSize(x, 233, 32, 4), Color.Parse("#ffd98a"));
            }
            recorder.FillEllipse(new RectF64(122, 218, 262, 228), Colors.Black.WithAlpha(0.35));
            recorder.Draw(_van, Matrix3x2F64.CreateScale(1.65) * Matrix3x2F64.CreateTranslation(192, 183 + 1.1 * Math.Sin(time * 6 * Math.Tau)));
            return recorder.ToBitmap(Size.Width, Size.Height);
        }

        private static GeometryPath CreateHills()
        {
            var path = new PathBuilder().MoveTo(new(0, 270));
            for (double x = 0; x <= 1000; x += 8)
            {
                path.LineTo(new(x, 162 + 13 * Math.Sin(x * Math.Tau / 240) + 7 * Math.Sin(x * Math.Tau / 120 + 1.2)));
            }
            return path.LineTo(new(1000, 270)).Close().Build();
        }

        // ITU-R BT.709 with 16 to 235 for brightness and 16 to 240 for color differences.
        private static byte[] Encode(Bitmap image)
        {
            var (width, height) = (image.Width, image.Height);
            var planes = new byte[width * height * 3 / 2];
            for (var y = 0; y < height; y += 2)
            {
                var pairs = planes.AsSpan(width * height + y / 2 * width, width);
                for (var x = 0; x < width; x += 2)
                {
                    var (blue, red) = (0.0, 0.0);
                    for (var i = 0; i < 4; i++)
                    {
                        var pixel = MemoryMarshal.Cast<byte, ColorRgba8>(image.GetRow(y + i / 2))[x + i % 2];
                        var brightness = 0.2126 * pixel.R + 0.7152 * pixel.G + 0.0722 * pixel.B;
                        planes[(y + i / 2) * width + x + i % 2] = (byte)Math.Round(16 + brightness * 219 / 255);
                        blue += (pixel.B - brightness) / 1.8556 / 4;
                        red += (pixel.R - brightness) / 1.5748 / 4;
                    }
                    pairs[x] = (byte)Math.Round(128 + blue * 224 / 255);
                    pairs[x + 1] = (byte)Math.Round(128 + red * 224 / 255);
                }
            }
            return planes;
        }
    }
}
