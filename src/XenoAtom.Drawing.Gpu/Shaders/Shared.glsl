// What the shaders have in common. The structures are the ones of GpuStructures.cs, and a test compares them.

// How many textures the array of the images has. Metal needs a number, which the generator of its shaders gives. Vulkan takes the one of the pipeline.
#ifndef TEXTURE_COUNT
#define TEXTURE_COUNT
#endif

const uint TileSize = 16;
const uint None = 0xFFFFFFFFu;

// What an instance is: the upper 8 bits of its last number.
const uint KindSolid = 0;       // A rectangle of whole pixels that is completely inside
const uint KindEdges = 1;       // A tile with its edges
const uint KindCoverage = 2;    // A tile with 256 bytes
const uint KindAtlas = 3;       // A tile whose coverage is in the atlas
const uint KindShape = 4;       // A formula, in a rectangle of whole pixels
const uint KindTurnedShape = 5; // A formula whose sides are not horizontal and vertical
const uint KindGlyph = 6;       // A small glyph: a rectangle of whole pixels whose coverage is in the atlas

// What a rectangle becomes on the way to its pixels if no clip cuts it. No instance has this kind.
const uint KindWhole = 7;

// How many tiles the atlas has in a row.
const uint AtlasColumns = 256;

// The flags of a tile.
const uint FlagMayOverlap = 1;
const uint FlagEvenOdd = 2;
const uint FlagBox = 4; // The winding number is 0, and in its place are the pixels that matter

struct Instance
{
    uint Place; // The upper left corner in pixels from the origin of the draw: x, and y in the upper 16 bits
    uint Data;  // The size of a rectangle, or of a tile the winding number or the box (16 bits), the number of edges (8) and the flags (8).
                // In the atlas, the box and the slot (16 bits each)
    uint First; // The first edge, the shape, or the place of an image in the atlas: x, and y in the upper 16 bits
    uint Draw;  // The draw (24 bits) and the kind (8)
};

// The glyphs have three images side by side, for red, green and blue.
const uint FlagSubpixels = 1u << 8;

struct Draw
{
    vec4 Color;   // Multiplied by its alpha. If the alpha is negative, the index of a paint and the opacity: (index, 0, 0, -opacity)
    ivec2 Origin; // In pixels
    uint Clip;
    uint Weight;  // For glyphs, how much their weight is corrected, from 0 to 255, and FlagSubpixels
};

struct Clip
{
    vec4 Rect;   // Left, top, right and bottom in pixels
    ivec4 Solid; // Whole pixels in which the clip hides nothing
    uint Shape;  // The first formula that hides something too
    uint Reserved0;
    uint Reserved1;
    uint Reserved2;
};

// What a pixel must know of an instance: its kind, its data, its first edge, its shape or its place in the atlas, and whether the clip cuts pixels
// (1 bit) with the weight of the draw.
uvec4 GetTile(Instance instance, Draw draw, Clip clip)
{
    uint kind = instance.Draw >> 24, first = instance.First;
    bool isCut = fract(clip.Rect) != vec4(0) || kind == KindTurnedShape;
    if (kind == KindAtlas)
    {
        uint slot = instance.Data >> 16;
        first = (slot % AtlasColumns * TileSize) | ((slot / AtlasColumns * TileSize) << 16);
    }
    else if (kind == KindGlyph)
    {
        kind = KindAtlas; // For a pixel, there is no difference
    }
    else if (kind == KindSolid && !isCut && clip.Shape == None)
    {
        kind = KindWhole;
    }
    return uvec4(kind, instance.Data, first, (isCut ? 1 : 0) | (draw.Weight << 1));
}

// The pixel in its upper left corner.
ivec2 GetCorner(Instance instance, Draw draw)
{
    return draw.Origin + ivec2(instance.Place & 0xFFFFu, instance.Place >> 16);
}

// The lists of a seamless layer: for each cell of so many pixels in each direction, and for the block around it with the large instances.
const uint CellSize = 16;
const uint BlockSize = 256;

struct Cell
{
    uint Place;        // The column, and the row in the upper 16 bits
    uint First;        // The first of its entries
    uint Count;
    uint FirstOfBlock; // The same for the block
    uint CountOfBlock;
};

struct CellEntry
{
    uint Instance; // Its index and 1, or 0 after the last one
    uint Box;      // The pixels of the cell or of the block that it can cover: the first column and row, and the last ones, with 8 bits each
};

// What a clip shows of a tile.
const uint CellHidden = 0;
const uint CellInside = 1;
const uint CellEdges = 2;
const uint CellCoverage = 3;

// A rounded rectangle around the origin of its own space, without a smaller one in it. Or a clip whose tiles have a grid.
struct Shape
{
    vec4 Matrix;       // From pixels to the space of the shape: the two columns
    vec2 Offset;       // What the matrix adds
    vec2 HalfSize;
    vec4 RadiusX;      // Of the corners: top left, top right, bottom right, bottom left
    vec4 RadiusY;
    vec2 Split;        // Where the four corners meet: the middle, unless one reaches beyond it
    vec2 Inset;        // How much smaller the inner one is, or the half size if there is none
    ivec2 Origin;      // The pixel from which the matrix counts, or the first one of the grid
    uint Next;         // For a clip, the shape around it that hides something too
    uint Tiles;        // For a clip with a grid, its place between the edges, and 1 in the lowest bit if it hides what is inside. Otherwise None
};
