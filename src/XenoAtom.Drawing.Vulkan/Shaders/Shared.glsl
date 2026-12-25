// What the vertex and the fragment shader have in common. The structures are the ones of GpuStructures.cs, and a test compares them.

const uint TileSize = 16;

// What an instance is: the upper 8 bits of its last number.
const uint KindSolid = 0;    // A rectangle of whole pixels that is completely inside
const uint KindEdges = 1;    // A tile with its edges
const uint KindCoverage = 2; // A tile with 256 bytes

// The flags of a tile.
const uint FlagMayOverlap = 1;
const uint FlagEvenOdd = 2;

struct Instance
{
    uint Place; // The upper left corner in pixels from the origin of the draw: x, and y in the upper 16 bits
    uint Data;  // The size of a rectangle, or of a tile the winding number (16 bits), the number of edges (8) and the flags (8)
    uint First; // The first edge
    uint Draw;  // The draw (24 bits) and the kind (8)
};

struct Draw
{
    vec4 Color;   // Multiplied by its alpha
    ivec2 Origin; // In pixels
    uint Clip;
    uint Reserved;
};

struct Clip
{
    vec4 Rect; // Left, top, right and bottom in pixels
};
