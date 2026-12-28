// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Runtime.InteropServices;
using static XenoAtom.Drawing.MessageResources;

namespace XenoAtom.Drawing;

public sealed partial class PictureWriter
{
    private void WritePath(GeometryPath path)
    {
        Charge(path.Verbs.Length + 16L * path.Points.Length);
        _out.Path(path);
    }

    private void WriteStroke(in Stroke stroke)
    {
        _out.Flag(!stroke.Dashes.IsEmpty);
        if (stroke.Dashes.IsEmpty)
        {
            WriteLineStyle(stroke);
        }
        else if (_discover)
        {
            if (!_dashes.ContainsKey(stroke))
            {
                _pending.Add((stroke, false));
            }
        }
        else
        {
            var item = _dashes[stroke];
            Current.Link(item);
            _out.UInt(item.Id);
        }
    }

    private void WriteDashes(in Stroke stroke)
    {
        WriteLineStyle(stroke);
        Charge(16L * stroke.Dashes.Length);
        _out.Int(stroke.Dashes.Length);
        foreach (var dash in stroke.Dashes)
        {
            _out.Number(dash);
        }
    }

    private void WriteLineStyle(in Stroke stroke)
    {
        _out.Number(stroke.Width);
        _out.Byte(stroke.Cap <= LineCap.Square ? (byte)stroke.Cap : (byte)0);
        _out.Byte(stroke.Join <= LineJoin.Bevel ? (byte)stroke.Join : (byte)LineJoin.Bevel);
        _out.Number(stroke.MiterLimit);
        _out.Number(stroke.DashOffset);
    }

    private void WriteGradient(Gradient gradient)
    {
        _out.Byte((byte)gradient.Interpolation);
        _out.Flag(gradient.Gamut.HasValue);
        if (gradient.Gamut is { } gamut)
        {
            _out.Byte((byte)gamut);
        }
        _out.Byte((byte)gradient.HueDirection);
        _out.Byte((byte)gradient.Spread);
        _out.Flag(gradient.IsAlphaSeparate);
        _out.Transform(gradient.Transform);
        Charge(256L * gradient.Stops.Length);
        _out.Int(gradient.Stops.Length);
        foreach (ref readonly var stop in gradient.Stops)
        {
            _out.Number(stop.Offset);
            _out.Optional(stop.MiddleOffset);
            _out.Flag(stop.Components.HasValue);
            if (stop.Components is { } components)
            {
                _out.Byte((byte)components.Space);
                _out.Optional(components.First);
                _out.Optional(components.Second);
                _out.Optional(components.Third);
                _out.Optional(components.Alpha);
            }
            else
            {
                _out.Color(stop.Color);
            }
        }
        switch (gradient)
        {
            case LinearGradient line:
                _out.Byte(0);
                _out.Point(line.Start);
                _out.Point(line.End);
                break;
            case RadialGradient radial:
                _out.Byte(1);
                _out.Point(radial.StartCenter);
                _out.Number(radial.StartRadius);
                _out.Point(radial.EndCenter);
                _out.Number(radial.EndRadius);
                break;
            case SweepGradient sweep:
                _out.Byte(2);
                _out.Point(sweep.Center);
                _out.Number(sweep.StartAngle);
                _out.Number(sweep.EndAngle);
                break;
            default:
                throw new NotSupportedException("Unknown gradient.");
        }
    }
}

public sealed partial class PictureLoader
{
    private GeometryPath ReadPath(ref MessageReader input)
    {
        var verbs = input.Count(1);
        var points = input.Int();
        Require(points >= 0 && verbs + 16L * points <= input.Left.Length);
        var bytes = verbs + 16L * points;
        Charge(bytes);
        // Only the two exact arrays survive Build. Allow for the growing lists until it returns.
        _resources.CheckRoom(5 * bytes);
        return input.Path(verbs, points);
    }

    private Stroke ReadStroke(ref MessageReader input) => input.Flag() ? Read<Stroke>(ref input) : ReadLineStyle(ref input);

