using System.Text;

namespace Sixel.Protocols;

/// <summary>Frames an existing byte range without a full intermediate base64 string.</summary>
internal static class Base64Framing {
    internal static string Encode(string prefix, byte[] bytes, int offset, int count, string suffix) {
        int length = checked((int)((((long)count + 2) / 3 * 4) + prefix.Length + suffix.Length));
#if NET472
        StringBuilder result = new StringBuilder(length).Append(prefix);
        int chunkBytes = Math.Min(3072, count);
        char[] buffer = new char[(chunkBytes + 2) / 3 * 4];
        int end = offset + count;
        while (offset < end) {
            int take = Math.Min(chunkBytes, end - offset);
            int written = Convert.ToBase64CharArray(bytes, offset, take, buffer, 0);
            result.Append(buffer, 0, written);
            offset += take;
        }
        return result.Append(suffix).ToString();
#else
        return string.Create(length, (prefix, bytes, offset, count, suffix), static (output, state) => {
            state.prefix.AsSpan().CopyTo(output);
            Convert.TryToBase64Chars(state.bytes.AsSpan(state.offset, state.count),
                output[state.prefix.Length..], out int written);
            state.suffix.AsSpan().CopyTo(output[(state.prefix.Length + written)..]);
        });
#endif
    }
}
