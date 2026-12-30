using System.Diagnostics;
using System.Globalization;
using XenoAtom.Drawing.Vulkan;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>Whether the threads that help make a frame come too late when the computer is busy.</summary>
/// <remarks>
/// It draws small frames of an animation 120 times in a second, beside another process with busy threads. The time of a frame is only how long the renderer needs: not
/// the recording, and not what comes late because of the GPU, the clock of the screen, or a thread that begins the frame too late. One thread alone is what to compare with: its late frames come from the system,
/// which stops it too. Blocks of frames take turns, so that the other work of the computer is the same for all.
/// </remarks>
internal static class PaceStudy
{
    private const int FramesPerSecond = 120;
    private const int FramesPerBlock = 60;
    private const string Ready = "ready";

    /// <summary>Runs the study.</summary>
    /// <param name="arguments">Names with numbers: <c>--load</c>, <c>--curves</c> and <c>--seconds</c>.</param>
    public static void Run(string[] arguments)
    {
        var (load, curves, seconds) = (Get("--load", 20), Get("--curves", 1), Get("--seconds", 50));
        var threads = Math.Min(Environment.ProcessorCount, TileBatch.MostHelpers + 1);
        Turn[] turns =
        [
            new TileTurn("tiles", 1, curves), new TileTurn("tiles", threads, curves),
            new BitmapTurn("without a GPU", 1, curves), new BitmapTurn("without a GPU", threads, curves),
        ];
        var blocks = Math.Max(seconds * FramesPerSecond / FramesPerBlock / turns.Length, 1);

        using var others = load == 0 ? null : StartBusyThreads(load);
        try
        {
            var next = Stopwatch.GetTimestamp();
            for (var block = -1; block < blocks; block++) // The first one is for the JIT
            {
                for (var i = 0; i < turns.Length; i++)
                {
                    turns[(block + 1 + i) % turns.Length].DrawBlock(ref next, isCounted: block >= 0);
                }
            }
        }
        finally
        {
            others?.Kill();
        }

        Console.WriteLine($"{Environment.ProcessorCount} processors, {load} busy threads besides the other programs, {curves} curves, {blocks * FramesPerBlock} frames for each row, in milliseconds");
        Console.WriteLine();
        Console.WriteLine("| Work | Threads | Median | 90 % | 99 % | Worst | Frames above 2 ms | above 8 ms | Processor time with the recording |");
        Console.WriteLine("|---|--:|--:|--:|--:|--:|--:|--:|--:|");
        foreach (var turn in turns)
        {
            Console.WriteLine(turn.ToString());
        }

        int Get(string name, int value)
        {
            var index = Array.IndexOf(arguments, name);
            return index < 0 ? value : int.Parse(arguments[index + 1], CultureInfo.InvariantCulture);
        }
    }

