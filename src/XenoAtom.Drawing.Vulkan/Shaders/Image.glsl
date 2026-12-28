// The colors of images. Paint.glsl includes this file in the shaders that can have images. See GpuImage.Flags in GpuImage.cs for the layout of all 32 bits.

#include "Rounding.glsl"

// The kinds of a paint that are images.
const uint PaintImage = 128;
const uint PaintImageInParts = 129;
const uint PaintLayer = 130; // A finished layer: its offset moves a pixel to the one in the texture, and its colors are the ones of the target
const uint PaintFilteredLayer = 131; // One that Filter.glsl reads

// How an image is read.
const uint FilterLinear = 0;
const uint FilterNearest = 1;
const uint FilterCubic = 2;
const uint FilterPixelated = 3; // Linear, after each pixel was repeated as many times as NextFirst and NextEnd say

// A large area of a common image has just one of these two filters. GpuImage.IsRare
// sends cubic, pixelated and tiled images to the general pipeline.
layout(constant_id = 9) const bool NearestImage = false;

// What is outside of an image.
const uint TileClamp = 0;
const uint TileRepeat = 1;
const uint TileMirror = 2;
const uint TileNone = 3;
const uint TileMask = 0x0F000F00u;

// Whether all pixels get one color, multiplied by their alpha. The bits of Level above its own are the index of the stop that has it.
const uint FlagTint = 0x00004000u;
const uint BitsOfLevel = 5;

// The texture unit rounds a place to 1/256 of a pixel, and the division by the size of the texture before that is not exact.
const float MaxPlaceError = 1.0 / 64;

// Which numbers the pixels can have, as in ImageColors: also negative ones and those larger than their alpha, or the primaries of Display P3.
const uint FlagExtendedRange = 0x10000000u;
const uint FlagDisplayP3 = 0x20000000u;

// A part of a large image, as in GpuImage.WindowFlag: the matrix leads to the pixels of the larger of the two levels, counted from one that is near the corner of
// the target. The place and the size are the way from there to the pixels of the same level in the texture. So the same draw gives the same bits with each part.
const uint FlagWindow = 0x00008000u;

// Whether the colors were multiplied by their alpha after they were encoded, and whether the texture unit has decoded these products.
const uint FlagEncodedAlpha = 0x40000000u;
const uint FlagDecodedAlpha = 0x80000000u;

struct Image
{
    vec4 Matrix;     // From pixels to the ones of the largest level: the two columns. With tiles, a place counts from First
    vec2 Offset;     // What the matrix adds
    uint Flags;
    uint Texture;    // The place in the array
    uint First;      // The first pixel to read in the larger of two levels: x, and y in the upper 16 bits. All pairs are like this
    uint End;        // The end of the pixels to read there
    uint NextFirst;  // The same for the next level
    uint NextEnd;
    uint Place;      // Where the largest level begins in the texture
    uint Size;       // Its size. With tiles, the one of a tile in it
    uint Level;      // The larger of the two levels, and the place of a tint
    float NextShare; // The share of the next one
};

// The images are among the paints: this is the same buffer.
layout(set = 0, binding = 6, std430) readonly buffer ImageBuffer { Image Images[]; };

layout(set = 1, binding = 0) uniform sampler ImageSampler;
#ifdef HAS_TEXTURE_ARRAY
layout(set = 1, binding = 1) uniform texture2D Textures[];
#ifdef IS_AREA
#define TEXTURE(index) Textures[index] // One for the whole draw call
#else
// Only the index is marked, so the compiler marks the texture that it loads. With a mark on the texture and its sampler together, it marks a copy of
// them, and a compiler of AMD for Windows then reads the texture of another pixel.
#define TEXTURE(index) Textures[nonuniformEXT(index)]
#endif
#else
layout(set = 1, binding = 1) uniform texture2D Textures;
#define TEXTURE(index) Textures
#endif

// This is not complete: Vulkan also wants the mark on the texture with its sampler (VUID-RuntimeSpirv-NonUniform-06274). We found no GLSL that puts it
// there and not on a copy. So the smooth reads of different textures in one draw call rely on the mark of the texture.
#define SAMPLED_TEXTURE(index) sampler2D(TEXTURE(index), ImageSampler)

// One of the two levels.
struct ImageLevel
{
    int Number;
    ivec2 Place; // In the texture
    ivec2 Size;
    ivec2 First; // The pixels to read
    ivec2 End;
};

ivec2 UnpackPair(uint pair)
{
    return ivec2(pair & 0xFFFFu, pair >> 16);
}

bool IsWindow(Image image)
{
    return HasRarePaints && (image.Flags & FlagWindow) != 0;
}

