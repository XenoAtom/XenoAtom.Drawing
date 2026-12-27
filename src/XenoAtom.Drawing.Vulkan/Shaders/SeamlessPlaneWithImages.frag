#version 460
#extension GL_GOOGLE_include_directive : require
#extension GL_EXT_samplerless_texture_functions : require
#extension GL_EXT_nonuniform_qualifier : require
#define HAS_IMAGES
#define HAS_TEXTURE_ARRAY
#define IS_PLANE
#define IS_SEAMLESS
#include "ShapeColor.glsl"
