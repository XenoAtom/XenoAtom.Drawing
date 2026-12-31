// Converts a frame of a video from YUV to the pixels of a texture, multiplied by their alpha. VideoConverter does the same without a GPU.

#include "Rounding.glsl"
#include "Srgb.glsl"
#ifdef HAS_ROLL_OFF
#include "RollOff.glsl"
#endif

layout(local_size_x = 8, local_size_y = 8) in;

// The same numbers as in GpuVideoJob.
const uint HasFrame = 1;
const uint HasPairs = 2;
const uint HasAlpha = 4;
const uint IsTransparent = 8;
const uint Has16Bits = 16;
const uint HasCurves = 32;
const uint IsDirect = 64;
const uint IsMultiplied = 128;

struct VideoJob
{
    vec4 FromY;       // The color is FromY * y + FromU * u + FromV * v + Offset, and what is behind the point is dropped
    vec4 FromU;
    vec4 FromV;
    vec4 Offset;
    vec4 ToTexture0;  // The columns of the matrix to the primaries of the texture, in linear light
    vec4 ToTexture1;
    vec4 ToTexture2;
    uint Size;        // The size of the picture: x, and y in the upper 16 bits. All pairs are like this
    uint First;       // The first visible sample of the brightness
    uint ChromaFirst; // The first sample of the color differences that belongs to a visible pixel
    uint ChromaSize;  // How many of them there are
    uint IsSecond;    // Whether the first pixel is the second one of its color difference, in each direction
    uint IsHalf;      // Whether two pixels share a color difference, in each direction
    uint FarWeights;  // How much the next color difference counts: for the first and the second pixel of one, then the same for the rows. 8 bits each
    uint StrideY;     // The distance between two rows in the buffers, in numbers with 32 bits
    uint StrideChroma;
    uint StrideAlpha;
    uint Shift;       // Where the bits of a sample begin
    uint Mask;
    float AlphaScale; // Makes an alpha as large as a color
    uint Flags;
    uint GreenCurve;  // Where the curves for green and blue begin
    uint BlueCurve;
#ifdef HAS_ROLL_OFF
    vec4 RollOff;     // Knee, Peak, D, 1 - D / L
#endif
};

layout(set = 0, binding = 0, std430) readonly buffer JobBuffer { VideoJob Jobs[]; }; // Only one
layout(set = 0, binding = 1, std430) readonly buffer CurveBuffer { float Curves[]; }; // The linear light of each number
layout(set = 0, binding = 2, TARGET_FORMAT) writeonly uniform image2D Target;

VideoJob Job; // A copy, which main() makes

ivec2 Unpack(uint pair)
{
    return ivec2(pair & 0xFFFFu, pair >> 16);
}

bool Has(uint flag)
{
    return (Job.Flags & flag) != 0;
}

#ifdef HAS_TEXTURES
layout(set = 0, binding = 3) uniform texture2D PlaneY;
layout(set = 0, binding = 4) uniform texture2D PlaneU;
layout(set = 0, binding = 5) uniform texture2D PlaneV;
layout(set = 0, binding = 6) uniform texture2D PlaneAlpha;

uvec2 GetSamples(vec4 numbers)
{
    return (uvec2(numbers.xy * (Has(Has16Bits) ? 65535.0 : 255.0) + 0.5) >> Job.Shift) & Job.Mask;
}

uint LoadY(ivec2 pixel)
{
    return GetSamples(texelFetch(PlaneY, Unpack(Job.First) + pixel, 0)).x;
}

uint LoadAlpha(ivec2 pixel)
{
    return GetSamples(texelFetch(PlaneAlpha, Unpack(Job.First) + pixel, 0)).x;
}

uvec2 LoadChroma(ivec2 place)
{
    place += Unpack(Job.ChromaFirst);
    uvec2 pair = GetSamples(texelFetch(PlaneU, place, 0));
    return Has(HasPairs) ? pair : uvec2(pair.x, GetSamples(texelFetch(PlaneV, place, 0)).x);
}
#else
layout(set = 0, binding = 3, std430) readonly buffer BufferY { uint PlaneY[]; };
layout(set = 0, binding = 4, std430) readonly buffer BufferU { uint PlaneU[]; };
layout(set = 0, binding = 5, std430) readonly buffer BufferV { uint PlaneV[]; };
layout(set = 0, binding = 6, std430) readonly buffer BufferAlpha { uint PlaneAlpha[]; };

// Where a sample is in a plane with only visible samples.
uint GetIndex(uint x, uint y, uint stride)
{
    return y * stride + (Has(Has16Bits) ? x >> 1 : x >> 2);
}

uint GetSample(uint bits, uint x)
{
    uint number = Has(Has16Bits) ? (bits >> ((x & 1u) * 16)) & 0xFFFFu : (bits >> ((x & 3u) * 8)) & 0xFFu;
    return (number >> Job.Shift) & Job.Mask;
}

