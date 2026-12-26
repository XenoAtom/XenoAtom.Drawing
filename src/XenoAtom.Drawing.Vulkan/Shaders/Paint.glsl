// The colors of paints that are not one color. Who includes this file includes Shared.glsl first.
#include "Srgb.glsl"
#include "Shadow.glsl"

// The kind of a paint: the lowest 8 bits of its flags.
const uint PaintLinearGradient = 0;
const uint PaintLinearStops = 1;
const uint PaintRadialStops = 2;
const uint PaintSweepStops = 3;
const uint PaintShadow = 4;
const uint PaintInnerShadow = 5;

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
const uint TargetDithered8 = 4; // The final target has 8 bits, and slow gradients would have bands
const uint TargetDithered10 = 8;

// Paint.MinAlpha: below, a GPU can take a number as 0, or get infinity when it divides by it.
const float MinAlpha = 1.17549435e-38;

struct Paint
{
    vec4 Matrix; // From pixels to the space of the paint: the two columns
    vec2 Offset; // What the matrix adds
    uint Flags;
    uint FirstStop;
    vec4 Start;  // The first color in its space, multiplied by its alpha. With stops, the numbers of the geometry. For a shadow, what the target gets
    vec4 End;    // The last color. With stops, their number. For a shadow, half of its size
};

struct GradientStop
{
    vec4 Color; // As the colors of a paint
    float Offset;
};

layout(set = 0, binding = 6, std430) readonly buffer PaintBuffer { Paint Paints[]; };
layout(set = 0, binding = 7, std430) readonly buffer StopBuffer { GradientStop Stops[]; };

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

// An ordered pattern of 8 x 8 pixels with the numbers from -63/128 to 63/128, each once.
float GetPattern(uvec2 pixel)
{
    uint x = pixel.x, y = pixel.x ^ pixel.y;
    uint order = (y & 1u) << 5 | (x & 1u) << 4 | (y & 2u) << 2 | (x & 2u) << 1 | (y & 4u) >> 1 | (x & 4u) >> 2;
    return (float(order) - 31.5) / 64;
}

