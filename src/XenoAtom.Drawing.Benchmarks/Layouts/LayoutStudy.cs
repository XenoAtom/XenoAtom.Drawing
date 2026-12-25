using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Benchmarks.Layouts;

/// <summary>
/// Compares ways to store the same value: the time of common operations, and what the machine code does with the stack.
/// </summary>
/// <remarks>
/// It is the study that chose the fields of the types in XenoAtom.Drawing.Primitives. Run it again when the JIT, a calling convention
/// or a type changes: <c>dotnet run -c Release -- layouts</c>.
/// </remarks>
internal static class LayoutStudy
{
    private const int Count = 1000;
    private const string WarmUp = "warm-up";

    private sealed record Case(string Type, string Caller, string Layout, Action Run)
    {
        public double Time { get; set; } = double.PositiveInfinity;
    }

    public static void Run(string[] arguments)
    {
        var cases = CreateCases();
        switch (arguments)
        {
            case [WarmUp]:
                foreach (var c in cases)
                {
                    // One after the other, with a pause: the JIT compiles in the background, and two threads would mix their listings.
                    for (var i = 0; i < 200; i++)
                    {
                        c.Run();
                        if (i % 40 == 39)
                        {
                            Thread.Sleep(2);
                        }
                    }
                }
                return;

            case ["read", var file, "windows" or "linux"]:
                // The listing of a cross compiler for x64, such as crossgen2 with --codegenopt:JitDisasm. It has no times.
                Print(cases, MachineCode.Parse(File.ReadAllText(file), Architecture.X64, arguments[2] == "windows"));
                return;

            case ["code"]:
                Console.WriteLine(string.Join("\n\n", ReadCode().Where(c => c.IsOptimized).Select(c => c.Text)));
                return;
        }

        // The rounds are interleaved and the best one counts: a mean would measure the other programs of the machine.
        for (var round = 0; round < 300; round++)
        {
            foreach (var c in cases)
            {
                var start = Stopwatch.GetTimestamp();
                for (var i = 0; i < 20; i++)
                {
                    c.Run();
                }
                c.Time = Math.Min(c.Time, Stopwatch.GetElapsedTime(start).TotalNanoseconds / (20 * Count));
            }
        }

        Console.WriteLine($"{RuntimeInformation.FrameworkDescription}, {RuntimeInformation.RuntimeIdentifier}, Vector256 {(System.Runtime.Intrinsics.Vector256.IsHardwareAccelerated ? "yes" : "no")}");
        Print(cases, ReadCode());
    }

    private static List<MachineCode> ReadCode() => MachineCode.Run(typeof(LayoutStudy).Assembly.Location, ["layouts", WarmUp], "*Callers*:*");

    private static void Print(List<Case> cases, List<MachineCode> listing)
    {
        var code = listing.Where(m => m.IsOptimized).GroupBy(m => Key(m.Method)).ToDictionary(g => g.Key, g => g.Last());
        Console.WriteLine("Each cell: nanoseconds per operation / instructions that use the stack / instructions.");
        foreach (var type in cases.GroupBy(c => c.Type))
        {
            var callers = type.Select(c => c.Caller).Distinct().ToArray();
            Console.WriteLine();
            Console.WriteLine($"| {type.Key} | {string.Join(" | ", callers)} |");
            Console.WriteLine($"| :--- |{string.Concat(Enumerable.Repeat(" ---: |", callers.Length))}");
            foreach (var layout in type.GroupBy(c => c.Layout))
            {
                var cells = layout.Select(c =>
                {
                    var time = double.IsFinite(c.Time) ? c.Time.ToString("0.00", CultureInfo.InvariantCulture) : "-";
                    return code.TryGetValue($"{c.Layout}:{c.Caller}", out var m) ? $"{time} / {m.StackInstructions.Count} / {m.InstructionCount}" : $"{time} / ? / ?";
                });
                Console.WriteLine($"| `{layout.Key}` | {string.Join(" | ", cells)} |");
            }
        }
    }

    // ...PointCallers`2[XenoAtom.Drawing.Benchmarks.Layouts.TwoDoubles,double]:Leaf(...) becomes TwoDoubles:Leaf
    private static string Key(string method)
    {
        var bracket = method.IndexOf('[');
        var colon = method.IndexOf(':');
        var layout = method[(bracket + 1)..method.IndexOfAny([',', ']'], bracket)];
        return $"{layout[(layout.LastIndexOf('.') + 1)..]}:{method[(colon + 1)..method.IndexOf('(', colon)]}";
    }

