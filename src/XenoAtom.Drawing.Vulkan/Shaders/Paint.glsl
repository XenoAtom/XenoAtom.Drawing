// The colors of paints that are not one color. Who includes this file includes Shared.glsl first.
#include "Srgb.glsl"

// The kind of a paint: the lowest 8 bits of its flags.
const uint PaintLinearGradient = 0;

// What is outside of a gradient: the next 4 bits.
const uint SpreadPad = 0;
const uint SpreadRepeat = 1;
const uint SpreadReflect = 2;

// The space of the colors: the next 4 bits.
const uint SpaceLinear = 0;
const uint SpaceSrgb = 1;
const uint SpaceOklab = 2;

// What the target gets: the next bits.
const uint TargetEncoded = 1; // The numbers of sRGB, and not linear light
const uint TargetClipped = 2; // Only numbers from 0 to 1

// Paint.MinAlpha: below, a GPU can take a number as 0, or get infinity when it divides by it.
const float MinAlpha = 1.17549435e-38;

struct Paint
{
    vec4 Matrix; // From pixels to the space of the paint: the two columns
    vec2 Offset; // What the matrix adds
    uint Flags;
    uint Reserved;
    vec4 Start;  // The first color in its space, multiplied by its alpha
    vec4 End;    // The last color
};

layout(set = 0, binding = 6, std430) readonly buffer PaintBuffer { Paint Paints[]; };

vec3 FromOklab(vec3 color)
{
    vec3 roots = vec3(
        color.x + 0.39633778 * color.y + 0.21580376 * color.z,
        color.x - 0.10556135 * color.y - 0.06385417 * color.z,
        color.x - 0.08948418 * color.y - 1.2914855 * color.z);
    vec3 cones = roots * roots * roots;
    return vec3(
        4.0767416 * cones.x - 3.3077116 * cones.y + 0.23096990 * cones.z,
        -1.2684380 * cones.x + 2.6097574 * cones.y - 0.34131938 * cones.z,
        -0.0041960761 * cones.x - 0.70341861 * cones.y + 1.7076147 * cones.z);
}

// What the target gets for a color in some space. Both are multiplied by the alpha.
vec4 ToTarget(vec4 color, uint flags)
{
    uint space = (flags >> 12) & 0xFu, target = flags >> 16;
    bool isEncoded = (target & TargetEncoded) != 0, isClipped = (target & TargetClipped) != 0;
    if (space == (isEncoded ? SpaceSrgb : SpaceLinear) && !isClipped)
    {
        return color;
    }
    if (color.a < MinAlpha)
    {
        return vec4(0);
    }
    vec3 light = color.rgb / color.a;
    if (space == SpaceOklab)
    {
        light = FromOklab(light);
    }
    if (isEncoded != (space == SpaceSrgb))
    {
        light = isEncoded ? Encode(light) : Decode(light);
    }
    if (isClipped)
    {
        light = clamp(light, 0, 1);
    }
    return vec4(light * color.a, color.a);
}

// Where a place of a gradient is between its start (0) and its end (1).
float GetPlaceInGradient(float place, uint spread)
{
    if (spread == SpreadRepeat)
    {
        return place > 0 ? place - ceil(place) + 1 : place - floor(place); // At each end, the last color wins over the first one
    }
    return clamp(spread == SpreadReflect ? abs(place - 2 * round(place * 0.5)) : place, 0, 1);
}

// The color of the pixel, multiplied by its alpha. Only in a fragment shader.
vec4 GetColorOfPaint(Paint paint)
{
    vec2 position = mat2(paint.Matrix.xy, paint.Matrix.zw) * gl_FragCoord.xy + paint.Offset;
    vec4 color = mix(paint.Start, paint.End, GetPlaceInGradient(position.x, (paint.Flags >> 8) & 0xFu));
    return ToTarget(color, paint.Flags);
}

// Whether a paint of the frame is not one color. Without this constant, all other pixels would take 1 to 5 % longer.
layout(constant_id = 0) const bool HasPaints = true;

#ifdef HAS_IMAGES
#include "Image.glsl"

vec4 GetColorOfImage(uint index)
{
    if ((Paints[index].Flags & 0xFFu) == PaintImageInParts)
    {
        // The part in which the middle of the pixel is.
        Paint parts = Paints[index];
        vec2 position = mat2(parts.Matrix.xy, parts.Matrix.zw) * gl_FragCoord.xy + parts.Offset;
        uvec2 part = uvec2(greaterThanEqual(position, parts.Start.xy)) + uvec2(greaterThanEqual(position, parts.Start.zw));
        index = parts.Reserved + part.x + part.y * 3;
    }
    return ToTarget(ReadImage(Images[index]), Images[index].Flags);
}
#endif

// The color of a draw, or the one of its paint.
vec4 GetColor(vec4 color)
{
    if (!HasPaints || color.a >= 0)
    {
        return color;
    }
    uint index = uint(color.x);
#ifdef HAS_IMAGES
    if ((Paints[index].Flags & 0xFFu) >= PaintImage)
    {
        return GetColorOfImage(index) * -color.a;
    }
#endif
    return GetColorOfPaint(Paints[index]) * -color.a;
}
