// Reads a finished layer that has a filter. Paint.glsl includes this file after Image.glsl. The structure is the one of GpuFilter.cs.
#include "Rounding.glsl"

// What the last step does with the colors.
const uint FilterMatrix = 1;
const uint FilterOneColor = 2;

// The largest number of a layer.
const float MaxLight = 65504;

struct Filter
{
    vec2 Scale;     // From pixels to the ones that it reads
    vec2 Offset;    // What this adds
    vec2 Step;      // For a step, what the offsets of its taps are multiplied by. For the last one, 1 where the layer has fewer pixels than the target
    uint Flags;
    uint Texture;   // The place in the array
    vec4 Limits;    // The middle of the first and of the last pixel to read. What is beyond them has their color
    uint FirstStop; // For a step, its taps: the offset, and the weight of each of the two places. For the last one, the matrix and the color
    uint Count;     // The number of taps, or 0 for a copy. For the last one, what to do with the colors
    uint Reserved0;
    uint Reserved1;
};

// The filters are among the paints: this is the same buffer.
layout(set = 0, binding = 6, std430) readonly buffer FilterBuffer { Filter Filters[]; };

// The GPU rounds a place between two pixels to 1/256 of one, up or down. All places here are multiples of it, and a little is added, so that a small
// error does not change the result. So a layer has the same colors wherever it is in its page.
const float PlacesPerPixel = 256;

vec4 ReadLayer(Filter layer, vec2 place)
{
    return textureLod(TEXTURE(layer.Texture), (clamp(place, layer.Limits.xy, layer.Limits.zw) + 0.25 / PlacesPerPixel) / textureSize(TEXTURE(layer.Texture), 0), 0);
}

vec2 RoundPlace(vec2 place) { return floor(place * PlacesPerPixel + 0.5) / PlacesPerPixel; }

// One pixel.
vec4 ReadPixel(Filter layer, vec2 place)
{
    return texelFetch(TEXTURE(layer.Texture), ivec2(clamp(place, layer.Limits.xy, layer.Limits.zw)), 0);
}

// A step of a blur: the sum of some places.
vec4 GetColorOfStep(Filter layer)
{
    vec2 place = gl_FragCoord.xy * layer.Scale + layer.Offset;
    if (layer.Count == 0)
    {
        return ReadPixel(layer, place);
    }
    vec4 sum = vec4(0);
    for (uint i = 0; i < layer.Count; i++)
    {
        vec4 tap = Stops[layer.FirstStop + i].Color;
        vec2 offset = tap.xy * layer.Step;
        sum += (ReadLayer(layer, place + offset) + ReadLayer(layer, place - offset)) * tap.z;
    }
    return sum;
}

// Two equal colors give exactly the same one, which mix does not promise.
vec4 MixColors(vec4 first, vec4 second, float share) { return first + (second - first) * share; }

// The finished blur has the size of the target again. A cubic B-spline gives a smooth picture without the small pixels. Two of its four pixels in a
// direction are one read.
vec4 GetBlurredColor(Filter layer)
{
    vec2 place = gl_FragCoord.xy * layer.Scale + layer.Offset;
    if (layer.Step == vec2(0))
    {
        return ReadPixel(layer, place);
    }
    vec2 pixel = floor(place - 0.5), share = place - 0.5 - pixel, rest = 1 - share;
    vec2 first = rest * rest * rest / 6, last = share * share * share / 6;
    vec2 high = (1 + 3 * share * (1 + share * rest)) / 6 + last, low = 1 - high;
    vec2 near = mix(place, pixel + 0.5 - RoundPlace(first / low), layer.Step), far = mix(place, pixel + 1.5 + RoundPlace(last / high), layer.Step);
    return MixColors(
        MixColors(ReadLayer(layer, near), ReadLayer(layer, vec2(far.x, near.y)), high.x),
        MixColors(ReadLayer(layer, vec2(near.x, far.y)), ReadLayer(layer, far), high.x), high.y);
}

vec4 GetColorOfFilter(Filter layer)
{
    vec4 color = GetBlurredColor(layer);
    uint stop = layer.FirstStop;
    if ((layer.Count & FilterMatrix) != 0)
    {
        if (color.a < MinAlpha)
        {
            return vec4(0);
        }
        vec4 light = vec4(color.rgb / color.a, 1);
        float alpha = min(color.a * max(dot(light, Stops[stop + 3].Color), 0), 1);
        light.rgb = vec3(dot(light, Stops[stop].Color), dot(light, Stops[stop + 1].Color), dot(light, Stops[stop + 2].Color));
        bool isClipped = ((layer.Flags >> 16) & TargetClipped) != 0;
        color = vec4(clamp(light.rgb, isClipped ? 0 : -MaxLight, isClipped ? 1 : MaxLight) * alpha, alpha);
        stop += 4;
    }
    if ((layer.Count & FilterOneColor) != 0)
    {
        color = Stops[stop].Color * color.a;
    }

    // Another backdrop can read it again. In the last target, the pattern needs all bits.
    return ((layer.Flags >> 16) & (TargetDithered8 | TargetDithered10)) == 0 ? RoundTo16Bits(color) : color;
}