    private static List<Case> CreateCases()
    {
        var cases = new List<Case>();
        AddPoint<TwoDoubles, double>("Point, `double`");
        AddPoint<TwoDoublesAsVector, double>("Point, `double`");
        AddPoint<OneVector128Double, double>("Point, `double`");
        AddPoint<TwoFloats, float>("Point, `float`");
        AddPoint<TwoFloatsAsVector, float>("Point, `float`");
        AddPoint<OneVector2, float>("Point, `float`");
        AddPoint<OneLong, float>("Point, `float`");
        AddRect<FourDoubles>();
        AddRect<FourDoublesPacked>();
        AddRect<FourDoublesWithSize>();
        AddRect<TwoPoints>();
        AddRect<TwoVectors128>();
        AddRect<OneVector256>();
        AddMatrix<SixDoubles>();
        AddMatrix<ThreePoints>();
        AddMatrix<ThreeVectors128>();
        AddColor<FourFloats>();
        AddColor<FourFloatsAsVector>();
        AddColor<OneVector4>();
        AddColor<OneVector128Float>();
        return cases;

        void AddPoint<T, TScalar>(string type) where T : struct, IPointLayout<T, TScalar> where TScalar : struct, IFloatingPointIeee754<TScalar>
        {
            var random = new Random(1);
            var a = Create();
            var b = Create();
            var result = new T[Count];
            var holder = new Holder<T> { A = a[0], B = b[0] };
            var t = TScalar.CreateChecked(0.25);
            var sum = TScalar.Zero;
            Add(nameof(PointCallers<,>.Leaf), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = PointCallers<T, TScalar>.Leaf(p, q, t);
                }
                holder.A = p;
            });
            Add(nameof(PointCallers<,>.Call), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = PointCallers<T, TScalar>.Call(p, q, t);
                }
                holder.A = p;
            });
            Add(nameof(PointCallers<,>.Read), () =>
            {
                for (var i = 0; i < Count; i++)
                {
                    sum = PointCallers<T, TScalar>.Read(a[i], b[i]);
                }
            });
            Add(nameof(PointCallers<,>.Field), () =>
            {
                for (var i = 0; i < Count; i++)
                {
                    PointCallers<T, TScalar>.Field(holder, t);
                }
            });
            Add(nameof(PointCallers<,>.Loop), () => holder.A = PointCallers<T, TScalar>.Loop(a[0], b[0], t, Count));
            Add(nameof(PointCallers<,>.Bounds), () => holder.A = PointCallers<T, TScalar>.Bounds(a));
            Add(nameof(PointCallers<,>.Array), () => PointCallers<T, TScalar>.Array(a, b, result, t));

            void Add(string caller, Action run) => cases.Add(new(type, caller, typeof(T).Name, run));

            T[] Create()
            {
                var values = new T[Count];
                for (var i = 0; i < Count; i++)
                {
                    values[i] = T.Create(TScalar.CreateChecked(random.NextDouble() * 1000), TScalar.CreateChecked(random.NextDouble() * 1000));
                }
                return values;
            }
        }

        void AddRect<T>() where T : struct, IRectLayout<T>
        {
            var random = new Random(1);
            var a = Create();
            var b = Create();
            var result = new T[Count];
            var holder = new Holder<T> { A = a[0], B = b[0] };
            var sum = 0.0;
            var hits = 0;
            Add(nameof(RectCallers<>.Leaf), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = RectCallers<T>.Leaf(p, q);
                }
                holder.A = p;
            });
            Add(nameof(RectCallers<>.LeafIn), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = RectCallers<T>.LeafIn(p, q);
                }
                holder.A = p;
            });
            Add(nameof(RectCallers<>.Call), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = RectCallers<T>.Call(p, q);
                }
                holder.A = p;
            });
            Add(nameof(RectCallers<>.CallIn), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = RectCallers<T>.CallIn(p, q);
                }
                holder.A = p;
            });
            Add(nameof(RectCallers<>.Read), () =>
            {
                for (var i = 0; i < Count; i++)
                {
                    sum = RectCallers<T>.Read(a[i], 1000, 1000);
                }
            });
            Add(nameof(RectCallers<>.Field), () =>
            {
                for (var i = 0; i < Count; i++)
                {
                    RectCallers<T>.Field(holder);
                }
            });
            Add(nameof(RectCallers<>.Loop), () => holder.A = RectCallers<T>.Loop(a[0], 1, 2, Count));
            Add(nameof(RectCallers<>.Bounds), () => holder.A = RectCallers<T>.Bounds(a));
            Add(nameof(RectCallers<>.Array), () => RectCallers<T>.Array(a, b, result));
            Add(nameof(RectCallers<>.Hits), () => hits = RectCallers<T>.Hits(a, 1000, 1000));

            void Add(string caller, Action run) => cases.Add(new("Rectangle, `double`", caller, typeof(T).Name, run));

            T[] Create()
            {
                var values = new T[Count];
                for (var i = 0; i < Count; i++)
                {
                    values[i] = T.Create(random.NextDouble() * 1000, random.NextDouble() * 1000, 1000 + random.NextDouble() * 1000, 1000 + random.NextDouble() * 1000);
                }
                return values;
            }
        }

        void AddMatrix<T>() where T : struct, IMatrixLayout<T>
        {
            var random = new Random(1);
            var a = Create();
            var b = Create();
            var result = new T[Count];
            var holder = new Holder<T> { A = a[0], B = b[0] };
            var points = Enumerable.Range(0, Count).Select(_ => new TwoDoubles(random.NextDouble(), random.NextDouble())).ToArray();
            var transformed = new TwoDoubles[Count];
            Add(nameof(MatrixCallers<>.Leaf), () =>
            {
                var m = a[0];
                for (var i = 0; i < Count; i++)
                {
                    transformed[i] = MatrixCallers<T>.Leaf(m, points[i]);
                }
            });
            Add(nameof(MatrixCallers<>.LeafIn), () =>
            {
                var m = a[0];
                for (var i = 0; i < Count; i++)
                {
                    transformed[i] = MatrixCallers<T>.LeafIn(m, points[i]);
                }
            });
            Add(nameof(MatrixCallers<>.Call), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = MatrixCallers<T>.Call(p, q);
                }
                holder.A = p;
            });
            Add(nameof(MatrixCallers<>.Read), () =>
            {
                for (var i = 0; i < Count; i++)
                {
                    transformed[i] = MatrixCallers<T>.Read(a[i], b[i], points[i]);
                }
            });
            Add(nameof(MatrixCallers<>.Field), () =>
            {
                for (var i = 0; i < Count; i++)
                {
                    MatrixCallers<T>.Field(holder);
                }
            });
            Add(nameof(MatrixCallers<>.Loop), () => holder.A = MatrixCallers<T>.Loop(a[0], b[0], Count));
            Add(nameof(MatrixCallers<>.Array), () => MatrixCallers<T>.Array(a, b, result));
            Add(nameof(MatrixCallers<>.Points), () => MatrixCallers<T>.Points(a[0], points, transformed));

            void Add(string caller, Action run) => cases.Add(new("Matrix, `double`", caller, typeof(T).Name, run));

            T[] Create()
            {
                var values = new T[Count];
                for (var i = 0; i < Count; i++)
                {
                    // Rotations: a product of many of them neither grows nor becomes a denormal number.
                    var (sin, cos) = Math.SinCos(random.NextDouble() * 6);
                    values[i] = T.Create(cos, sin, -sin, cos, random.NextDouble(), random.NextDouble());
                }
                return values;
            }
        }

        void AddColor<T>() where T : struct, IColorLayout<T>
        {
            var random = new Random(1);
            var a = Create();
            var b = Create();
            var result = new T[Count];
            var holder = new Holder<T> { A = a[0], B = b[0] };
            var sum = 0.0f;
            Add(nameof(ColorCallers<>.Leaf), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = ColorCallers<T>.Leaf(p, q, 0.25f);
                }
                holder.A = p;
            });
            Add(nameof(ColorCallers<>.Call), () =>
            {
                var (p, q) = (a[0], b[0]);
                for (var i = 0; i < Count; i++)
                {
                    p = ColorCallers<T>.Call(p, q, 0.25f);
                }
                holder.A = p;
            });
            Add(nameof(ColorCallers<>.Read), () =>
            {
                for (var i = 0; i < Count; i++)
                {
                    sum = ColorCallers<T>.Read(a[i]);
                }
            });
            Add(nameof(ColorCallers<>.Field), () =>
            {
                for (var i = 0; i < Count; i++)
                {
                    ColorCallers<T>.Field(holder, 0.25f);
                }
            });
            Add(nameof(ColorCallers<>.Loop), () => holder.A = ColorCallers<T>.Loop(a[0], b[0], 0.25f, Count));
            Add(nameof(ColorCallers<>.Array), () => ColorCallers<T>.Array(a, b, result, 0.25f));
            Add(nameof(ColorCallers<>.Premultiply), () => ColorCallers<T>.Premultiply(a, result));

            void Add(string caller, Action run) => cases.Add(new("Color, `float`", caller, typeof(T).Name, run));

            T[] Create()
            {
                var values = new T[Count];
                for (var i = 0; i < Count; i++)
                {
                    values[i] = T.Create(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle());
                }
                return values;
            }
        }
    }
}
