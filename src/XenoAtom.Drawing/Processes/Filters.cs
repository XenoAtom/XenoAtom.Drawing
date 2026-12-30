// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using static XenoAtom.Drawing.MessageResources;

namespace XenoAtom.Drawing;

internal enum FilterRecord : byte
{
    Source, Blur, DropShadow, Offset, Morphology, ColorMatrix, ColorCurve, Tile, Crop, Flood,
    Noise, Displacement, DiffuseLight, SpecularLight, Blend, Arithmetic, Picture, Merge, Convolution,
}

public sealed partial class PictureWriter
{
    private void WriteFilter(LayerFilter step)
    {
        _out.Optional(step.Region);
        _out.Flag(step.BlendSpace.HasValue);
        if (step.BlendSpace is { } space)
        {
            _out.Byte((byte)space);
        }
        switch (step)
        {
            case BlurFilter s:
                _out.Byte((byte)FilterRecord.Blur);
                _out.Size(s.Blur);
                Ref(s.Input);
                WriteEdges(s.Edges);
                _out.Flag(s.Quality.HasValue);
                if (s.Quality is { } blurQuality)
                {
                    _out.Byte((byte)blurQuality);
                }
                break;
            case DropShadowFilter s:
                _out.Byte((byte)FilterRecord.DropShadow);
                _out.Size(s.Offset);
                _out.Size(s.Blur);
                _out.Color(s.Color);
                Ref(s.Input);
                _out.Flag(s.Quality.HasValue);
                if (s.Quality is { } shadowQuality)
                {
                    _out.Byte((byte)shadowQuality);
                }
                break;
            case OffsetFilter s:
                _out.Byte((byte)FilterRecord.Offset);
                _out.Size(s.Offset);
                Ref(s.Input);
                break;
            case MorphologyFilter s:
                _out.Byte((byte)FilterRecord.Morphology);
                _out.Size(s.Radius);
                Ref(s.Input);
                _out.Flag(s.IsDilation);
                break;
            case ColorMatrixFilter s:
                _out.Byte((byte)FilterRecord.ColorMatrix);
                _out.Matrix(s.Matrix);
                Ref(s.Input);
                break;
            case ColorCurveFilter s:
                _out.Byte((byte)FilterRecord.ColorCurve);
                Ref(s.Input);
                WriteCurve(s.Red);
                WriteCurve(s.Green);
                WriteCurve(s.Blue);
                WriteCurve(s.Alpha);
                break;
            case TileFilter s:
                _out.Byte((byte)FilterRecord.Tile);
                Ref(s.Input);
                break;
            case CropFilter s:
                _out.Byte((byte)FilterRecord.Crop);
                Ref(s.Input);
                break;
            case FloodFilter s:
                _out.Byte((byte)FilterRecord.Flood);
                _out.Color(s.Color);
                break;
            case NoiseFilter s:
                _out.Byte((byte)FilterRecord.Noise);
                _out.Size(s.Frequency);
                _out.Int(s.OctaveCount);
                _out.Int(s.Seed);
                _out.Flag(s.IsFractal);
                _out.Flag(s.IsStitched);
                break;
            case DisplacementFilter s:
                _out.Byte((byte)FilterRecord.Displacement);
                Ref(s.Map);
                _out.Number(s.Scale);
                Ref(s.Input);
                WriteChannel(s.ChannelX);
                WriteChannel(s.ChannelY);
                break;
            case DiffuseLightFilter s:
                _out.Byte((byte)FilterRecord.DiffuseLight);
                WriteLight(s.Light);
                Ref(s.Input);
                _out.Color(s.Color);
                _out.Number(s.SurfaceScale);
                _out.Number(s.Strength);
                break;
            case SpecularLightFilter s:
                _out.Byte((byte)FilterRecord.SpecularLight);
                WriteLight(s.Light);
                Ref(s.Input);
                _out.Color(s.Color);
                _out.Number(s.SurfaceScale);
                _out.Number(s.Strength);
                _out.Number(s.Exponent);
                break;
            case BlendFilter s:
                _out.Byte((byte)FilterRecord.Blend);
                _out.Byte((uint)s.Mode <= (uint)BlendMode.Luminosity ? (byte)s.Mode : (byte)BlendMode.SourceOver);
                Ref(s.Below);
                Ref(s.Input);
                break;
            case ArithmeticFilter s:
                _out.Byte((byte)FilterRecord.Arithmetic);
                _out.Number(s.K1);
                _out.Number(s.K2);
                _out.Number(s.K3);
                _out.Number(s.K4);
                Ref(s.Below);
                Ref(s.Input);
                break;
            case PictureFilter s:
                _out.Byte((byte)FilterRecord.Picture);
                Ref(s.Picture);
                break;
            case MergeFilter s:
                _out.Byte((byte)FilterRecord.Merge);
                WriteInputs(s.Inputs);
                break;
            case ConvolutionFilter s:
                _out.Byte((byte)FilterRecord.Convolution);
                _out.Int(s.Columns);
                _out.Int(s.Rows);
                WriteNumbers(s.Kernel);
                Ref(s.Input);
                _out.Number(s.Divisor);
                _out.Number(s.Bias);
                WriteTarget(s.Target);
                WriteEdges(s.Edges);
                _out.Flag(s.PreservesAlpha);
                break;
            default:
                if (step != LayerFilter.Source)
                {
                    throw new NotSupportedException("Unknown filter.");
                }
                _out.Byte((byte)FilterRecord.Source);
                break;
        }
    }

