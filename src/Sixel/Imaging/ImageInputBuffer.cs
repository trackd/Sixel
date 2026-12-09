namespace Sixel.Terminal;

/// <summary>Retains the encoded source for protocols that can size it in the terminal.</summary>
internal static class ImageInputBuffer {
    internal static ArraySegment<byte> Read(Stream source) {
        // Subclasses may transform bytes in Read/CopyTo; bypass only the BCL type.
        if (source.GetType() == typeof(MemoryStream) && ((MemoryStream)source).TryGetBuffer(out ArraySegment<byte> bytes)) {
            source.Position = source.Length;
            return bytes;
        }
        if (source.CanSeek) {
            source.Position = 0;
        }
        using MemoryStream buffer = new();
        source.CopyTo(buffer);
        return new ArraySegment<byte>(buffer.GetBuffer(), 0, checked((int)buffer.Length));
    }

    internal static bool IsPng(ArraySegment<byte> data) {
        byte[] bytes = data.Array!;
        int start = data.Offset;
        return data.Count >= 8 && bytes[start] == 0x89 && bytes[start + 1] == (byte)'P' &&
            bytes[start + 2] == (byte)'N' && bytes[start + 3] == (byte)'G' && bytes[start + 4] == 0x0D &&
            bytes[start + 5] == 0x0A && bytes[start + 6] == 0x1A && bytes[start + 7] == 0x0A;
    }

    internal static bool IsInlineFormat(ArraySegment<byte> data) {
        if (IsPng(data)) {
            return true;
        }
        byte[] bytes = data.Array!;
        int start = data.Offset;
        if (data.Count >= 3 && bytes[start] == 0xFF && bytes[start + 1] == 0xD8 && bytes[start + 2] == 0xFF) {
            return true;
        }
        return data.Count >= 6 && bytes[start] == 'G' && bytes[start + 1] == 'I' && bytes[start + 2] == 'F' &&
            bytes[start + 3] == '8' && bytes[start + 4] is (byte)'7' or (byte)'9' && bytes[start + 5] == 'a';
    }
}
