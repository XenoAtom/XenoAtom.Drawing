#version 460

// The whole target, as a strip of two triangles.
void main()
{
    gl_Position = vec4(gl_VertexIndex & 1, gl_VertexIndex >> 1, 0, 0.5) * 2 - vec4(1, 1, 0, 0);
}
