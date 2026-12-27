using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>Icons with a size of 24, with the curves and the holes that icons have.</summary>
internal static class SceneIcons
{
    /// <summary>Creates different icons.</summary>
    public static GeometryPath[] Create(int count)
    {
        var random = new RandomNumbers(24);
        var icons = new GeometryPath[count];
        for (var i = 0; i < count; i++)
        {
            icons[i] = Create(i % 8, random);
        }
        return icons;
    }

    private static GeometryPath Create(int kind, RandomNumbers random)
    {
        var path = new PathBuilder();
        var center = new PointF64(12, 12);
        switch (kind)
        {
            case 0: // A gear
                var teeth = 6 + random.NextInt(5);
                for (var i = 0; i < teeth * 4; i++)
                {
                    var point = GetPoint(center, i % 4 < 2 ? 10.5 : 8, i * Math.Tau / (teeth * 4));
                    _ = i == 0 ? path.MoveTo(point) : path.LineTo(point);
                }
                path.Close();
                AddHole(path, center, random.Next(2.5, 4.5));
                break;
            case 1: // A star
                var points = new PointF64[10];
                for (var i = 0; i < points.Length; i++)
                {
                    points[i] = GetPoint(center, i % 2 == 0 ? 11 : random.Next(4, 6), i * Math.Tau / 10 - Math.PI / 2);
                }
                path.AddPolygon(points);
                break;
            case 2: // A heart
                var depth = random.Next(5, 8);
                path.MoveTo(new(12, 21)).CubicTo(new(2, 14), new(1, 10), new(2, 7)).CubicTo(new(3.5, 2), new(10, 2), new(12, depth))
                    .CubicTo(new(14, 2), new(20.5, 2), new(22, 7)).CubicTo(new(23, 10), new(22, 14), new(12, 21)).Close();
                break;
            case 3: // A sign in a circle
                path.AddEllipse(new(1, 1, 23, 23));
                var width = random.Next(1, 2);
                path.MoveTo(new(6, 12)).LineTo(new(6 + width, 12 - width)).LineTo(new(10.5, 14)).LineTo(new(17, 7.5)).LineTo(new(17 + width, 7.5 + width)).LineTo(new(10.5, 14 + 2 * width)).Close();
                break;
            case 4: // A house
                path.MoveTo(new(12, 2)).LineTo(new(23, 12)).LineTo(new(20, 12)).LineTo(new(20, 21)).QuadraticTo(new(20, 22), new(19, 22)).LineTo(new(14, 22)).LineTo(new(14, 15))
                    .LineTo(new(10, 15)).LineTo(new(10, 22)).LineTo(new(5, 22)).QuadraticTo(new(4, 22), new(4, 21)).LineTo(new(4, 12)).LineTo(new(1, 12)).Close();
                AddHole(path, new(12, 10), random.Next(1, 2));
                break;
            case 5: // A bell
                var low = random.Next(17, 19);
                path.MoveTo(new(12, 2)).CubicTo(new(8, 2), new(6, 5), new(6, 9)).CubicTo(new(6, 14), new(4, 15), new(3, low)).LineTo(new(21, low)).CubicTo(new(20, 15), new(18, 14), new(18, 9))
                    .CubicTo(new(18, 5), new(16, 2), new(12, 2)).Close();
                path.MoveTo(new(9, 20)).ArcTo(new(3, 3), 0, ArcSize.Small, SweepDirection.Counterclockwise, new(15, 20)).Close();
                break;
            case 6: // A lens
                var radius = random.Next(6, 7.5);
                path.AddEllipse(new(10 - radius, 10 - radius, 10 + radius, 10 + radius));
                AddHole(path, new(10, 10), radius - 2);
                path.AddPolygon(new(14.5, 16), new(16, 14.5), new(22.5, 21), new(21, 22.5));
                break;
            default: // A sheet with lines
                path.MoveTo(new(4, 3)).QuadraticTo(new(4, 2), new(5, 2)).LineTo(new(15, 2)).LineTo(new(20, 7)).LineTo(new(20, 21)).QuadraticTo(new(20, 22), new(19, 22)).LineTo(new(5, 22))
                    .QuadraticTo(new(4, 22), new(4, 21)).Close();
                for (var y = 10; y < 20; y += 3)
                {
                    var end = random.Next(12, 17);
                    path.MoveTo(new(7, y)).LineTo(new(7, y + 1.5)).LineTo(new(end, y + 1.5)).LineTo(new(end, y)).Close();
                }
                break;
        }
        return path.Build();
    }

    // The other way round than the shape around it.
    private static void AddHole(PathBuilder path, PointF64 center, double radius) => path.ArcAround(center, radius, 0, -Math.Tau).Close();

    private static PointF64 GetPoint(PointF64 center, double radius, double angle) => new(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
}
