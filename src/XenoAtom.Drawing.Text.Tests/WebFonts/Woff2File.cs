using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace XenoAtom.Drawing.Text.Tests.WebFonts;

/// <summary>The parts of a file in the format WOFF2. A test can change them, and then writes them as a file again.</summary>
internal sealed class Woff2File
{
    // The list of the specification. A table that is not in it has its tag in the file.
    private const string KnownTags =
        "cmap,head,hhea,hmtx,maxp,name,OS/2,post,cvt ,fpgm,glyf,loca,prep,CFF ,VORG,EBDT,EBLC,gasp,hdmx,kern,LTSH,PCLT,VDMX,vhea,vmtx,BASE,GDEF,GPOS,GSUB,EBSC,JSTF,"
        + "MATH,CBDT,CBLC,COLR,CPAL,SVG ,sbix,acnt,avar,bdat,bloc,bsln,cvar,fdsc,feat,fmtx,fvar,gvar,hsty,just,lcar,mort,morx,opbd,prop,trak,Zapf,Silf,Glat,Gloc,Feat,Sill";

    private static readonly string[] s_knownTags = KnownTags.Split(',');

    /// <summary>What the file says about a table.</summary>
    /// <param name="Tag">The tag.</param>
    /// <param name="Form">The number of the form, from 0 to 3.</param>
    /// <param name="Length">The length that it had in the font.</param>
    /// <param name="TransformedLength">The length that it has in the content of the file, if it has another form there.</param>
    public sealed record Table(string Tag, int Form, uint Length, uint? TransformedLength)
    {
        public int ContentLength => (int)(TransformedLength ?? Length);
    }

    public uint Version { get; set; } = 0x00010000;

    public List<Table> Tables { get; } = [];

    /// <summary>For a collection, the bytes that say which tables each font has.</summary>
    public byte[] Fonts { get; set; } = [];

    /// <summary>All tables, one after the other.</summary>
    public byte[] Content { get; set; } = [];

    /// <summary>The bytes for people and those of the maker. The file has none if they are empty.</summary>
    public (byte[] Description, byte[] Private) Blocks { get; set; } = ([], []);

    /// <summary>Reads a file without errors.</summary>
    public static Woff2File Read(ReadOnlySpan<byte> file)
    {
        var result = new Woff2File { Version = BinaryPrimitives.ReadUInt32BigEndian(file[4..]) };
        var place = 48;
        for (var i = BinaryPrimitives.ReadUInt16BigEndian(file[12..]); i > 0; i--)
        {
            var flags = file[place++];
            var tag = (flags & 63) == 63 ? Encoding.Latin1.GetString(file.Slice(place, 4)) : s_knownTags[flags & 63];
            place += (flags & 63) == 63 ? 4 : 0;
            var length = ReadBase128(file, ref place);
            var form = flags >> 6;
            result.Tables.Add(new(tag, form, length, form != (tag is "glyf" or "loca" ? 3 : 0) ? ReadBase128(file, ref place) : null));
        }

        var fonts = place;
        if (result.Version == 0x74746366)
        {
            place += 4;
            for (var i = file[place++]; i > 0; i--)
            {
                var count = file[place]; // All these numbers are below 253, so each one has a byte.
                place += 5 + count;
            }
        }
        result.Fonts = file[fonts..place].ToArray();

        var content = new byte[result.Tables.Sum(static table => table.ContentLength)];
        Assert.IsTrue(BrotliDecoder.TryDecompress(file.Slice(place, BinaryPrimitives.ReadInt32BigEndian(file[20..])), content, out var written));
        Assert.HasCount(written, content);
        result.Content = content;
        return result;
    }

    /// <summary>Gets a table in the content, to change it.</summary>
    public Span<byte> GetTable(string tag)
    {
        var index = Tables.FindIndex(table => table.Tag == tag);
        return Content.AsSpan(Tables[..index].Sum(static table => table.ContentLength), Tables[index].ContentLength);
    }

    /// <summary>Changes what the file says about a table, and not the table.</summary>
    public void Change(string tag, Func<Table, Table> change)
    {
        var index = Tables.FindIndex(table => table.Tag == tag);
        Tables[index] = change(Tables[index]);
    }

    /// <summary>Adds a table.</summary>
    public void Add(string tag, byte[] data, int form = 0, uint? length = null)
    {
        var isTransformed = form != (tag is "glyf" or "loca" ? 3 : 0);
        Tables.Add(new(tag, form, length ?? (uint)data.Length, isTransformed ? (uint)data.Length : null));
        Content = [.. Content, .. data];
    }

    /// <summary>Writes the file. All numbers in its header are right.</summary>
    public byte[] Write()
    {
        var packed = new byte[BrotliEncoder.GetMaxCompressedLength(Content.Length)];
        Assert.IsTrue(BrotliEncoder.TryCompress(Content, packed, out var packedLength, quality: 1, window: 22));

        var file = new ArrayBufferWriter<byte>();
        file.Write(new byte[48]);
        foreach (var table in Tables)
        {
            var known = Array.IndexOf(s_knownTags, table.Tag);
            file.Write([(byte)(table.Form << 6 | (known < 0 ? 63 : known))]);
            file.Write(known < 0 ? Encoding.Latin1.GetBytes(table.Tag) : []);
            WriteBase128(file, table.Length);
            if (table.TransformedLength is { } length)
            {
                WriteBase128(file, length);
            }
        }
        file.Write(Fonts);
        file.Write(packed.AsSpan(0, packedLength));

        var description = AddBlock(file, Blocks.Description);
        var privateBlock = AddBlock(file, Blocks.Private);
        file.Write(new byte[-file.WrittenCount & 3]);

        var result = file.WrittenSpan.ToArray();
        "wOF2"u8.CopyTo(result);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(4), Version);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(8), result.Length);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(12), (ushort)Tables.Count);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(20), packedLength);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(28), description);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(32), Blocks.Description.Length);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(40), privateBlock);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(44), Blocks.Private.Length);
        return result;
    }

    private static int AddBlock(ArrayBufferWriter<byte> file, byte[] block)
    {
        if (block.Length == 0)
        {
            return 0;
        }
        file.Write(new byte[-file.WrittenCount & 3]);
        file.Write(block);
        return file.WrittenCount - block.Length;
    }

    private static uint ReadBase128(ReadOnlySpan<byte> file, ref int place)
    {
        uint value = 0;
        byte next;
        do
        {
            next = file[place++];
            value = value << 7 | (uint)(next & 127);
        }
        while (next >= 128);
        return value;
    }

    private static void WriteBase128(ArrayBufferWriter<byte> file, uint value)
    {
        for (var shift = 28; shift >= 0; shift -= 7)
        {
            if (value >> shift != 0 || shift == 0)
            {
                file.Write([(byte)(value >> shift & 127 | (shift > 0 ? 128u : 0))]);
            }
        }
    }
}
