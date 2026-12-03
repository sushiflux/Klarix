using System.Buffers.Binary;

namespace Klarix.Desktop.Ui;

/// <summary>
/// Reads the image directory of an .ico file. Klarix's icon holds PNG-compressed entries (16, 20, 24, 32, 40, 48, 64 and 256 px); the
/// window takes the PNG of the size it needs itself instead of leaving the choice to a library that may mishandle PNG entries.
/// </summary>
internal static class IcoFile
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    internal sealed record Entry(int Width, int Height, int BitCount, int Size, int Offset);

    /// <summary>The directory entries; throws <see cref="InvalidDataException"/> when the bytes are not an icon file.</summary>
    public static IReadOnlyList<Entry> Entries(ReadOnlySpan<byte> ico)
    {
        if (ico.Length < 6 || BinaryPrimitives.ReadUInt16LittleEndian(ico[..2]) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(ico[2..4]) != 1)
        {
            throw new InvalidDataException("Not an icon file.");
        }
        var count = BinaryPrimitives.ReadUInt16LittleEndian(ico[4..6]);
        if (ico.Length < 6 + 16 * count) throw new InvalidDataException("The icon directory is cut off.");
        var entries = new List<Entry>(count);
        for (var i = 0; i < count; i++)
        {
            var e = ico.Slice(6 + 16 * i, 16);
            // 0 stands for 256
            var width = e[0] == 0 ? 256 : e[0];
            var height = e[1] == 0 ? 256 : e[1];
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(e[8..12]);
            var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(e[12..16]);
            if (offset < 0 || size < 0 || offset + size > ico.Length) throw new InvalidDataException("An icon image lies outside the file.");
            entries.Add(new Entry(width, height, BinaryPrimitives.ReadUInt16LittleEndian(e[6..8]), size, offset));
        }
        return entries;
    }

    /// <summary>The sizes in the file, ascending.</summary>
    public static IReadOnlyList<int> Sizes(ReadOnlySpan<byte> ico) => [.. Entries(ico).Select(e => e.Width).Order()];

    /// <summary>The entry to draw at <paramref name="size"/> px: the smallest one that is at least that big, else the biggest.</summary>
    public static Entry Pick(IReadOnlyList<Entry> entries, int size) =>
        entries.Where(e => e.Width >= size).OrderBy(e => e.Width).FirstOrDefault() ?? entries.OrderByDescending(e => e.Width).First();

    public static bool IsPng(ReadOnlySpan<byte> ico, Entry entry) =>
        entry.Size >= 8 && ico.Slice(entry.Offset, 8).SequenceEqual(PngSignature);
}
