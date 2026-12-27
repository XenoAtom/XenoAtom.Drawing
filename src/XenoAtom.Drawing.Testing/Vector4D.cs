using System.Numerics;

namespace XenoAtom.Drawing.Testing;

/// <summary>Four numbers of a color.</summary>
public readonly record struct Vector4D(double X, double Y, double Z, double W)
{
    public static implicit operator Vector4D(Vector4 value) => new(value.X, value.Y, value.Z, value.W);

    public static explicit operator Vector4(Vector4D value) => new((float)value.X, (float)value.Y, (float)value.Z, (float)value.W);

    public static Vector4D operator +(Vector4D left, Vector4D right) => new(left.X + right.X, left.Y + right.Y, left.Z + right.Z, left.W + right.W);

    /// <summary>Subtracts the four numbers of the second vector from those of the first.</summary>
    public static Vector4D operator -(Vector4D left, Vector4D right) => left + right * -1;

    public static Vector4D operator *(Vector4D left, double right) => new(left.X * right, left.Y * right, left.Z * right, left.W * right);

    /// <summary>Gets the largest difference between the numbers of two colors.</summary>
    public static double GetError(Vector4D left, Vector4D right)
        => Math.Max(Math.Max(Math.Abs(left.X - right.X), Math.Abs(left.Y - right.Y)), Math.Max(Math.Abs(left.Z - right.Z), Math.Abs(left.W - right.W)));
}
