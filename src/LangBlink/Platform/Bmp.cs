using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using static Windows.Win32.PInvoke;

namespace LangBlink.Platform;

// Writes 32-bit BMP files with plain Win32 calls, as Log does: the bubbles of --dump and the sheets of tools/Sheet.
internal static unsafe class Bmp
{
    const int FileHeader = 14, InfoHeader = 40, V5Header = 124;

    // Pixels are BGRA, row after row from the top. With alpha a version 5 header marks the fourth byte as alpha; without,
    // the classic header that every viewer reads leaves it unused. False when the file could not be written.
    public static bool Write(string path, ReadOnlySpan<uint> pixels, int width, int height, bool alpha)
    {
        int headers = FileHeader + (alpha ? V5Header : InfoHeader), bytes = width * height * 4;
        Span<byte> head = stackalloc byte[FileHeader + V5Header];
        head.Clear();
        head[0] = (byte)'B';
        head[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(head[2..], headers + bytes);
        BinaryPrimitives.WriteInt32LittleEndian(head[10..], headers);
        Span<byte> info = head[FileHeader..];
        BinaryPrimitives.WriteInt32LittleEndian(info, alpha ? V5Header : InfoHeader);
        BinaryPrimitives.WriteInt32LittleEndian(info[4..], width);
        // positive: rows from the bottom, which every reader takes
        BinaryPrimitives.WriteInt32LittleEndian(info[8..], height);
        BinaryPrimitives.WriteInt16LittleEndian(info[12..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(info[14..], 32);
        // BI_BITFIELDS or BI_RGB
        BinaryPrimitives.WriteInt32LittleEndian(info[16..], alpha ? 3 : 0);
        BinaryPrimitives.WriteInt32LittleEndian(info[20..], bytes);
        // 96 DPI in pixels per metre
        BinaryPrimitives.WriteInt32LittleEndian(info[24..], 3780);
        BinaryPrimitives.WriteInt32LittleEndian(info[28..], 3780);
        if (alpha)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(info[40..], 0x00FF0000);
            BinaryPrimitives.WriteUInt32LittleEndian(info[44..], 0x0000FF00);
            BinaryPrimitives.WriteUInt32LittleEndian(info[48..], 0x000000FF);
            BinaryPrimitives.WriteUInt32LittleEndian(info[52..], 0xFF000000);
            // LCS_sRGB, and LCS_GM_IMAGES as the rendering intent
            BinaryPrimitives.WriteUInt32LittleEndian(info[56..], 0x73524742);
            BinaryPrimitives.WriteUInt32LittleEndian(info[108..], 4);
        }

        HANDLE file = CreateFile(path, (uint)FILE_ACCESS_RIGHTS.FILE_GENERIC_WRITE, 0, null,
            FILE_CREATION_DISPOSITION.CREATE_ALWAYS, FILE_FLAGS_AND_ATTRIBUTES.FILE_ATTRIBUTE_NORMAL, default);
        if (file == HANDLE.INVALID_HANDLE_VALUE)
            return false;
        bool written = WriteFile(file, head[..headers]);
        for (int y = height - 1; written && y >= 0; y--)
            written = WriteFile(file, MemoryMarshal.AsBytes(pixels.Slice(y * width, width)));
        CloseHandle(file);
        return written;
    }
}
