// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using static XenoAtom.Drawing.MessageResources;

namespace XenoAtom.Drawing;

// The only things copied as bytes are pixel rows and UTF-16 code units. No private layouts or padding cross the boundary.
internal partial class MessageWriter
{
    internal IBufferWriter<byte>? Target;

    internal void Byte(byte value)
    {
        if (Target is { } target)
        {
            target.GetSpan(1)[0] = value;
            target.Advance(1);
        }
    }

    internal void Flag(bool value) => Byte(value ? (byte)1 : (byte)0);

    internal void Int(int value)
    {
        if (Target is { } target)
        {
            BinaryPrimitives.WriteInt32LittleEndian(target.GetSpan(4), value);
            target.Advance(4);
        }
    }

    internal void UInt(uint value) => Int(unchecked((int)value));

    internal void Long(long value)
    {
        if (Target is { } target)
        {
            BinaryPrimitives.WriteInt64LittleEndian(target.GetSpan(8), value);
            target.Advance(8);
        }
    }

    internal void Number(double value) => Long(BitConverter.DoubleToInt64Bits(value));

    internal void Float(float value) => Int(BitConverter.SingleToInt32Bits(value));

    internal void Bytes(ReadOnlySpan<byte> values)
    {
        if (Target is { } target)
        {
            target.Write(values);
        }
    }

    internal void Optional(double? value)
    {
        Flag(value.HasValue);
        if (value is { } v)
        {
            Number(v);
        }
    }

    internal void Optional(long? value)
    {
        Flag(value.HasValue);
        if (value is { } v)
        {
            Long(v);
        }
    }

    internal void Point(PointF64 point)
    {
        Number(point.X);
        Number(point.Y);
    }

    internal void Size(SizeF64 size)
    {
        Number(size.Width);
        Number(size.Height);
    }

    internal void Size(Size32 size)
    {
        Int(size.Width);
        Int(size.Height);
    }

    internal void Rect(Rect32 rect)
    {
        Int(rect.Left);
        Int(rect.Top);
        Int(rect.Right);
        Int(rect.Bottom);
    }

    internal void Rect(RectF64 rect)
    {
        Number(rect.Left);
        Number(rect.Top);
        Number(rect.Right);
        Number(rect.Bottom);
    }

    internal void Optional(RectF64? rect)
    {
        Flag(rect.HasValue);
        if (rect is { } r)
        {
            Rect(r);
        }
    }

    internal void Rounded(in RoundedRectF64 r)
    {
        Rect(r.Rect);
        Size(r.TopLeftRadius);
        Size(r.TopRightRadius);
        Size(r.BottomRightRadius);
        Size(r.BottomLeftRadius);
    }

    internal void Transform(in Matrix3x2F64 m)
    {
        if (m.IsIdentity)
        {
            Byte(0);
            return;
        }
        Byte(m.IsTranslation ? (byte)1 : (byte)2);
        if (!m.IsTranslation)
        {
            Number(m.M11);
            Number(m.M12);
            Number(m.M21);
            Number(m.M22);
        }
        Number(m.M31);
        Number(m.M32);
    }

    internal void Vector(Vector4 v)
    {
        Float(v.X);
        Float(v.Y);
        Float(v.Z);
        Float(v.W);
    }

    internal void Color(Color value) => Vector(value.ToLinear());

    internal void Optional(Color? value)
    {
        Flag(value.HasValue);
        if (value is { } color)
        {
            Color(color);
        }
    }

    internal void Matrix(in ColorMatrix matrix)
    {
        Vector(matrix.Red);
        Vector(matrix.Green);
        Vector(matrix.Blue);
        Vector(matrix.Alpha);
        Vector(matrix.Constants);
    }

    internal void Optional(ColorMatrix? value)
    {
        Flag(value.HasValue);
        if (value is { } matrix)
        {
            Matrix(matrix);
        }
    }
}

internal ref partial struct MessageReader(ReadOnlySpan<byte> bytes)
{
    internal ReadOnlySpan<byte> Left = bytes;

    internal ReadOnlySpan<byte> Take(int length)
    {
        Require((uint)length <= (uint)Left.Length);
        var part = Left[..length];
        Left = Left[length..];
        return part;
    }

    internal byte Byte() => Take(1)[0];

    internal byte Tag(int maximum)
    {
        var tag = Byte();
        Require(tag <= maximum);
        return tag;
    }

    internal bool Flag() => Tag(1) != 0;

    internal int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

    internal uint UInt() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));

    internal long Long() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));

    internal int Count(int minimumBytes)
    {
        var count = Int();
        Require((uint)count <= (uint)(Left.Length / minimumBytes));
        return count;
    }

    // Some operands have defined non-finite behavior (for instance an omitted glyph). Validate them as their public constructors do.
    internal double Number() => BitConverter.Int64BitsToDouble(Long());

    internal float Float() => BitConverter.Int32BitsToSingle(Int());

    internal double? OptionalNumber() => Flag() ? Number() : null;

    internal long? OptionalLong() => Flag() ? Long() : null;

    internal PointF64 Point() => new(Number(), Number());

    internal SizeF64 Size() => new(Number(), Number());

    internal Size32 Dimensions()
    {
        var size = new Size32(Int(), Int());
        Require(size.Width > 0 && size.Height > 0);
        return size;
    }

    internal Rect32 Area() => new(Int(), Int(), Int(), Int());

    internal RectF64 Rect() => new(Number(), Number(), Number(), Number());

    internal RectF64? OptionalRect() => Flag() ? Rect() : null;

    internal RoundedRectF64 Rounded() => new(Rect(), Size(), Size(), Size(), Size());

    internal Matrix3x2F64 Transform() => Tag(2) switch
    {
        0 => Matrix3x2F64.Identity,
        1 => Matrix3x2F64.CreateTranslation(Number(), Number()),
        _ => new(Number(), Number(), Number(), Number(), Number(), Number()),
    };

    internal Vector4 Vector() => new(Float(), Float(), Float(), Float());

    internal Color Color() => XenoAtom.Drawing.Color.FromLinear(Vector());

    internal Color? OptionalColor() => Flag() ? Color() : null;

    internal ColorMatrix Matrix() => new(Vector(), Vector(), Vector(), Vector(), Vector());

    internal ColorMatrix? OptionalMatrix() => Flag() ? Matrix() : null;
}
