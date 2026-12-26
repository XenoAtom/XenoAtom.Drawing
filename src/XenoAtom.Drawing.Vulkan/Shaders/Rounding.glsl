#ifndef ROUNDING
#define ROUNDING

// What a texture with 8 bits stores. Vulkan lets a device take either of the two nearest numbers, so it gets numbers that need no rounding.
vec4 RoundTo8Bits(vec4 numbers)
{
    return floor(clamp(numbers, 0, 1) * 255 + 0.5) / 255;
}

// The same for one number, with all bits of what the texture gives back. A division can differ from it in the last one.
float RoundTo8Bits(float number)
{
    return unpackUnorm4x8(uint(clamp(number, 0, 1) * 255 + 0.5)).x;
}

// What a texture with 16-bit floats stores: the first 10 of the 23 bits after the point. A device that cuts off the others would make a picture darker
// each time it is written.
vec4 RoundTo16Bits(vec4 numbers)
{
    return uintBitsToFloat((floatBitsToUint(numbers) + 0x1000u) & 0xFFFFE000u);
}

#endif
