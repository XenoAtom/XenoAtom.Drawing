using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>A map: 6,000 houses, 300 areas with 200 points each, and 900 streets, of which a quarter is visible.</summary>
internal sealed class MapScene : Scene
{
    private static readonly SceneColor s_land = new ColorRgba8(242, 239, 230);
    private static readonly SceneColor[] s_areas = [new ColorRgba8(200, 224, 180), new ColorRgba8(170, 205, 230), new ColorRgba8(226, 220, 205)];
    private static readonly SceneColor s_house = new ColorRgba8(217, 205, 190);
    private static readonly SceneColor s_street = new ColorRgba8(255, 255, 255);
    private static readonly SceneColor s_side = new ColorRgba8(200, 190, 175);
    private static readonly SceneColor s_road = new ColorRgba8(250, 210, 130);

    private object _map = null!;

    public override string Name => "Map";

    public override void Load(SceneCanvas canvas) => _map = canvas.CreatePicture(DrawMap);

    public override void Draw(SceneCanvas canvas, SceneFrame frame)
    {
        canvas.FillRect(new(0, 0, Width, Height), s_land, Matrix3x2F64.Identity);
        canvas.Draw(_map, Matrix3x2F64.CreateTranslation(-Width / 2 - frame.Scroll, -Height / 2 - frame.Scroll));
    }

    private static void DrawMap(SceneCanvas canvas)
    {
        var none = Matrix3x2F64.Identity;
        var random = new RandomNumbers(11);
        for (var i = 0; i < 300; i++)
        {
            canvas.Fill(CreateArea(random, new(random.Next(0, 2 * Width), random.Next(0, 2 * Height)), random.Next(60, 400)), s_areas[i % 3], none);
        }
        for (var i = 0; i < 6000; i++)
        {
            double width = random.Next(12, 40), height = random.Next(12, 40);
            var matrix = Matrix3x2F64.CreateRotation(random.Next(0, 3)) * Matrix3x2F64.CreateTranslation(random.Next(0, 2 * Width), random.Next(0, 2 * Height));
            canvas.Fill(new PathBuilder().AddPolygon(new(0, 0), new(width, 0), new(width, height / 2), new(width / 2, height / 2), new(width / 2, height), new(0, height)).Build().Transform(matrix), s_house, none);
        }

        var streets = Enumerable.Range(0, 900).Select(_ => CreateStreet(random)).ToArray();
        foreach (var street in streets)
        {
            canvas.Stroke(street, 9, s_side, none);
        }
        for (var i = 0; i < streets.Length; i++)
        {
            canvas.Stroke(streets[i], 7, i % 10 == 0 ? s_road : s_street, none);
        }
    }

    private static GeometryPath CreateArea(RandomNumbers random, PointF64 center, double size)
    {
        var points = new PointF64[200];
        double phase1 = random.Next(0, 6), phase2 = random.Next(0, 6);
        for (var i = 0; i < points.Length; i++)
        {
            var angle = i * Math.Tau / points.Length;
            var radius = size * (0.7 + 0.2 * Math.Sin(3 * angle + phase1) + 0.08 * Math.Sin(11 * angle + phase2) + random.Next(0, 0.02));
            points[i] = new(center.X + radius * Math.Cos(angle), center.Y + radius * Math.Sin(angle));
        }
        return new PathBuilder().AddPolygon(points).Build();
    }

    private static GeometryPath CreateStreet(RandomNumbers random)
    {
        var point = new PointF64(random.Next(0, 2 * Width), random.Next(0, 2 * Height));
        var angle = random.Next(0, 6);
        var path = new PathBuilder().MoveTo(point);
        for (var i = 0; i < 30; i++)
        {
            angle += random.Next(-0.4, 0.4);
            point = new(point.X + 25 * Math.Cos(angle), point.Y + 25 * Math.Sin(angle));
            path.LineTo(point);
        }
        return path.Build();
    }
}
