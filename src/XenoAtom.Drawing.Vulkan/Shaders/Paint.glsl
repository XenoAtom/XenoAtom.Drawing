// The colors of paints that are not one color. Who includes this file includes Shared.glsl first.
#include "Srgb.glsl"
#include "Rounding.glsl"
#include "Shadow.glsl"

// The kind of a paint: the lowest 8 bits of its flags.
const uint PaintLinearStops = 1;
const uint PaintCircleStops = 2; // Both circles have the same center
const uint PaintRadialStops = 3;
const uint PaintSweepStops = 4;
const uint PaintShadow = 5;
const uint PaintInnerShadow = 6;

// What is outside of a gradient: the next 4 bits.
const uint SpreadPad = 0;
const uint SpreadRepeat = 1;
const uint SpreadReflect = 2;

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
    vec4 Start;  // The numbers of the geometry. For a shadow, what the target gets
    vec4 End;    // How many pieces the gradient has. For a shadow, half of its size
};

struct GradientStop
{
    vec4 Color; // The numbers of a shadow or a filter
    float Offset;
};

layout(set = 0, binding = 6, std430) readonly buffer PaintBuffer { Paint Paints[]; };
layout(set = 0, binding = 7, std430) readonly buffer StopBuffer { GradientStop Stops[]; };

// The same buffer. GradientPieces.WriteRecords writes the pieces of a gradient, and says what is before them. A piece has 4 vectors: see GradientPiece.
layout(set = 0, binding = 7, std430) readonly buffer PieceBuffer { vec4 Pieces[]; };
const uint VectorsOfStop = 2;
const uint VectorsOfPiece = 4;
const uint MaxComparedPieces = 8; // More have a table
const uint CellsOfTable = 256;
const uint VectorsOfTable = 66;

// Whether the draws can have a rare paint: GpuPaint.IsRare. The code for these made all others slower: an area with an image took 68 to 78 % longer with it.
layout(constant_id = 4) const bool HasRarePaints = true;

// What the numbers of the target are, if the pipeline knows it:
// 0: linear clipped, 1: encoded sRGB clipped, 2: per-paint linear/sRGB, 3: linear unclipped, 4: encoded sRGB unclipped,
// 5: encoded Display P3 clipped, 6: encoded Display P3 unclipped, 7: per-paint encoded Display P3.
layout(constant_id = 5) const uint KnownTarget = 2;

bool IsEncoded(uint target)
{
    return KnownTarget == 2 ? (target & TargetEncoded) != 0 : (KnownTarget != 0 && KnownTarget != 3);
}

bool IsClipped(uint target)
{
    return (KnownTarget == 2 || KnownTarget == 7) ? (target & TargetClipped) != 0 : (KnownTarget < 2 || KnownTarget == 5);
}

bool IsDisplayP3()
{
    return KnownTarget >= 5;
}

// What the target gets for the color of an image in linear light. Both are multiplied by the alpha.
vec4 ToTarget(vec4 color, uint flags)
{
    // Only an image with an extended range, which is rare, has colors to cut off.
    uint target = flags >> 16;
    bool isEncoded = IsEncoded(target), isClipped = HasRarePaints && (target & TargetClipped) != 0;
    if (!isEncoded && !isClipped)
    {
        return color;
    }
    if (color.a < MinAlpha)
    {
        return vec4(0);
    }
    if (!isEncoded)
    {
        // Clip the products directly. Dividing by alpha and multiplying back can put
        // saturated red and alpha on opposite sides of a half-float tie in a layer.
        return vec4(clamp(color.rgb, 0, color.a), color.a);
    }
    precise vec3 light = color.rgb * Reciprocal(color.a);
    // The common pipeline only reads nonnegative sRGB texels with nearest or linear filtering.
    light = !HasRarePaints && !IsDisplayP3() ? EncodePositive(light) : Encode(light);
    // Encode(1) can round down. Keep saturated products exact even for sRGB images
    // that need no clipping. On a float target brighter components must survive.
    bvec3 saturated = isClipped ? greaterThanEqual(color.rgb, vec3(color.a)) : equal(color.rgb, vec3(color.a));
    light = mix(isClipped ? clamp(light, 0, 1) : light, vec3(1), saturated);
    precise vec3 product = light * color.a;
    return vec4(product, color.a);
}

