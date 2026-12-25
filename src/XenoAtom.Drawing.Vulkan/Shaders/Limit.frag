#version 460

// The largest numbers that a pixel can have after a sum. The GPU keeps the smaller ones.

layout(push_constant) uniform Constants
{
    layout(offset = 16) float LargestColor;
};

layout(location = 0) out vec4 OutColor;

void main()
{
    OutColor = vec4(vec3(LargestColor), 1);
}
