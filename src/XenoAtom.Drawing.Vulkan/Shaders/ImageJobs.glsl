// What the shaders that write images have in common: ImageRead.glsl and ImageReduce.glsl. The structures are the ones of GpuImageStructures.cs.

// One group writes a half of a block of 16 x 16 pixels: the upper one, or the lower one.
layout(local_size_x = 16, local_size_y = 8) in;

struct ImageJob
{
    uint Area;        // The first pixel to write, in the level of the image: x, and y in the upper 16 bits. All pairs are like this
    uint AreaEnd;     // The end of the pixels to write
    uint Place;       // Where the level of the image begins in the texture
    uint SourcePlace; // Where the larger level begins in its texture
    uint SourceSize;  // The size of the larger level
    uint First;       // Where the pixels begin in the buffer
    uint Stride;      // The distance between two rows there
    uint Kind;        // The format of the pixels, and what their alpha means in the upper 16 bits
};

struct ImageBlock
{
    uint Job;
    uint Place; // In blocks from the start of the area
};

layout(set = 0, binding = 0, std430) readonly buffer JobBuffer { ImageJob Jobs[]; };
layout(set = 0, binding = 1, std430) readonly buffer BlockBuffer { ImageBlock Blocks[]; };
layout(set = 0, binding = 2, TARGET_FORMAT) writeonly uniform image2D Target;

ivec2 Unpack(uint pair)
{
    return ivec2(pair & 0xFFFFu, pair >> 16);
}

// Gets the pixel of this invocation, in the level of the image. It can be outside of the area.
ivec2 GetPixel(ImageJob job, ImageBlock block)
{
    return Unpack(job.Area) + Unpack(block.Place) * 16 + ivec2(gl_LocalInvocationID.x, gl_LocalInvocationID.y + gl_WorkGroupID.y * 8);
}

vec3 Encode(vec3 color)
{
    return mix(color * 12.92, 1.055 * pow(max(color, vec3(0.0031308)), vec3(1 / 2.4)) - 0.055, greaterThan(color, vec3(0.0031308)));
}

vec3 Decode(vec3 color)
{
    return mix(color / 12.92, pow((max(color, vec3(0.04045)) + 0.055) / 1.055, vec3(2.4)), greaterThan(color, vec3(0.04045)));
}

// Writes a color in linear light, multiplied by its alpha.
void Store(ivec2 place, vec4 color)
{
#ifdef IS_ENCODED
    // A device may round to either side, so it gets numbers that need no rounding.
    color = floor(clamp(vec4(Encode(color.rgb), color.a), 0, 1) * 255 + 0.5) / 255;
#endif
    imageStore(Target, place, color);
}