// An ordered pattern of 8 x 8 pixels with the numbers from -63/128 to 63/128, each once. The bits of the order are the lowest ones of x and of x ^ y, in
// turns, and the last one is the most important. The multiplication brings the three of both numbers to their places at once.
float GetPattern(uvec2 pixel)
{
    uint bits = (((pixel.x & 7u) | ((pixel.x ^ pixel.y) & 7u) << 16) * 73u) & (84u | 84u << 16);
    uint order = ((bits | (bits >> 15)) >> 2) & 63u;
    return (float(order) - 31.5) / 64;
}

// How much a step of the final target is at a color, multiplied by its alpha: red, green, blue, and how much more it is at the color over white.
vec4 GetSteps(vec4 color, uint target)
{
    // The steps are equal for the numbers of sRGB. In light, a step is the derivative of Decode. This formula is less than 2 % wrong: GradientPieces.GetStep.
    if (IsEncoded(target))
    {
        return vec4(1, 1, 1, 0);
    }
    precise vec4 light = vec4(color.rgb, max(max(color.r, color.g), color.b) + (1 - color.a));
    if (!IsClipped(target))
    {
        light = max(light, vec4(0));
    }
    precise vec4 steps = max(MultiplyAdd(vec4(1.7308), sqrt(light), MultiplyAdd(vec4(0.6061), light, vec4(-0.0214))), vec4(1 / 12.92));
    steps.a -= max(max(steps.r, steps.g), steps.b);
    return steps;
}

// Moves a color, multiplied by its alpha, by less than half a step of the final target. So a slow gradient has a pattern there and no bands.
vec4 AddPattern(vec4 color, uint target)
{
    vec4 steps = GetSteps(color, target);
    precise float pattern = GetPattern(uvec2(gl_FragCoord.xy)) * ((target & TargetDithered8) != 0 ? 1.0 / 255 : 1.0 / 1023);
    precise vec3 light = MultiplyAdd(vec3(pattern), steps.rgb, color.rgb);
    if (IsClipped(target))
    {
        // What is below has larger steps if it is brighter, and black has nothing to take away. The part that is missing goes into the alpha. It is
        // never too much, whatever is below.
        precise float below = MultiplyAdd(pattern, steps.a, 1 - color.a) + min(min(min(light.r, light.g), light.b), 0);
        precise float alpha = clamp(1 - below, 0, 1);
        return vec4(clamp(light, 0, 1), alpha);
    }
    return vec4(light, clamp(MultiplyAdd(-pattern, steps.a, color.a), 0, 1));
}

// Where a place of a gradient is between its start (0) and its end (1).
float GetPlaceInGradient(float place, uint spread)
{
    if (spread == SpreadRepeat)
    {
        precise float repeated = place > 0 ? place - ceil(place) + 1 : place - floor(place); // At each end, the last color wins over the first one
        return repeated;
    }
    precise float result = clamp(spread == SpreadReflect ? abs(place - 2 * round(place * 0.5)) : place, 0, 1);
    return result;
}

// A zero radius still has a color. Like GradientKernels, round the product before the sum:
// 1 - 0.1 * 10 in floats can otherwise become negative.
bool HasRadius(float radius, float growth, float place)
{
    precise float value = radius + growth * place;
    return value >= 0;
}

// The place of a point between two circles: the largest one whose circle goes through the point. Returns whether there is one.
// The first center is (0, 0), the second one (length, 0), and both radii differ by growth. The factor is length^2 - growth^2.
bool GetPlaceBetweenCircles(vec2 point, vec4 circles, precise out float place)
{
    float way = circles.x, growth = circles.y, radius = circles.z, factor = circles.w;
    point = clamp(point, -1e15, 1e15); // Its square is no infinity

    // First reject the pixels outside the cone. Most of a large area can be empty.
    // Even for touching circles (factor zero) the discriminant here is nonnegative.
    precise float atCenter = growth * point.x + way * radius;
    if (factor > 0 && point.y == 0 && atCenter == 0)
    {
        // At the tip both roots coincide. The distance between the centers is normalized to one.
        // Solving the quadratic can put both roots a step beyond the last circle.
        place = point.x;
        return true;
    }
    // At a tangent both squares must round before the subtraction.
    precise float discriminant = atCenter * atCenter - factor * point.y * point.y;
    if (discriminant < 0)
    {
        return false;
    }

    // factor * place^2 - 2 * middle * place + rest = 0.
    // Keep the separate products of GradientKernels. A zero decides whether there is a
    // circle, and a different last bit of a root can select a different stop.
    precise float middle = point.x * way + radius * growth;
    precise float rest = point.x * point.x + point.y * point.y - radius * radius;
    if (factor == 0 && middle == 0)
    {
        // The circles touch in one point, and this is the line across it. The point itself is on all of them.
        place = growth > 0 ? 1 : -radius / growth;
        return point.y == 0;
    }
    precise float root = sqrt(discriminant), sum = middle < 0 ? middle - root : middle + root;
    precise float second = sum != 0 ? rest / sum : 0;
    precise float first = factor != 0 ? sum / factor : second;
    float large = max(first, second), small = min(first, second);
    if (factor < 0)
    {
        // At the tip of nested circles the two roots can round to opposite sides of a
        // repeated stop. Compare both rounded roots as GradientKernels does.
        place = growth > 0 ? large : small;
        return true;
    }
    place = HasRadius(radius, growth, large) ? large : small;
    return HasRadius(radius, growth, place);
}