// Moves a color, multiplied by its alpha, by less than half a step of the final target. So a slow gradient has a pattern there and no bands.
vec4 AddPattern(vec4 color, uint target)
{
    float pattern = GetPattern(uvec2(gl_FragCoord.xy)) / ((target & TargetDithered8) != 0 ? 255 : 1023);

    // The steps are equal for the numbers of sRGB. In light, a step is the derivative of Decode: at the color itself, and at the color over white.
    float largest = max(max(color.r, color.g), color.b);
    vec4 steps = vec4(1);
    if ((target & TargetEncoded) == 0)
    {
        steps = max(vec4(1 / 12.92), 2.275 * pow(vec4(color.rgb, largest + (1 - color.a)), vec4(0.58333333)));
    }
    vec3 light = color.rgb + pattern * steps.rgb;

    // What is below has larger steps if it is brighter, and black has nothing to take away. The part that is missing goes into the alpha. It is
    // never too much, whatever is below.
    float below = 1 - color.a + pattern * (steps.a - max(max(steps.r, steps.g), steps.b)) + min(min(min(light.r, light.g), light.b), 0);
    return vec4(clamp(light, 0, 1), clamp(1 - below, 0, 1));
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

// The place of a point between two circles: the largest one whose circle goes through the point. Returns whether there is one.
// The first center is (0, 0), the second one (length, 0), and both radii differ by growth. The factor is length^2 - growth^2.
bool GetPlaceBetweenCircles(vec2 point, vec4 circles, out float place)
{
    float way = circles.x, growth = circles.y, radius = circles.z, factor = circles.w;
    point = clamp(point, -1e15, 1e15); // Its square is no infinity

    // factor * place^2 - 2 * middle * place + rest = 0. This form of the discriminant loses no digits.
    float middle = point.x * way + radius * growth, rest = dot(point, point) - radius * radius;
    if (factor == 0 && middle == 0)
    {
        // The circles touch in one point, and this is the line across it. The point itself is on all of them.
        place = growth > 0 ? 1 : -radius / growth;
        return point.y == 0;
    }
    float discriminant = growth * point.x + way * radius;
    discriminant = discriminant * discriminant - factor * point.y * point.y;
    if (discriminant < 0)
    {
        return false;
    }
    float root = sqrt(discriminant), sum = middle < 0 ? middle - root : middle + root;
    float second = sum != 0 ? rest / sum : 0, first = factor != 0 ? sum / factor : second;
    float large = max(first, second), small = min(first, second);
    if (factor < 0)
    {
        place = growth > 0 ? large : small; // One circle is in the other, so only one of both radii is positive
        return true;
    }
    place = radius + growth * large >= 0 ? large : small;
    return radius + growth * place >= 0;
}

// The color of a gradient with stops, at a place that already repeats. Returns also whether the color changes there.
vec4 GetColorOfStops(uint first, uint count, float place, out bool isChanging)
{
    // The first stop behind the place
    uint low = 0, high = count;
    while (low < high)
    {
        uint middle = (low + high) >> 1;
        if (Stops[first + middle].Offset > place)
        {
            high = middle;
        }
        else
        {
            low = middle + 1;
        }
    }
    isChanging = false;
    if (low == 0 || low == count)
    {
        return Stops[first + (low == 0 ? 0 : count - 1)].Color;
    }
    GradientStop from = Stops[first + low - 1], to = Stops[first + low];
    isChanging = from.Color != to.Color;
    return mix(from.Color, to.Color, (place - from.Offset) / (to.Offset - from.Offset));
}

// Whether the draws can have an effect: a shadow, or a layer with a filter. The code for it would make all other shapes slower, so effects have a pipeline
// of their own.
layout(constant_id = 2) const bool HasEffects = true;

// The color of a pixel of the target, multiplied by its alpha. Returns also whether it is a part of a gradient whose color changes.
vec4 GetColorOfPaint(Paint paint, vec2 pixel, out bool isChanging)
{
    isChanging = false;
    vec2 position = mat2(paint.Matrix.xy, paint.Matrix.zw) * pixel + paint.Offset;
    uint kind = paint.Flags & 0xFFu, spread = (paint.Flags >> 8) & 0xFu;
    if (HasEffects && kind >= PaintShadow)
    {
        float share = GetShadow(position, paint.End.xy, Stops[paint.FirstStop].Color, Stops[paint.FirstStop + 1].Color);
        isChanging = share > 0 && share < 1;
        return paint.Start * (kind == PaintInnerShadow ? 1 - share : share);
    }
    float place = position.x;
    if (kind == PaintLinearGradient)
    {
        place = GetPlaceInGradient(place, spread);
        isChanging = place > 0 && place < 1 && paint.Start != paint.End;
        return ToTarget(mix(paint.Start, paint.End, place), paint.Flags);
    }
    if (kind == PaintRadialStops)
    {
        if (!GetPlaceBetweenCircles(position, paint.Start, place))
        {
            return vec4(0);
        }
    }
    else if (kind == PaintSweepStops)
    {
        float turns = position == vec2(0) ? 0 : atan(position.y, position.x) * 0.15915494;
        place = (turns < 0 ? turns + 1 : turns) * paint.Start.x + paint.Start.y;
    }
    // Two stops at the start are a hard change there, which a place before it must not see.
    place = spread == SpreadPad ? place : GetPlaceInGradient(place, spread);
    return ToTarget(GetColorOfStops(paint.FirstStop, uint(paint.End.x), place, isChanging), paint.Flags);
}

// Whether a paint of the frame is not one color. Without this constant, all other pixels would take 1 to 5 % longer.
layout(constant_id = 0) const bool HasPaints = true;

#ifdef HAS_IMAGES
#include "Image.glsl"
#include "Filter.glsl"

vec4 GetColorOfImage(uint index, uint kind, vec2 pixel)
{
    if (HasEffects && kind == PaintFilteredLayer)
    {
        return GetColorOfFilter(Filters[index], pixel);
    }
    if (kind == PaintLayer)
    {
        return texelFetch(TEXTURE(Images[index].Texture), ivec2(gl_FragCoord.xy + Images[index].Offset), 0);
    }
    if (kind == PaintImageInParts)
    {
        // The part in which the middle of the pixel is.
        Paint parts = Paints[index];
        vec2 position = mat2(parts.Matrix.xy, parts.Matrix.zw) * pixel + parts.Offset;
        uvec2 part = uvec2(greaterThanEqual(position, parts.Start.xy)) + uvec2(greaterThanEqual(position, parts.Start.zw));
#ifdef IS_AREA
        // Not the variable of all other images: with it, the compiler thinks that each pixel of an area can have another image, and reads it for each one.
        uint indexOfPart = parts.FirstStop + part.x + part.y * 3;
        return ToTarget(ReadImage(Images[indexOfPart], pixel), Images[indexOfPart].Flags);
#else
        index = parts.FirstStop + part.x + part.y * 3;
#endif
    }
    return ToTarget(ReadImage(Images[index], pixel), Images[index].Flags);
}
#endif

// The color of a draw, or the one of its paint at this pixel. Only in a fragment shader.
vec4 GetColor(vec4 color)
{
    if (!(HasPaints && color.a < 0))
    {
        return color;
    }
    uint index = uint(color.x), target = Paints[index].Flags >> 16;
    vec2 pixel = gl_FragCoord.xy - color.yz; // In the page of a layer, the target is somewhere else
#ifdef HAS_IMAGES
    uint kind = Paints[index].Flags & 0xFFu;
    if (kind >= PaintImage)
    {
        vec4 image = GetColorOfImage(index, kind, pixel) * -color.a;

        // With kind >= PaintLayer, plain layers took 10 % more time on a Mac: the compiler must see that the code above has asked the same.
        bool isLayer = kind == PaintLayer || (HasEffects && kind == PaintFilteredLayer);
        return isLayer && image.a > 0 && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(image, target) : image;
    }
#endif
    Paint paint = Paints[index];
    bool isChanging;
    vec4 result = GetColorOfPaint(paint, pixel, isChanging) * -color.a;
    return isChanging && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(result, target) : result;
}