ImageLevel GetImageLevel(Image image, bool isNext)
{
    int number = int(HasRarePaints ? image.Level & ((1u << BitsOfLevel) - 1) : image.Level) + (isNext ? 1 : 0);
    if (IsWindow(image))
    {
        ivec2 way = ivec2(image.Place, image.Size) >> (isNext ? 1 : 0); // The numbers are even, and can be negative
        return ImageLevel(number, way, ivec2(0), UnpackPair(isNext ? image.NextFirst : image.First) - way, UnpackPair(isNext ? image.NextEnd : image.End) - way);
    }
    return ImageLevel(number, UnpackPair(image.Place) >> number, max(UnpackPair(image.Size) >> number, 1),
        UnpackPair(isNext ? image.NextFirst : image.First), UnpackPair(isNext ? image.NextEnd : image.End));
}

int Wrap(int index, int size)
{
    return index >= 0 ? index % size : size - 1 - (-1 - index) % size;
}

// The pixel of a tile that is shown at a place in a row or a column, or -1 for none. Both count from its first pixel.
int GetTiledPixel(int index, int size, uint tile)
{
    if (tile == TileRepeat)
    {
        return Wrap(index, size);
    }
    if (tile == TileMirror)
    {
        int wrapped = Wrap(index, size * 2);
        return min(wrapped, size * 2 - 1 - wrapped);
    }
    return tile == TileNone && (index < 0 || index >= size) ? -1 : clamp(index, 0, size - 1);
}

// Whether something else than its last pixels is outside of an image.
bool HasTiles(Image image)
{
    return HasRarePaints && (image.Flags & TileMask) != 0;
}

// Whether each pixel has to become linear light alone, before it is mixed with others.
bool HasEncodedAlpha(Image image)
{
    return HasRarePaints && (image.Flags & FlagEncodedAlpha) != 0;
}

vec4 ReadTexel(Image image, ImageLevel level, ivec2 pixel)
{
    vec4 color = texelFetch(TEXTURE(image.Texture), level.Place + pixel, level.Number);
    if (HasEncodedAlpha(image))
    {
        vec3 numbers = (image.Flags & FlagDecodedAlpha) != 0 ? Encode(color.rgb) : color.rgb;
        // A view can take the alpha from a ten-bit channel. Float surfaces keep values outside [0, alpha].
        if ((image.Flags & FlagExtendedRange) == 0)
        {
            numbers = min(numbers, color.a);
        }
        color.rgb = color.a > 0 ? Decode(numbers / color.a) * color.a : vec3(0);
    }
    return color;
}

vec4 ReadPixel(Image image, ImageLevel level, ivec2 pixel)
{
    if (!HasTiles(image))
    {
        return ReadTexel(image, level, clamp(pixel, level.First, level.End - 1));
    }
    ivec2 size = level.End - level.First;
    pixel = ivec2(GetTiledPixel(pixel.x, size.x, (image.Flags >> 8) & 0xFu), GetTiledPixel(pixel.y, size.y, (image.Flags >> 24) & 0xFu));
    return min(pixel.x, pixel.y) < 0 ? vec4(0) : ReadTexel(image, level, level.First + pixel);
}

vec4 ReadLinear(Image image, bool isNext, vec2 place)
{
    ImageLevel level = GetImageLevel(image, isNext);
    // The matrix already gives a place in level zero. Even width * (1 / width)
    // can move it by one share before the rounding below, for example at width 41.
    precise vec2 scaled = place;
    if (level.Number != 0)
    {
        if (IsWindow(image))
        {
            // A window starts at the larger of the two levels being read.
            scaled *= isNext ? 0.5 : 1;
        }
        else
        {
            // As in ImageSampler.Level.GetPixel, round the ratio before the product.
            // An axis that lost no odd pixel has an exact power of two. Vulkan allows a quotient that is off by 2.5 ulps, also for this one.
            ivec2 size = HasTiles(image) ? level.End - level.First : level.Size;
            ivec2 original = UnpackPair(image.Size);
            precise vec2 scale = vec2(size) / vec2(original);
            float exact = uintBitsToFloat(uint(127 - level.Number) << 23);
            scaled *= mix(scale, vec2(exact), equal(size << level.Number, original));
        }
    }

    // The texture unit rounds a place to 1/256 of a pixel, or to larger steps on some devices. In these steps, the sum and the division below are exact
    // in a shared texture, where the size is a power of two. So the unit rounds in the same way wherever the image is in its texture. The way without
    // the unit has the same steps.
    precise vec2 rounded = floor(scaled * 256 + 0.5) * (1.0 / 256);
    place = rounded;

    // The texture unit reads all four pixels around a place, also one that has no share, and NaN stays NaN without a share. So it only gets the
    // places where all four belong to the image. Beside them can be another image, or memory that nobody wrote. For a part of a large image, it would get
    // other numbers in each texture, and could round them to another step.
    // Mix repeated pixels and Display P3 texels explicitly too. The RTX 4070 loses small
    // shares at a pixelated edge, and the change of primaries can amplify the error.
    // Of the filters reaching here only ordinary linear filtering has zero filter bits.
    const uint manual = TileMask | FlagWindow | FlagEncodedAlpha | FlagDisplayP3 | (0xFu << 20);
    // Near a texel center one weight can exceed 3/4. The RTX 4070 loses up to 0.0085
    // of the other texels' light there. When a quarter texel spans a whole output
    // pixel in either direction, preserve the small shares throughout the draw.
    precise vec2 footprint = abs(image.Matrix.xy) + abs(image.Matrix.zw);
    if (min(footprint.x, footprint.y) >= 0.25 && (!HasRarePaints || (image.Flags & manual) == 0) && all(greaterThan(place, level.First + (0.5 + MaxPlaceError))) && all(lessThan(place, level.End - (0.5 + MaxPlaceError))))
    {
        return textureLod(SAMPLED_TEXTURE(image.Texture), (level.Place + place) / textureSize(TEXTURE(image.Texture), level.Number), level.Number);
    }
    place -= 0.5;
    vec2 share = fract(place);
    ivec2 pixel = ivec2(floor(place));
    return MixColors(
        MixColors(ReadPixel(image, level, pixel), ReadPixel(image, level, pixel + ivec2(1, 0)), share.x),
        MixColors(ReadPixel(image, level, pixel + ivec2(0, 1)), ReadPixel(image, level, pixel + 1), share.x), share.y);
}