    private Stroke ReadDashes(ref MessageReader input)
    {
        var style = ReadLineStyle(ref input);
        var count = input.Count(8);
        Require(count > 0);
        Charge(16L * count);
        var dashes = new double[count];
        for (var i = 0; i < count; i++)
        {
            dashes[i] = input.Number();
        }
        return style with { Dashes = dashes };
    }

    private static Stroke ReadLineStyle(ref MessageReader input) => new(input.Number())
    {
        Cap = (LineCap)input.Tag((int)LineCap.Square),
        Join = (LineJoin)input.Tag((int)LineJoin.Bevel),
        MiterLimit = input.Number(),
        DashOffset = input.Number(),
    };

    private Gradient ReadGradient(ref MessageReader input)
    {
        var space = (ColorSpace)input.Tag((int)ColorSpace.Rec2020);
        ColorSpace? gamut = input.Flag() ? (ColorSpace)input.Tag((int)ColorSpace.Rec2020) : null;
        var hue = (HueDirection)input.Tag((int)HueDirection.Decreasing);
        var spread = (GradientSpread)input.Tag((int)GradientSpread.Reflect);
        var separate = input.Flag();
        var matrix = input.Transform();
        var count = input.Count(15);
        Charge(256L * count);
        var stops = new GradientStop[count];
        for (var i = 0; i < count; i++)
        {
            var offset = input.Number();
            var middle = input.OptionalNumber();
            var stop = input.Flag()
                ? new GradientStop(offset, new ColorComponents((ColorSpace)input.Tag((int)ColorSpace.Rec2020),
                    input.OptionalNumber(), input.OptionalNumber(), input.OptionalNumber(), input.OptionalNumber()))
                : new GradientStop(offset, input.Color());
            stops[i] = stop with { MiddleOffset = middle };
        }
        return input.Tag(2) switch
        {
            0 => new LinearGradient(input.Point(), input.Point(), stops)
                { Interpolation = space, Gamut = gamut, HueDirection = hue, Spread = spread, IsAlphaSeparate = separate, Transform = matrix },
            1 => new RadialGradient(input.Point(), input.Number(), input.Point(), input.Number(), stops)
                { Interpolation = space, Gamut = gamut, HueDirection = hue, Spread = spread, IsAlphaSeparate = separate, Transform = matrix },
            _ => new SweepGradient(input.Point(), input.Number(), input.Number(), stops)
                { Interpolation = space, Gamut = gamut, HueDirection = hue, Spread = spread, IsAlphaSeparate = separate, Transform = matrix },
        };
    }
}

internal partial class MessageWriter
{
    internal void Path(GeometryPath path)
    {
        Int(path.Verbs.Length);
        Int(path.Points.Length);
        Bytes(MemoryMarshal.AsBytes(path.Verbs));
        foreach (var point in path.Points)
        {
            Point(point);
        }
    }
}

internal ref partial struct MessageReader
{
    internal GeometryPath Path(int verbs, int points)
    {
        var steps = Take(verbs);
        var coordinates = new MessageReader(Take(checked(points * 16)));
        var builder = new PathBuilder();
        var open = false;
        foreach (var step in steps)
        {
            Require(open || step == (byte)PathVerb.Move);
            switch ((PathVerb)step)
            {
                case PathVerb.Move:
                    builder.MoveTo(coordinates.Point());
                    open = true;
                    break;
                case PathVerb.Line:
                    builder.LineTo(coordinates.Point());
                    break;
                case PathVerb.Quadratic:
                    builder.QuadraticTo(coordinates.Point(), coordinates.Point());
                    break;
                case PathVerb.Cubic:
                    builder.CubicTo(coordinates.Point(), coordinates.Point(), coordinates.Point());
                    break;
                case PathVerb.Close:
                    builder.Close();
                    open = false;
                    break;
                default:
                    throw new InvalidDataException("Unknown path verb.");
            }
        }
        Require(coordinates.Left.IsEmpty);
        var result = builder.Build();
        Require(result.Verbs.Length == steps.Length);
        return result;
    }
}
