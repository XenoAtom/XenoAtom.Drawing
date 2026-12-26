// A pass of the graph of a filter that changes each pixel for itself, or mixes the ones of two pictures. The files with images include it.
#include "Shared.glsl"

layout(location = 0) flat in vec4 InColor;

layout(location = 0) out vec4 OutColor;

#include "Paint.glsl"

// The picture of the second read. The first one is among the images. So this also works without an array of textures.
layout(set = 2, binding = 0) uniform texture2D SecondPicture;

// The operations of FilterOperation.
const uint OperationRead = 0;
const uint OperationMatrix = 1;
const uint OperationEncode = 2;
const uint OperationDecode = 3;
const uint OperationTint = 4;
const uint OperationOver = 5;
const uint OperationClamp = 6;
const uint OperationRepeat = 7;
const uint OperationMirror = 8;

// The pixel whose color this one gets.
vec2 Place;

// The same as FilterTiles.GetPixel. The area has whole pixels, so the center of one stays a center.
vec2 GetPlaceInArea(vec4 area, uint operation)
{
    vec2 size = area.zw - area.xy, place = Place - area.xy;
    if (operation == OperationClamp)
    {
        return area.xy + clamp(place, vec2(0.5), size - 0.5);
    }
    vec2 period = operation == OperationMirror ? 2 * size : size;
    place -= floor(place / period) * period;
    return area.xy + min(place, 2 * size - place);
}

// The same as ReadLayer and ReadPixel for one of the two pictures.
vec4 ReadPicture(bool isSecond, Filter layer, vec2 place)
{
    place = clamp(place + layer.Step * (0.25 / PlacesPerPixel), layer.Limits.xy, layer.Limits.zw);
    return isSecond ? textureLod(sampler2D(SecondPicture, ImageSampler), place / textureSize(SecondPicture, 0), 0)
        : textureLod(SAMPLED_TEXTURE(layer.Texture), place / textureSize(TEXTURE(layer.Texture), 0), 0);
}

vec4 ReadPixelOfPicture(bool isSecond, Filter layer, vec2 place)
{
    ivec2 pixel = ivec2(clamp(place, layer.Limits.xy, layer.Limits.zw));
    return isSecond ? texelFetch(SecondPicture, pixel, 0) : texelFetch(TEXTURE(layer.Texture), pixel, 0);
}

// In each direction, a picture can be moved by a part of a pixel, or be halved. Then the spline of GetBlurredColor makes it smooth.
vec4 GetPicture(bool isSecond, Filter layer)
{
    vec2 place = Place * layer.Scale + layer.Offset;
    if (layer.Step == vec2(0))
    {
        return ReadPixelOfPicture(isSecond, layer, place);
    }
    vec2 isHalved = vec2(notEqual(layer.Scale, vec2(1)));
    if (isHalved == vec2(0))
    {
        return ReadPicture(isSecond, layer, place);
    }
    vec2 near, far, high;
    GetSpline(place, isHalved, near, far, high);
    return MixColors(
        MixColors(ReadPicture(isSecond, layer, near), ReadPicture(isSecond, layer, vec2(far.x, near.y)), high.x),
        MixColors(ReadPicture(isSecond, layer, vec2(near.x, far.y)), ReadPicture(isSecond, layer, far), high.x), high.y);
}

vec4 ConvertColor(vec4 color, bool isEncoded)
{
    vec3 light = color.a < MinAlpha ? vec3(0) : color.rgb / color.a;
    return vec4((isEncoded ? Encode(light) : Decode(light)) * color.a, color.a);
}

void main()
{
    uint index = uint(InColor.x), first = Filters[index].FirstStop, end = first + Filters[index].Count;

    // The last color, and the one before it. A program never needs more.
    vec4 color = vec4(0), below = vec4(0);
    Place = gl_FragCoord.xy;
    for (uint i = first; i < end; i++)
    {
        vec4 numbers = Stops[i].Color;
        switch (uint(Stops[i].Offset))
        {
            case OperationRead:
                below = color;
                color = numbers.x < 2 ? GetPicture(numbers.x == 1, Filters[index + uint(numbers.x)]) : vec4(0);
                break;
            case OperationMatrix:
                color = ApplyMatrix(color, i, true);
                i += 4;
                break;
            case OperationEncode:
                color = ConvertColor(color, true);
                break;
            case OperationDecode:
                color = ConvertColor(color, false);
                break;
            case OperationTint:
                color = numbers * color.a;
                break;
            case OperationOver:
                color += below * (1 - color.a);
                break;
            case OperationClamp:
            case OperationRepeat:
            case OperationMirror:
                Place = GetPlaceInArea(numbers, uint(Stops[i].Offset));
                break;
        }
    }
    OutColor = RoundTo16Bits(color);
}