    private static Process StartBusyThreads(int count)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(info.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            info.ArgumentList.Add(typeof(PaceStudy).Assembly.Location); // Started with "dotnet <file>.dll"
        }
        info.ArgumentList.Add("busy");
        info.ArgumentList.Add(count.ToString(CultureInfo.InvariantCulture));
        var process = Process.Start(info)!;
        return process.StandardOutput.ReadLine() == Ready ? process : throw new InvalidOperationException("The process with the busy threads did not start.");
    }

    /// <summary>Keeps some threads busy until the input ends, which it also does when the study has crashed.</summary>
    /// <param name="threads">How many.</param>
    public static void KeepBusy(int threads)
    {
        for (var i = 0; i < threads; i++)
        {
            new Thread(static () =>
            {
                while (true)
                {
                    Thread.SpinWait(1000);
                }
            }) { IsBackground = true }.Start();
        }
        Console.WriteLine(Ready);
        Console.In.ReadToEnd();
    }

    /// <summary>A way to draw the frames, and how long they took.</summary>
    private abstract class Turn(string name, int threads, int curves)
    {
        private static readonly double[] s_glow = [14, 11, 8.5, 6, 3.5];

        private readonly PathBuilder _path = new();
        private readonly List<double> _times = [];
        private TimeSpan _processorTime;
        private int _frame;

        protected PictureRecorder Recorder { get; } = new();

        protected abstract void Draw();

        public void DrawBlock(ref long next, bool isCounted)
        {
            var before = Environment.CpuUsage.TotalTime;
            for (var i = 0; i < FramesPerBlock; i++)
            {
                Record(_frame++);
                next += Stopwatch.Frequency / FramesPerSecond;
                var now = Stopwatch.GetTimestamp();
                if (next > now)
                {
                    Thread.Sleep(Stopwatch.GetElapsedTime(now, next));
                }
                else
                {
                    next = now; // A late frame does not make the next ones come faster
                }
                var start = Stopwatch.GetTimestamp();
                Draw();
                if (isCounted)
                {
                    _times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }
            }
            if (isCounted)
            {
                _processorTime += Environment.CpuUsage.TotalTime - before;
            }
        }

        public override string ToString()
        {
            var times = _times.Order().ToArray();
            double At(int percent) => times[(times.Length - 1) * percent / 100];
            return string.Create(CultureInfo.InvariantCulture,
                $"| {name} | {threads} | {At(50):F2} | {At(90):F2} | {At(99):F2} | {times[^1]:F1} | {times.Count(time => time > 2)} | {times.Count(time => time > 8)} | {_processorTime.TotalMilliseconds / times.Length:F2} |");
        }

        // A curve that moves has 9 pieces. Each one is new in each frame, and has a ground, five wide lines for its glow, and the line.
        private void Record(int frame)
        {
            Recorder.Clear();
            for (var curve = 0; curve < curves; curve++)
            {
                var (left, top) = (20 + curve % 3 * 390 - frame * 0.37 % 6, 20 + curve / 3 % 7 * 100);
                for (var piece = 0; piece < 9; piece++)
                {
                    var first = piece * 6;
                    _path.Clear();
                    _path.MoveTo(GetPoint(first));
                    for (var i = 1; i <= 8; i++)
                    {
                        _path.LineTo(GetPoint(first + i));
                    }
                    foreach (var width in s_glow)
                    {
                        Recorder.Stroke(_path, new Stroke(width) { Cap = LineCap.Round, Join = LineJoin.Round }, Colors.Orange.WithAlpha(0.07f));
                    }
                    Recorder.Stroke(_path, new Stroke(1.6) { Cap = LineCap.Round, Join = LineJoin.Round }, Colors.Orange);
                    _path.LineTo(new(GetPoint(first + 8).X, top + 80)).LineTo(new(GetPoint(first).X, top + 80)).Close();
                    Recorder.Fill(_path, Colors.Orange.WithAlpha(0.13f));
                }

                PointF64 GetPoint(int i) => new(left + i * 6, top + 40 + 30 * Math.Sin((frame / 16 + i) * 0.7 + curve));
            }
        }
    }

    /// <summary>What the processor does for a GPU: the tiles of all paths, at the scale of a sharp screen.</summary>
    private sealed class TileTurn : Turn
    {
        private readonly TileCache _cache;
        private readonly FrameBuilder _builder;

        public TileTurn(string name, int threads, int curves) : base(name, threads, curves)
        {
            _cache = new(new(TileBuilder.MaxEdgesPerTile, threads - 1, TileBatch.DefaultCostPerHelper));
            _cache.ResetAtlas(AtlasStore.DefaultMinCapacity);
            _builder = new(_cache);
        }

        protected override void Draw()
        {
            if (_cache.BeginFrame() || _cache.EdgeCount > 1 << 18)
            {
                _cache.Compact(int.MaxValue);
            }
            if (_cache.NeedsNewAtlas(AtlasStore.DefaultMinCapacity, out var capacity))
            {
                _cache.ResetAtlas(capacity);
            }
            _builder.Build(Recorder.Content, Matrix3x2F64.CreateScale(2), new(0, 0, 2400, 1600), hasDepth: true);
            _cache.OnUploaded();
            _cache.OnAtlasWritten();
        }
    }

    /// <summary>All pixels, drawn by the processor.</summary>
    private sealed class BitmapTurn(string name, int threads, int curves) : Turn(name, threads, curves)
    {
        private readonly BitmapRenderer _renderer = new() { MaxThreads = threads };
        private readonly WritableBitmap _bitmap = new(new(1200, 800), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque);

        protected override void Draw() => _renderer.Render(_bitmap, Recorder, new RenderOptions { Background = Colors.White });
    }
}
