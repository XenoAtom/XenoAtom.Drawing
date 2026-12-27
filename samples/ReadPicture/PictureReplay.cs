using System.Runtime.InteropServices;
using XenoAtom.Drawing;

namespace ReadPicture;

/// <summary>Reads one picture and records it again. It shares resources, including nested pictures, with the original.</summary>
internal static class PictureReplay
{
    public static Picture Copy(Picture picture)
    {
        var recorder = new PictureRecorder();
        var scopes = new Stack<(PictureItemKind End, RecordingScope Scope)>();
        var changes = new List<FilterChange>();
        var shapes = new List<ClipShape>();
        var r = picture.Read();
        while (r.MoveNext())
        {
            switch (r.Kind)
            {
                case PictureItemKind.FillRect:
                    recorder.FillRect(r.Rect, r.Paint, r.Transform);
                    break;
                case PictureItemKind.StrokeRect:
                    recorder.StrokeRect(r.Rect, r.Stroke, r.Paint, r.Transform);
                    break;
                case PictureItemKind.FillRoundedRect:
                    recorder.FillRoundedRect(r.RoundedRect, r.Paint, r.Transform);
                    break;
                case PictureItemKind.StrokeRoundedRect:
                    recorder.StrokeRoundedRect(r.RoundedRect, r.Stroke, r.Paint, r.Transform);
                    break;
                case PictureItemKind.FillEllipse:
                    recorder.FillEllipse(r.Rect, r.Paint, r.Transform);
                    break;
                case PictureItemKind.StrokeEllipse:
                    recorder.StrokeEllipse(r.Rect, r.Stroke, r.Paint, r.Transform);
                    break;
                case PictureItemKind.StrokeLine:
                    recorder.StrokeLine(r.From, r.To, r.Stroke, r.Paint, r.Transform);
                    break;
                case PictureItemKind.Fill:
                    recorder.Fill(r.Path, r.FillRule, r.Paint, r.Transform);
                    break;
                case PictureItemKind.Stroke:
                    recorder.Stroke(r.Path, r.Stroke, r.Paint, r.Transform);
                    break;
                case PictureItemKind.Picture when r.MaxWork is { } maxWork:
                    recorder.Draw(r.Picture, maxWork, r.Transform);
                    break;
                case PictureItemKind.Picture:
                    recorder.Draw(r.Picture, r.Transform);
                    break;
                case PictureItemKind.Glyphs:
                    recorder.DrawGlyphs(r.Glyphs, r.Paint, r.GlyphOptions, r.Transform);
                    break;
                case PictureItemKind.Image:
                    recorder.DrawImage(r.Image, r.Destination, r.ImageOptions, r.Transform);
                    break;
                case PictureItemKind.Shadow:
                    recorder.DrawShadow(r.RoundedRect, r.Shadow, r.Transform);
                    break;
                case PictureItemKind.Backdrop:
                    recorder.DrawBackdrop(r.RoundedRect, r.Backdrop, r.Transform);
                    break;
                case PictureItemKind.ClipRect:
                    scopes.Push((PictureItemKind.EndClip, r.IsClipOut ? recorder.ClipOut(r.Rect, r.Transform) : recorder.Clip(r.Rect, r.Transform)));
                    break;
                case PictureItemKind.ClipRoundedRect:
                    scopes.Push((PictureItemKind.EndClip, r.IsClipOut ? recorder.ClipOut(r.RoundedRect, r.Transform) : recorder.Clip(r.RoundedRect, r.Transform)));
                    break;
                case PictureItemKind.ClipPath:
                    scopes.Push((PictureItemKind.EndClip, r.IsClipOut ? recorder.ClipOut(r.Path, r.FillRule, r.Transform) : recorder.Clip(r.Path, r.FillRule, r.Transform)));
                    break;
                case PictureItemKind.ClipUnion:
                    shapes.Clear();
                    for (var i = 0; i < r.ClipShapeCount; i++)
                    {
                        shapes.Add(r.GetClipShape(i));
                    }
                    scopes.Push((PictureItemKind.EndClip, recorder.Clip(CollectionsMarshal.AsSpan(shapes))));
                    break;
                case PictureItemKind.Layer:
                    changes.Clear();
                    var reader = r.ReadFilterChanges();
                    while (reader.MoveNext())
                    {
                        changes.Add(reader.Current);
                    }
                    scopes.Push((PictureItemKind.EndLayer, recorder.Layer(r.LayerOptions, CollectionsMarshal.AsSpan(changes), r.Transform)));
                    break;
                case PictureItemKind.SharpEdges:
                    scopes.Push((PictureItemKind.EndSharpEdges, recorder.SharpEdges(r.Transform)));
                    break;
                case PictureItemKind.Plane:
                    scopes.Push((PictureItemKind.EndPlane, recorder.Plane(r.PlaneTransform, r.PlaneOptions, r.Transform)));
                    break;
                case PictureItemKind.Space:
                    scopes.Push((PictureItemKind.EndSpace, recorder.Space(r.Transform)));
                    break;
                case PictureItemKind.Mark:
                    scopes.Push((PictureItemKind.EndMark, recorder.Mark(r.MarkId)));
                    break;
                case PictureItemKind.EndClip or PictureItemKind.EndLayer or PictureItemKind.EndSharpEdges or PictureItemKind.EndPlane
                    or PictureItemKind.EndSpace or PictureItemKind.EndMark:
                    var (end, scope) = scopes.Pop();
                    if (end != r.Kind)
                    {
                        throw new InvalidOperationException($"Expected {end}.");
                    }
                    scope.Dispose();
                    break;
                default:
                    if (!r.CanSkip)
                    {
                        throw new NotSupportedException($"Cannot draw {r.Kind}.");
                    }
                    break;
            }
        }
        if (scopes.Count != 0)
        {
            throw new InvalidOperationException($"Expected {scopes.Peek().End}.");
        }
        return recorder.Finish();
    }
}