// The shares of the four pixels around a place, on the curve of Catmull and Rom.
vec4 GetCubicShares(float place)
{
    return vec4(
        place * (-0.5 + place * (1 - 0.5 * place)),
        1 + place * place * (-2.5 + 1.5 * place),
        place * (0.5 + place * (2 - 1.5 * place)),
        place * place * (-0.5 + 0.5 * place));
}

vec4 ReadCubic(Image image, vec2 place)
{
    ImageLevel level = GetImageLevel(image, false);
    place -= 0.5;
    ivec2 pixel = ivec2(floor(place)) - 1;
    vec4 columns = GetCubicShares(fract(place.x)), rows = GetCubicShares(fract(place.y));
    vec4 color = vec4(0);
    for (int y = 0; y < 4; y++)
    {
        vec4 row = vec4(0);
        for (int x = 0; x < 4; x++)
        {
            row += columns[x] * ReadPixel(image, level, pixel + ivec2(x, y));
        }
        color += rows[y] * row;
    }

    // The curve goes beyond the pixels at an edge.
    color.a = clamp(color.a, 0, 1);
    return (image.Flags & FlagExtendedRange) != 0 ? color : vec4(clamp(color.rgb, 0, color.a), color.a);
}

vec4 ReadFiltered(Image image, vec2 pixel)
{
    // Same order as ImageSampler.Level.GetPixel, also at the boundary between two texels.
    precise vec2 place = image.Matrix.xy * pixel.x + image.Matrix.zw * pixel.y + image.Offset;
    uint filterKind = KnownKind == PaintImage ? (NearestImage ? FilterNearest : FilterLinear) : (image.Flags >> 20) & 0xFu;
    place = clamp(place, -1e9, 1e9); // It becomes an integer
    if (filterKind == FilterNearest)
    {
        // A place between two pixels belongs to the second one, also if the matrix is not exact.
        return ReadPixel(image, GetImageLevel(image, false), ivec2(floor(place + 1.0 / 1024)));
    }
    if (HasRarePaints && filterKind == FilterCubic)
    {
        return ReadCubic(image, place);
    }
    if (HasRarePaints && filterKind == FilterPixelated)
    {
        // Only half a pixel of the enlarged image at each edge of a pixel is mixed.
        vec2 first = floor(place), multiple = vec2(image.NextFirst, image.NextEnd), way = (place - first) * multiple;
        place = first + 0.5 + min(way - 0.5, vec2(0)) + max(way - multiple + 0.5, vec2(0));
    }
    vec4 color = ReadLinear(image, false, place);
    return image.NextShare > 0 ? MixColors(color, ReadLinear(image, true, place), image.NextShare) : color;
}

// What the target gets for a pixel, multiplied by its alpha.
vec4 GetColorOfImage(Image image, vec2 pixel)
{
    vec4 color = ReadFiltered(image, pixel);
    if (HasRarePaints && (image.Flags & FlagTint) != 0)
    {
        return Stops[image.Level >> BitsOfLevel].Color * color.a;
    }
    if (!IsDisplayP3())
    {
        if (HasRarePaints && (image.Flags & FlagDisplayP3) != 0)
        {
            color.rgb = DisplayP3ToSrgb * color.rgb;
        }
    }
    else if (!HasRarePaints || (image.Flags & FlagDisplayP3) == 0)
    {
        color.rgb = SrgbToDisplayP3 * color.rgb;
    }
    return ToTarget(color, image.Flags);
}