// The angle of a point around (0, 0) in turns, from 0 to 1, clockwise from the axis of x. The polynomial is the angle up to 45 degrees, with an error of 6e-8
// turns. The one of atan can be larger, and is another one on each GPU.
float GetTurns(vec2 point)
{
    vec2 size = min(abs(point), 1e30);
    float small = min(size.x, size.y), large = max(size.x, size.y), reciprocal = Reciprocal(large);
    // All pixels on a ray need the same ratio, for example x = 1 and x = 41. Else a hard stop can split the ray.
    precise float estimate = small * reciprocal;
    precise float ratio = large > 1e-30 ? CorrectQuotient(estimate, small, large, reciprocal) : 0;
    precise float square = ratio * ratio;
    precise float turns = MultiplyAdd(0.00108412905, square, -0.00534827333);
    turns = MultiplyAdd(turns, square, 0.012672496);
    turns = MultiplyAdd(turns, square, -0.0210615154);
    turns = MultiplyAdd(turns, square, 0.0315251169);
    turns = MultiplyAdd(turns, square, -0.0530262381);
    turns = MultiplyAdd(turns, square, 0.159154324) * ratio;
    turns = size.y > size.x ? 0.25 - turns : turns;
    turns = point.x < 0 ? 0.5 - turns : turns;
    turns = point.y < 0 ? 1 - turns : turns;
    return turns;
}

// Whether all gradients of a draw call have one piece, as most with two stops. A large area knows it, and then there is no search.
layout(constant_id = 3) const bool HasOnePiece = false;

// The first vector of the piece for a place: the last one that begins there or before, or else the first one.
uint FindPiece(uint first, uint count, float place)
{
    if (HasOnePiece || count == 1)
    {
        return first;
    }
    if (count <= MaxComparedPieces)
    {
        vec4 isBehind = vec4(greaterThanEqual(vec4(place), Pieces[first])) + vec4(greaterThanEqual(vec4(place), Pieces[first + 1]));
        return first + 2 + min(uint(dot(isBehind, vec4(1))), count - 1) * VectorsOfPiece;
    }
    uint low = 0, high = uint(Pieces[first].x), pieces = first + VectorsOfTable; // The table is for 0 to 1, but stops can be before and after it
    if (place >= 0)
    {
        uint cell = uint(min(place * CellsOfTable, CellsOfTable - 1));
        low = uint(Pieces[first + (cell >> 2)][cell & 3u]);
        high = place < 1 ? uint(Pieces[first + ((cell + 1) >> 2)][(cell + 1) & 3u]) : count - 1;
    }
    while (low < high)
    {
        uint middle = (low + high + 1) >> 1;
        if (Pieces[pieces + middle * VectorsOfPiece + 2].w <= place)
        {
            low = middle;
        }
        else
        {
            high = middle - 1;
        }
    }
    return pieces + low * VectorsOfPiece;
}

// Whether the draws can have an effect: a shadow, or a layer with a filter. The code for it would make all other shapes slower, so effects have a pipeline
// of their own.
layout(constant_id = 2) const bool HasEffects = true;

// The place of a pixel in the space of a paint.
vec2 GetPosition(Paint paint, vec2 pixel)
{
    // Match GradientKernels and ImageSampler. Adding the offset before both products have
    // rounded can move a pixel across a repeated stop, a sweep's start ray or a tile boundary.
    precise vec2 position = paint.Matrix.xy * pixel.x + paint.Matrix.zw * pixel.y + paint.Offset;
    return position;
}

