#include "ImageJobs.glsl"

// Writes the pixels of bitmaps into a texture, multiplied by their alpha.

// The same numbers as in BitmapFormat and BitmapAlpha. Four bytes with the primaries of Display P3 are written like those of sRGB, and Image.glsl
// converts them.
const uint FormatRgba8 = 0;
const uint FormatBgra8 = 1;
const uint FormatGray8 = 2;
const uint FormatRgb10 = 3;
const uint FormatRgbaF16 = 4;
const uint AlphaOpaque = 0;
const uint AlphaStraight = 1;
const uint AlphaPremultipliedEncoded = 3;

layout(set = 0, binding = 3, std430) readonly buffer PixelBuffer { uint Pixels[]; };

#ifndef IS_ENCODED
// Two numbers with 16 bits. One that is infinite becomes the largest one, and one that is none becomes 0: they would spread to other pixels.
vec2 UnpackFinite(uint bits)
{
    uvec2 halves = uvec2(bits & 0xFFFFu, bits >> 16);
    uvec2 numbers = halves & 0x7FFFu;
    halves = mix(halves, (halves & 0x8000u) | 0x7BFFu, equal(numbers, uvec2(0x7C00u)));
    halves = mix(halves, uvec2(0), greaterThan(numbers, uvec2(0x7C00u)));
    return unpackHalf2x16(halves.x | (halves.y << 16));
}
#endif

void main()
{
    ImageBlock block = Blocks[gl_WorkGroupID.x];
    ImageJob job = Jobs[block.Job];
    ivec2 pixel = GetPixel(job, block);
    if (any(greaterThanEqual(pixel, Unpack(job.AreaEnd))))
    {
        return;
    }

    ivec2 source = pixel - Unpack(job.Area);
    ivec2 place = Unpack(job.Place) + pixel;
    uint format = job.Kind & 0xFFFFu;
    uint alpha = job.Kind >> 16;
    uint row = job.First + uint(source.y) * job.Stride;
#ifdef IS_ENCODED
    vec4 color;
    if (format == FormatGray8)
    {
        uint gray = (Pixels[row + uint(source.x) / 4] >> ((uint(source.x) & 3u) * 8)) & 0xFFu;
        color = vec4(vec3(gray / 255.0), 1);
    }
    else
    {
        color = unpackUnorm4x8(Pixels[row + uint(source.x)]);
        color = format == FormatBgra8 ? color.bgra : color;
    }

    // The bytes stay as they are, except where an alpha changes them.
    if (alpha == AlphaStraight && color.a < 1)
    {
        Store(place, vec4(Decode(color.rgb) * color.a, color.a));
    }
    else if (alpha == AlphaPremultipliedEncoded && color.a < 1)
    {
        vec3 numbers = min(color.rgb, color.a) / max(color.a, 1 / 255.0);
        Store(place, vec4(Decode(numbers) * color.a, color.a));
    }
    else
    {
        imageStore(Target, place, vec4(color.rgb, alpha == AlphaOpaque ? 1 : color.a));
    }
#else
    vec4 color;
    if (format == FormatRgb10)
    {
        uint bits = Pixels[row + uint(source.x)];
        color = vec4(Decode(vec3(bits & 1023u, (bits >> 10) & 1023u, (bits >> 20) & 1023u) / 1023.0), 1);
    }
    else if (format == FormatRgbaF16)
    {
        color = vec4(UnpackFinite(Pixels[row + uint(source.x) * 2]), UnpackFinite(Pixels[row + uint(source.x) * 2 + 1]));
        color.a = alpha == AlphaOpaque ? 1 : clamp(color.a, 0, 1);
        color.rgb *= alpha == AlphaStraight ? color.a : 1;
    }
    else if (format == FormatGray8)
    {
        uint gray = (Pixels[row + uint(source.x) / 4] >> ((uint(source.x) & 3u) * 8)) & 0xFFu;
        color = vec4(Decode(vec3(gray / 255.0)), 1);
    }
    else
    {
        color = unpackUnorm4x8(Pixels[row + uint(source.x)]);
        color = format == FormatBgra8 ? color.bgra : color;
        if (alpha == AlphaStraight)
        {
            color = vec4(Decode(color.rgb) * color.a, color.a);
        }
        else if (alpha == AlphaPremultipliedEncoded)
        {
            vec3 numbers = min(color.rgb, color.a) / max(color.a, 1 / 255.0);
            color = vec4(Decode(numbers) * color.a, color.a);
        }
        else
        {
            color = vec4(Decode(color.rgb), alpha == AlphaOpaque ? 1 : color.a);
        }
    }
    Store(place, color);
#endif
}
