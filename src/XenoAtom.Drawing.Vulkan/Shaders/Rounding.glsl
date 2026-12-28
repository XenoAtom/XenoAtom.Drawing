#ifndef ROUNDING
#define ROUNDING

// A texel or a layer can have much more light than its neighbor. In a + (b - a) * t the subtraction can lose b,
// even for t = 1. Keep the products separate, also when the compiler can rearrange a mix.
vec4 MixColors(vec4 a, vec4 b, float t)
{
    precise vec4 light = a * (1 - t) + b * t;
    // Two rounded products need not add back to the original. A constant video frame has
    // to stay constant even where a different pair of texels or mip levels is used.
    return mix(light, a, equal(a, b));
}

// What a texture with 8 bits stores. Vulkan lets a device take either of the two nearest numbers, so it gets numbers that need no rounding.
vec4 RoundTo8Bits(vec4 numbers)
{
    return floor(clamp(numbers, 0, 1) * 255 + 0.5) / 255;
}

// How much of a pixel a byte covers. The coverage of a path comes from its edges, from the bytes of a tile or from the atlas, and that can change
// from one frame to the next, or between a frame and a part of it. All three go through this function, so the pixels stay the same: Vulkan wants the
// nearest number for a product, but not for a division, for unpackUnorm4x8 or for what a texture gives back. There, the last bit can differ, and then
// a few pixels round to another step.
float GetCoverageOfByte(uint value)
{
    precise float coverage = float(value) * (1.0 / 255);
    return coverage;
}

float RoundCoverage(float coverage)
{
    return GetCoverageOfByte(uint(clamp(coverage, 0, 1) * 255 + 0.5));
}

// What a texture with 16-bit floats stores: the first 10 of the 23 bits after the point. A device that cuts off the others would make a picture darker
// each time it is written.
vec4 RoundTo16Bits(vec4 numbers)
{
    return uintBitsToFloat((floatBitsToUint(numbers) + 0x1000u) & 0xFFFFE000u);
}

#endif