// What the target gets for a gradient, multiplied by its alpha and by an opacity.
vec4 GetColorOfGradient(Paint paint, uint kind, vec2 pixel, float opacity)
{
    vec2 position = GetPosition(paint, pixel);
    precise float place = position.x;
    if (kind == PaintCircleStops)
    {
        vec2 point = clamp(position, -1e15, 1e15);
        precise float squared = point.x * point.x + point.y * point.y;
        place = sqrt(squared) * paint.Start.x + paint.Start.y;
    }
    else if (HasRarePaints && kind == PaintRadialStops)
    {
        if (!GetPlaceBetweenCircles(position, paint.Start, place))
        {
            return vec4(0);
        }
    }
    else if (kind == PaintSweepStops)
    {
        place = GetTurns(position) * paint.Start.x + paint.Start.y;
    }
    uint spread = HasRarePaints ? (paint.Flags >> 8) & 0xFu : SpreadPad, target = paint.Flags >> 16;

    // Two stops at the start are a hard change there, which a place before it must not see.
    place = spread == SpreadPad ? place : GetPlaceInGradient(place, spread);

    uint piece = FindPiece(paint.FirstStop * VectorsOfStop, uint(paint.End.x), place);
    vec4 color0 = Pieces[piece], color1 = Pieces[piece + 1], color2 = Pieces[piece + 2], color3 = Pieces[piece + 3];
    precise float share = (place - color2.w) * color3.w;
    share = share > 0 ? min(share, 1) : 0; // Also if it is no number
    precise vec3 slope = MultiplyAdd(MultiplyAdd(color3.rgb, vec3(share), color2.rgb), vec3(share), color1.rgb);
    precise vec4 color = MultiplyAdd(vec4(slope, color1.a), vec4(share), color0);
    if (IsClipped(target))
    {
        color.rgb = clamp(color.rgb, 0, color.a);
    }
    color *= opacity;

    // At 0 and 1, the color does not change any more, or another piece begins.
    return share > 0 && share < 1 && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(color, target) : color;
}

// What the target gets for a shadow, multiplied by its alpha and by an opacity.
vec4 GetColorOfShadow(Paint paint, uint kind, vec2 pixel, float opacity)
{
    uint target = paint.Flags >> 16;
    float share = GetShadow(GetPosition(paint, pixel), paint.End.xy, Stops[paint.FirstStop].Color, Stops[paint.FirstStop + 1].Color);
    precise vec4 color = paint.Start * (kind == PaintInnerShadow ? 1 - share : share) * opacity;
    return share > 0 && share < 1 && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(color, target) : color;
}

// Whether a paint of the frame is not one color. Without this constant, a pixel of one color would take 8 % longer.
layout(constant_id = 0) const bool HasPaints = true;

// The kind of all paints of a draw call, if the pipeline is only for this one, or 0.
layout(constant_id = 6) const uint KnownKind = 0;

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
    if (HasRarePaints && kind == PaintImageInParts)
    {
        // The part in which the middle of the pixel is.
        Paint parts = Paints[index];
        vec2 position = GetPosition(parts, pixel);
        uvec2 part = uvec2(greaterThanEqual(position, parts.Start.xy)) + uvec2(greaterThanEqual(position, parts.Start.zw));
#ifdef IS_AREA
        // Not the variable of all other images: with it, the compiler thinks that each pixel of an area can have another image, and reads it for each one.
        uint indexOfPart = parts.FirstStop + part.x + part.y * 3;
        return GetColorOfImage(Images[indexOfPart], pixel);
#else
        index = parts.FirstStop + part.x + part.y * 3;
#endif
    }
    return GetColorOfImage(Images[index], pixel);
}
#endif

// The color of a draw, or the one of its paint at this pixel. Only in a fragment shader.
vec4 GetColor(vec4 color)
{
#ifndef IS_AREA
    // Large areas always have a paint. FrameBuilder.CanBeLargeArea excludes plain colors.
    if (!(HasPaints && color.a < 0))
    {
        return color;
    }
#endif
    uint index = uint(color.x), kind = KnownKind != 0 ? KnownKind : Paints[index].Flags & 0xFFu;
    precise vec2 pixel = gl_FragCoord.xy - color.yz; // In the page of a layer, the target is somewhere else
#ifdef HAS_IMAGES
    if (kind >= PaintImage)
    {
        uint target = Paints[index].Flags >> 16;
        precise vec4 image = GetColorOfImage(index, kind, pixel) * -color.a;

        // With kind >= PaintLayer, plain layers took 10 % more time on a Mac: the compiler must see that the code above has asked the same.
        bool isLayer = kind == PaintLayer || (HasEffects && kind == PaintFilteredLayer);
        return isLayer && image.a > 0 && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(image, target) : image;
    }
#endif
    return HasEffects && kind >= PaintShadow ? GetColorOfShadow(Paints[index], kind, pixel, -color.a) : GetColorOfGradient(Paints[index], kind, pixel, -color.a);
}
