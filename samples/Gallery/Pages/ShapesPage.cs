using XenoAtom.Drawing;

namespace Gallery.Pages;

/// <summary>The shapes that a recorder has a method for, filled and as an outline.</summary>
internal sealed class ShapesPage : Page
{
    private readonly GeometryPath _star = CreateStar(new PointF64(0, 0), outerRadius: 58, innerRadius: 25);
    private readonly Picture _captions = Captions.Create("Shapes",
        ("FillRect", 108, 208), ("FillRoundedRect", 254, 208), ("a radius for each corner", 400, 208), ("FillEllipse", 546, 208), ("Fill", 692, 208),
        ("StrokeRect", 108, 420), ("StrokeRoundedRect", 254, 420), ("StrokeRoundedRect", 400, 420), ("StrokeEllipse", 546, 420), ("Stroke", 692, 420));

    public override void Draw(PictureRecorder recorder, double seconds)
    {
        recorder.Draw(_captions);

        // Inside
        recorder.FillRect(RectF64.FromSize(48, 92, 120, 92), Colors.MediumSlateBlue);
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(194, 92, 120, 92), radius: 20), Colors.DodgerBlue);
        recorder.FillRoundedRect(new RoundedRectF64(RectF64.FromSize(340, 92, 120, 92), topLeft: 46, topRight: 8, bottomRight: 46, bottomLeft: 8), Colors.LightSeaGreen);
        recorder.FillEllipse(RectF64.FromSize(486, 92, 120, 92), Colors.Orange);
        recorder.Fill(_star, Colors.Tomato, Matrix3x2F64.CreateTranslation(692, 142));

        // Outline: half of the line is on each side of the edge
        var stroke = new Stroke(6);
        recorder.StrokeRect(RectF64.FromSize(48, 304, 120, 92), stroke, Colors.MediumSlateBlue);
        recorder.StrokeRoundedRect(new RoundedRectF64(RectF64.FromSize(194, 304, 120, 92), radius: 20), stroke, Colors.DodgerBlue);
        recorder.StrokeRoundedRect(new RoundedRectF64(RectF64.FromSize(340, 304, 120, 92), topLeft: 46, topRight: 8, bottomRight: 46, bottomLeft: 8), stroke, Colors.LightSeaGreen);
        recorder.StrokeEllipse(RectF64.FromSize(486, 304, 120, 92), stroke, Colors.Orange);
        recorder.Stroke(_star, stroke with { Join = LineJoin.Round }, Colors.Tomato, Matrix3x2F64.CreateTranslation(692, 354));
    }

    private static GeometryPath CreateStar(PointF64 center, double outerRadius, double innerRadius)
    {
        Span<PointF64> points = stackalloc PointF64[10];
        for (var i = 0; i < points.Length; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / 5);
            var radius = i % 2 == 0 ? outerRadius : innerRadius;
            points[i] = new(center.X + sin * radius, center.Y - cos * radius);
        }
        return new PathBuilder().AddPolygon(points).Build();
    }
}