    private void WriteEdges(ImageTile tile)
        => _out.Byte((uint)tile <= (uint)ImageTile.Mirror ? (byte)tile : (byte)ImageTile.None);

    private void WriteChannel(ColorChannel channel)
        => _out.Byte((uint)channel <= (uint)ColorChannel.Alpha ? (byte)channel : (byte)ColorChannel.Alpha);

    private void WriteInputs(ReadOnlySpan<LayerFilter> inputs)
    {
        Charge(64L * inputs.Length);
        _out.Int(inputs.Length);
        foreach (var filter in inputs)
        {
            Ref(filter);
        }
    }

    private void WriteNumbers(ReadOnlySpan<double> numbers)
    {
        Charge(16L * numbers.Length);
        _out.Int(numbers.Length);
        foreach (var number in numbers)
        {
            _out.Number(number);
        }
    }

    private void WriteTarget(Point32? target)
    {
        _out.Flag(target.HasValue);
        if (target is { } point)
        {
            _out.Int(point.X);
            _out.Int(point.Y);
        }
    }

    private void WriteCurve(ColorCurve curve)
    {
        _out.Byte((byte)curve.Kind);
        switch (curve.Kind)
        {
            case ColorCurveKind.Line or ColorCurveKind.Power:
                _out.Number(curve.Factor);
                if (curve.Kind == ColorCurveKind.Power)
                {
                    _out.Number(curve.Exponent);
                }
                _out.Number(curve.Start);
                break;
            case ColorCurveKind.Table or ColorCurveKind.Steps:
                WriteNumbers(curve.Values);
                break;
        }
    }

    private void WriteLight(LightSource light)
    {
        _out.Byte((byte)light.Kind);
        if (light.Kind == LightSourceKind.Distant)
        {
            _out.Number(light.AzimuthDegrees);
            _out.Number(light.ElevationDegrees);
            return;
        }
        _out.Point(light.Position);
        _out.Number(light.Height);
        if (light.Kind == LightSourceKind.Spot)
        {
            _out.Point(light.Target);
            _out.Number(light.TargetHeight);
            _out.Number(light.Exponent);
            _out.Number(light.ConeDegrees);
        }
    }

