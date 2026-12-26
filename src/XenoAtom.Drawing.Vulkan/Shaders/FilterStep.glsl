// A step of the filter of a layer, from one page into another one. The files with images include it.
#include "Shared.glsl"

layout(location = 0) flat in vec4 InColor;

layout(location = 0) out vec4 OutColor;

#include "Paint.glsl"
#include "Rounding.glsl"

void main()
{
    OutColor = RoundTo16Bits(GetColorOfStep(Filters[uint(InColor.x)]));
}