uint LoadY(ivec2 pixel)
{
    return GetSample(PlaneY[GetIndex(pixel.x, pixel.y, Job.StrideY)], pixel.x);
}

uint LoadAlpha(ivec2 pixel)
{
    return GetSample(PlaneAlpha[GetIndex(pixel.x, pixel.y, Job.StrideAlpha)], pixel.x);
}

uvec2 LoadChroma(ivec2 place)
{
    uint x = Has(HasPairs) ? place.x * 2 : place.x;
    uint first = GetSample(PlaneU[GetIndex(x, place.y, Job.StrideChroma)], x);
    uint second = Has(HasPairs)
        ? GetSample(PlaneU[GetIndex(x + 1, place.y, Job.StrideChroma)], x + 1)
        : GetSample(PlaneV[GetIndex(x, place.y, Job.StrideChroma)], x);
    return uvec2(first, second);
}
#endif

// Mixes the color differences around a pixel. The result is larger than a sample, by the sum of the weights.
uvec2 GetChroma(ivec2 pixel)
{
    ivec2 isHalf = Unpack(Job.IsHalf);
    ivec2 place = pixel + Unpack(Job.IsSecond);
    ivec2 isSecond = place & isHalf;
    ivec2 near = place >> isHalf;
    ivec2 far = clamp(near + isSecond * 2 - 1, ivec2(0), Unpack(Job.ChromaSize) - 1);
    uvec2 farWeight = uvec2(Job.FarWeights >> (isSecond.x * 8), Job.FarWeights >> (isSecond.y * 8 + 16)) & 0xFFu;
    uvec2 nearWeight = uvec2(1 + 3 * isHalf) - farWeight;
    uvec2 sum = LoadChroma(near) * nearWeight.x * nearWeight.y;
    if (farWeight.x > 0)
    {
        sum += LoadChroma(ivec2(far.x, near.y)) * farWeight.x * nearWeight.y;
    }
    if (farWeight.y > 0)
    {
        sum += LoadChroma(ivec2(near.x, far.y)) * nearWeight.x * farWeight.y;
        if (farWeight.x > 0)
        {
            sum += LoadChroma(far) * farWeight.x * farWeight.y;
        }
    }
    return sum;
}

void main()
{
    Job = Jobs[0];
    ivec2 pixel = ivec2(gl_GlobalInvocationID.xy);
    if (any(greaterThanEqual(pixel, Unpack(Job.Size))))
    {
        return;
    }
    if (!Has(HasFrame))
    {
        imageStore(Target, pixel, vec4(0, 0, 0, Has(IsTransparent) ? 0 : 1));
        return;
    }

    // A color that goes through a curve or is multiplied by an alpha has 16 bits until then.
    float largest = Has(IsDirect) ? 255 : 65535;
    vec2 chroma = vec2(GetChroma(pixel));
    vec3 numbers = clamp(floor(Job.FromY.rgb * float(LoadY(pixel)) + Job.FromU.rgb * chroma.x + Job.FromV.rgb * chroma.y + Job.Offset.rgb), 0, largest);
#ifdef IS_ENCODED
    if (Has(IsDirect))
    {
        imageStore(Target, pixel, vec4(numbers / largest, 1));
        return;
    }
#endif

    float alphaNumber = Has(HasAlpha) ? min(floor(float(LoadAlpha(pixel)) * Job.AlphaScale + 0.5), largest) : largest;
    float alpha = alphaNumber / largest;
    if (Has(IsMultiplied))
    {
        // In whole numbers, as VideoKernels.DivideByAlpha. The largest sum has 32 bits.
        uint divisor = uint(alphaNumber);
        numbers = divisor == 0 ? vec3(0) : vec3(min((uvec3(numbers) * 65535u + divisor / 2) / divisor, uvec3(65535)));
    }
    vec3 color;
    if (Has(HasCurves))
    {
        uvec3 index = uvec3(numbers) + uvec3(0, Job.GreenCurve, Job.BlueCurve);
        color = Job.ToTexture0.rgb * Curves[index.r] + Job.ToTexture1.rgb * Curves[index.g] + Job.ToTexture2.rgb * Curves[index.b];
    }
    else
    {
        color = Decode(numbers / largest);
    }
#ifdef HAS_ROLL_OFF
    color *= GetRollOffScale(color, Job.RollOff);
#endif
#ifdef IS_ENCODED
    imageStore(Target, pixel, RoundTo8Bits(vec4(Encode(clamp(color, 0, 1) * alpha), alpha)));
#else
    imageStore(Target, pixel, RoundTo16Bits(vec4(color * alpha, alpha)));
#endif
}