    private void WriteChange(in FilterChange change)
    {
        Ref(change.Step);
        _out.Flag(change.IsRegion);
        if (change.IsRegion)
        {
            _out.Rect(change.GetRegion());
            return;
        }
        switch (change.Step)
        {
            case BlurFilter:
                _out.Size(change.GetBlur());
                break;
            case OffsetFilter:
                _out.Size(change.GetOffset());
                break;
            case FloodFilter:
                _out.Color(change.GetColor());
                break;
            case ColorMatrixFilter:
                _out.Matrix(change.GetMatrix());
                break;
            case DropShadowFilter:
                _out.Size(change.GetOffset());
                _out.Size(change.GetBlur());
                _out.Color(change.GetColor());
                break;
            case ArithmeticFilter:
                var (a, b, c, d) = change.GetFactors();
                _out.Number(a);
                _out.Number(b);
                _out.Number(c);
                _out.Number(d);
                break;
            case MorphologyFilter:
                _out.Size(change.GetRadius());
                break;
            case DisplacementFilter:
                _out.Number(change.GetScale());
                break;
            case NoiseFilter:
                _out.Size(change.GetFrequency());
                break;
            case DiffuseLightFilter or SpecularLightFilter:
                WriteLight(change.GetLight());
                break;
            default:
                throw new NotSupportedException("Unknown filter change.");
        }
    }
}

