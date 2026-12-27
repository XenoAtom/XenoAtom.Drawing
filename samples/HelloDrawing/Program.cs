using XenoAtom.Drawing;
using XenoAtom.Drawing.Text;
using XenoAtom.Drawing.Vulkan;
using XenoAtom.Graphics;

// Record a picture of 640 x 360 units. What comes later is drawn over what came before.
var recorder = new PictureRecorder();
var bounds = new RectF64(left: 80, top: 70, right: 560, bottom: 290);
var card = new RoundedRectF64(bounds, radius: 24);
recorder.DrawShadow(card, new Shadow { Color = Colors.MidnightBlue.WithAlpha(0.35), Offset = new SizeF64(0, 12), Blur = 40 });
recorder.FillRoundedRect(card, new LinearGradient(bounds.TopLeft, bounds.BottomRight, Color.Parse("#5b5fef"), Color.Parse("#12b5b0")));

var wave = new PathBuilder()
    .MoveTo(new(112, 238))
    .CubicTo(new(200, 158), new(280, 318), new(368, 238))
    .CubicTo(new(410, 200), new(450, 200), new(528, 238))
    .Build();
recorder.Stroke(wave, new Stroke(6) { Cap = LineCap.Round }, Colors.White.WithAlpha(0.5));
recorder.FillEllipse(new RectF64(356, 226, 380, 250), Colors.White);

var font = FontCollection.System.GetFont("sans-serif", 48, new FontStyle(FontWeight.Bold));
TextLayout.Create("Hello, Drawing!", new TextStyle(font, Colors.White)).Draw(recorder, new PointF64(112, 92));
TextLayout.Create("Shapes, a gradient, a shadow and text", new TextStyle(font.WithSize(22), Colors.White.WithAlpha(0.8))).Draw(recorder, new PointF64(112, 150));

// Draw it with the GPU, with two pixels for each unit
using var manager = GraphicsManager.Create();
using var device = manager.GetBestAdapter().CreateDevice();
using var renderer = new VulkanRenderer(device);
var options = new RenderOptions { Background = Color.Parse("#eef2f8"), Transform = Matrix3x2F64.CreateScale(2) };
renderer.RenderToBitmap(recorder, new(1280, 720), options).Save("hello.png");
