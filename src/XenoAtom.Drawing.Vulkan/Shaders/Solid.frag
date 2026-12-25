#version 460

layout(location = 0) flat in vec4 InColor;

layout(location = 0) out vec4 OutColor;

void main()
{
    OutColor = InColor;
}