public sealed partial class PictureLoader
{
    private LayerFilter ReadFilter(ref MessageReader input)
    {
        var area = input.OptionalRect();
        BlendSpace? space = input.Flag() ? (BlendSpace)input.Tag((int)BlendSpace.EncodedDisplayP3) : null;
        return (FilterRecord)input.Byte() switch
        {
            FilterRecord.Source when area is null && space is null => LayerFilter.Source,
            FilterRecord.Blur => new BlurFilter(input.Size())
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
                Edges = (ImageTile)input.Tag((int)ImageTile.None),
                Quality = input.Flag() ? (BlurQuality)input.Tag((int)BlurQuality.Fast) : null,
            },
            FilterRecord.DropShadow => new DropShadowFilter(input.Size(), input.Size(), input.Color())
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
                Quality = input.Flag() ? (BlurQuality)input.Tag((int)BlurQuality.Fast) : null,
            },
            FilterRecord.Offset => new OffsetFilter(input.Size())
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
            },
            FilterRecord.Morphology => new MorphologyFilter(input.Size())
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
                IsDilation = input.Flag(),
            },
            FilterRecord.ColorMatrix => new ColorMatrixFilter(input.Matrix())
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
            },
            FilterRecord.ColorCurve => new ColorCurveFilter()
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
                Red = ReadCurve(ref input),
                Green = ReadCurve(ref input),
                Blue = ReadCurve(ref input),
                Alpha = ReadCurve(ref input),
            },
            FilterRecord.Tile => new TileFilter()
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
            },
            FilterRecord.Crop => CreateCropFilter(area, space, Read<LayerFilter>(ref input)),
            FilterRecord.Flood => new FloodFilter(input.Color())
            {
                Region = area, BlendSpace = space,
            },
            FilterRecord.Noise => new NoiseFilter(input.Size())
            {
                Region = area, BlendSpace = space,
                OctaveCount = input.Int(),
                Seed = input.Int(),
                IsFractal = input.Flag(),
                IsStitched = input.Flag(),
            },
            FilterRecord.Displacement => new DisplacementFilter(Read<LayerFilter>(ref input), input.Number())
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
                ChannelX = (ColorChannel)input.Tag((int)ColorChannel.Alpha),
                ChannelY = (ColorChannel)input.Tag((int)ColorChannel.Alpha),
            },
            FilterRecord.DiffuseLight => new DiffuseLightFilter(ReadLight(ref input))
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
                Color = input.Color(),
                SurfaceScale = input.Number(),
                Strength = input.Number(),
            },
            FilterRecord.SpecularLight => new SpecularLightFilter(ReadLight(ref input))
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
                Color = input.Color(),
                SurfaceScale = input.Number(),
                Strength = input.Number(),
                Exponent = input.Number(),
            },
            FilterRecord.Blend => new BlendFilter((BlendMode)input.Tag((int)BlendMode.Luminosity), Read<LayerFilter>(ref input))
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
            },
            FilterRecord.Arithmetic => new ArithmeticFilter(input.Number(), input.Number(), input.Number(), input.Number(), Read<LayerFilter>(ref input))
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
            },
            FilterRecord.Picture => new PictureFilter(Read<Picture>(ref input))
            {
                Region = area, BlendSpace = space,
            },
            FilterRecord.Merge => new MergeFilter(ReadInputs(ref input))
            {
                Region = area, BlendSpace = space,
            },
            FilterRecord.Convolution => new ConvolutionFilter(input.Int(), input.Int(), ReadNumbers(ref input, ConvolutionFilter.MaxSide * ConvolutionFilter.MaxSide))
            {
                Region = area, BlendSpace = space,
                Input = Read<LayerFilter>(ref input),
                Divisor = input.Number(),
                Bias = input.Number(),
                Target = input.Flag() ? new Point32(input.Int(), input.Int()) : null,
                Edges = (ImageTile)input.Tag((int)ImageTile.None),
                PreservesAlpha = input.Flag(),
            },
            _ => throw new InvalidDataException("Unknown filter step."),
        };
    }

    private static CropFilter CreateCropFilter(RectF64? area, BlendSpace? space, LayerFilter input)
    {
        Require(area.HasValue);
        return new CropFilter(area.GetValueOrDefault())
        {
            BlendSpace = space,
            Input = input,
        };
    }

    private LayerFilter[] ReadInputs(ref MessageReader input)
    {
        var count = input.Count(4);
        Require(count <= 1024);
        Charge(64L * count);
        var steps = new LayerFilter[count];
        for (var i = 0; i < steps.Length; i++)
        {
            steps[i] = Read<LayerFilter>(ref input);
        }
        return steps;
    }

    private double[] ReadNumbers(ref MessageReader input, int maximum)
    {
        var count = input.Count(8);
        Require(count <= maximum);
        Charge(16L * count);
        var values = new double[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = input.Number();
        }
        return values;
    }

    private ColorCurve ReadCurve(ref MessageReader input) => (ColorCurveKind)input.Byte() switch
    {
        ColorCurveKind.None => default,
        ColorCurveKind.Line => ColorCurve.CreateLine(input.Number(), input.Number()),
        ColorCurveKind.Power => ColorCurve.CreatePower(input.Number(), input.Number(), input.Number()),
        ColorCurveKind.Table => ColorCurve.CreateTable(ReadNumbers(ref input, ColorCurve.MaxValueCount)),
        ColorCurveKind.Steps => ColorCurve.CreateSteps(ReadNumbers(ref input, ColorCurve.MaxValueCount)),
        _ => throw new InvalidDataException("Unknown color curve."),
    };

    private static LightSource ReadLight(ref MessageReader input) => (LightSourceKind)input.Byte() switch
    {
        LightSourceKind.Distant => LightSource.CreateDistant(input.Number(), input.Number()),
        LightSourceKind.Point => LightSource.CreatePoint(input.Point(), input.Number()),
        LightSourceKind.Spot => LightSource.CreateSpot(input.Point(), input.Number(), input.Point(), input.Number(), input.Number(), input.Number()),
        _ => throw new InvalidDataException("Unknown light."),
    };

    private FilterChange ReadChange(ref MessageReader input)
    {
        var step = Read<LayerFilter>(ref input);
        if (input.Flag())
        {
            return new FilterChange(step, input.Rect());
        }
        return step switch
        {
            BlurFilter s => new(s, input.Size()),
            OffsetFilter s => new(s, input.Size()),
            FloodFilter s => new(s, input.Color()),
            ColorMatrixFilter s => new(s, input.Matrix()),
            DropShadowFilter s => new(s, input.Size(), input.Size(), input.Color()),
            ArithmeticFilter s => new(s, input.Number(), input.Number(), input.Number(), input.Number()),
            MorphologyFilter s => new(s, input.Size()),
            DisplacementFilter s => new(s, input.Number()),
            NoiseFilter s => new(s, input.Size()),
            DiffuseLightFilter s => new(s, ReadLight(ref input)),
            SpecularLightFilter s => new(s, ReadLight(ref input)),
            _ => throw new InvalidDataException("Invalid filter change."),
        };
    }
}
