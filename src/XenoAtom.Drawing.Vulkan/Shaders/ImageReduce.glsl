#include "ImageJobs.glsl"

// Writes a level of images from the one that is twice as large. A pixel is the mean of the area that it covers there, also where a size is odd.

layout(set = 0, binding = 3) uniform texture2D Source; // Only the larger level

// Reads a color in linear light.
vec4 Load(ivec2 place)
{
    vec4 color = texelFetch(Source, place, 0);
#ifdef IS_ENCODED
    // A texture can decode the numbers too, but some devices do it with few bits, which shows in dark colors.
    color.rgb = Decode(color.rgb);
#endif
    return color;
}

// The shares of the pixels of the larger level, from 2 * index on.
vec3 GetShares(int index, int size)
{
    if (size == 1)
    {
        return vec3(1, 0, 0);
    }
    if ((size & 1) == 0)
    {
        return vec3(0.5, 0.5, 0);
    }

    // Each pixel covers a bit more than two.
    int count = size / 2;
    return vec3(count - index, count, index + 1) / float(size);
}

void main()
{
    ImageBlock block = Blocks[gl_WorkGroupID.x];
    ImageJob job = Jobs[block.Job];
    ivec2 pixel = GetPixel(job, block);
    if (any(greaterThanEqual(pixel, Unpack(job.AreaEnd))))
    {
        return;
    }

    ivec2 size = Unpack(job.SourceSize);
    ivec2 source = Unpack(job.SourcePlace) + pixel * 2;
    vec3 columns = GetShares(pixel.x, size.x);
    vec3 rows = GetShares(pixel.y, size.y);
    vec4 color = vec4(0);
    for (int y = 0; y < 3; y++)
    {
        for (int x = 0; x < 3; x++)
        {
            float share = columns[x] * rows[y];
            if (share > 0)
            {
                color += share * Load(source + ivec2(x, y));
            }
        }
    }
    Store(Unpack(job.Place) + pixel, color);
}
