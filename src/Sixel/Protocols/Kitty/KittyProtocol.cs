using System.Globalization;
using System.IO.Compression;
#if !NET472
using System.Buffers;
#endif

namespace Sixel.Protocols;

/// <summary>Kitty graphics wire encoder. Does not access the terminal or consume responses.</summary>
public static class KittyProtocol {
    private const string Escape = "\u001b";

    /// <summary>
    /// Encodes one complete command. Controls are case-sensitive key=value pairs.
    /// Payload is image bytes for direct transfers, or UTF-8 file/shared-memory names otherwise.
    /// Compression, when requested with o=z, is applied to direct payloads here.
    /// </summary>
    public static string Encode(IEnumerable<string> control, byte[]? payload = null, bool tmux = false, int chunkSize = 4096) {
        using StringWriter writer = new StringWriter(CultureInfo.InvariantCulture);
        WriteTo(writer, control, payload, tmux, chunkSize);
        return writer.ToString();
    }

    /// <summary>Writes complete packets without building a second full base64/output string. Does not close the writer.</summary>
    public static void WriteTo(TextWriter writer, IEnumerable<string> control, byte[]? payload = null, bool tmux = false, int chunkSize = 4096) {
        WriteRange(writer, control, new ArraySegment<byte>(payload ?? []), tmux, chunkSize);
    }

    // The encoder owns this managed range for the duration of this synchronous write.
    // Its Count can be smaller than the underlying PNG stream buffer's capacity.
    internal static void WriteRange(TextWriter writer, IEnumerable<string> control, ArraySegment<byte> payload, bool tmux = false, int chunkSize = 4096) {
        ThrowHelper.ThrowIfNull(writer);
        if (chunkSize < 4 || chunkSize > 4096 || chunkSize % 4 != 0) {
            throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be a multiple of four between 4 and 4096.");
        }
        ThrowHelper.ThrowIfNull(control);
        List<string> entries = control.ToList();
        if (IsFeatureQuery(entries)) {
            if (payload.Count != 0) {
                throw new ArgumentException("A feature query (a=q with e) carries no payload.", nameof(payload));
            }
            WriteFeatureQuery(writer, entries, null, tmux);
            return;
        }
        Dictionary<char, string> values = ParseEntries(entries);
        char action = values.TryGetValue('a', out string? a) ? a[0] : 't';
        bool transmission = action is 't' or 'T' or 'q' or 'f';
        bool direct = !values.TryGetValue('t', out string? medium) || medium == "d";
        string allowed = action switch {
            't' or 'q' => "aqftsvSOiIopN",
            'T' => "aqftsvSOiIopNxywhXYcrCUzPQHV",
            'f' => "aqftsvSOiIoNxycrzXY",
            'p' => "aqiIpxywhXYcrCUzPQHV",
            'd' => "aqdiIpxyzr",
            'a' => "aqiIsrzcv",
            'c' => "aqiIcrxywhXYC",
            _ => string.Empty
        };
        if (values.Keys.Any(key => !allowed.Contains(key))) {
            throw new ArgumentException("A control is not valid for this action.", nameof(control));
        }
        if (action == 'f' && values.TryGetValue('f', out string? frameFormat) && frameFormat is "8" or "16") {
            throw new ArgumentException("Indexed formats do not support animation frames.", nameof(control));
        }
        if (transmission != (payload.Count > 0)) {
            throw new ArgumentException("Transmission commands require a payload; control commands cannot carry one.", nameof(payload));
        }
        if (values.ContainsKey('i') && values.ContainsKey('I')) {
            throw new ArgumentException("Specify either i (image ID) or I (image number), not both.", nameof(control));
        }
        if (action == 'q' && !HasNonzero(values, 'i')) {
            throw new ArgumentException("Queries require a nonzero image ID (i).", nameof(control));
        }
        if (action is 'p' or 'f' or 'a' or 'c' && !HasNonzero(values, 'i') && !HasNonzero(values, 'I')) {
            throw new ArgumentException("This action requires a nonzero image ID or image number.", nameof(control));
        }
        if (HasNonzero(values, 'U') && HasNonzero(values, 'P')) {
            throw new ArgumentException("Virtual placements cannot be relative placements.", nameof(control));
        }
        if (transmission && (!values.TryGetValue('f', out string? format) || format != "100") &&
            (!HasNonzero(values, 's') || !HasNonzero(values, 'v'))) {
            throw new ArgumentException("Raw RGB/RGBA transfers require positive s and v pixel dimensions.", nameof(control));
        }
        if (action == 'a' && values.TryGetValue('s', out string? state) && state is not ("0" or "1" or "2" or "3")) {
            throw new ArgumentException("Animation state s must be 0, 1, 2, or 3.", nameof(control));
        }
        if (action == 'f' && values.TryGetValue('X', out string? blend) && blend is not ("0" or "1")) {
            throw new ArgumentException("Frame blending X must be 0 or 1.", nameof(control));
        }
        if (transmission && direct && (!values.TryGetValue('f', out string? pixelFormat) || pixelFormat != "100")) {
            ulong expected = (ulong)uint.Parse(values['s'], CultureInfo.InvariantCulture) * uint.Parse(values['v'], CultureInfo.InvariantCulture);
            int channels = pixelFormat switch {
                "8" => 1,
                "16" => 2,
                "24" => 3,
                _ => 4
            };
            if (expected > (ulong)(int.MaxValue / channels) || payload.Count != (long)expected * channels) {
                throw new ArgumentException("Raw payload length does not match s, v, and f.", nameof(payload));
            }
        }
        if (transmission && !direct && values.TryGetValue('f', out string? referenceFormat) && referenceFormat == "100" &&
            values.ContainsKey('o') && !HasNonzero(values, 'S')) {
            throw new ArgumentException("Compressed PNG references require S, the uncompressed PNG byte count.", nameof(control));
        }
        if (!values.TryGetValue('q', out string? quiet)) {
            quiet = action == 'q' ? "0" : "2";
            values.Add('q', quiet);
        }

        byte[] data = payload.Array ?? [];
        int dataOffset = payload.Offset;
        int dataLength = payload.Count;
        if (transmission && direct && values.TryGetValue('o', out string? compression) && compression == "z") {
            if (values.TryGetValue('f', out string? compressedFormat) && compressedFormat == "100") {
                values['S'] = dataLength.ToString(CultureInfo.InvariantCulture);
            }
            ArraySegment<byte> compressed = CompressBuffer(data, dataOffset, dataLength);
            data = compressed.Array!;
            dataOffset = compressed.Offset;
            dataLength = compressed.Count;
        }
        if (!direct && dataLength > 3072) {
            throw new ArgumentException("Encoded transfer names cannot exceed 4096 bytes.", nameof(payload));
        }
        string header = string.Join(",", values.Select(pair => pair.Key + "=" + pair.Value));
        string continuation = (action == 'f' ? "a=f," : string.Empty) + "q=" + quiet;
        int bytesPerChunk = direct ? chunkSize / 4 * 3 : dataLength;
        int bufferLength = (Math.Min(bytesPerChunk, dataLength) + 2) / 3 * 4;
        // One reusable buffer per command, rather than base64 and packet strings per chunk.
        // Validated controls and base64 cannot contain ESC: only the framing needs tmux escaping.
#if NET472
        char[] buffer = bufferLength == 0 ? [] : new char[bufferLength];
#else
        char[] buffer = bufferLength == 0 ? [] : ArrayPool<char>.Shared.Rent(bufferLength);
#endif
        try {
            int position = 0;
            do {
                int count = Math.Min(bytesPerChunk, dataLength - position);
                bool more = position + count < dataLength;
                writer.Write(tmux ? "\u001bPtmux;\u001b\u001b_G" : "\u001b_G");
                writer.Write(position == 0 ? header : continuation);
                if (transmission && direct) {
                    writer.Write(more ? ",m=1" : ",m=0");
                }
                if (transmission) {
                    int written = Convert.ToBase64CharArray(data, dataOffset + position, count, buffer, 0);
                    writer.Write(';');
                    writer.Write(buffer, 0, written);
                }
                writer.Write(tmux ? "\u001b\u001b\\\u001b\\" : "\u001b\\");
                position += count;
            } while (position < dataLength);
        }
        finally {
#if !NET472
            if (bufferLength != 0) {
                ArrayPool<char>.Shared.Return(buffer);
            }
#endif
        }
    }

    // Feature query: a=q,e=<action> lists another action's keys (with placeholder
    // values) and the terminal echoes back the ones it supports. Only syntax is checked.
    private static void WriteFeatureQuery(TextWriter writer, List<string> control, byte[]? payload, bool tmux) {
        if (payload is { Length: > 0 }) {
            throw new ArgumentException("A feature query (a=q with e) carries no payload.", nameof(payload));
        }
        Dictionary<char, string> values = ParseFeatureQuery(control);
        string header = string.Join(",", control) + (values.ContainsKey('q') ? string.Empty : ",q=0");
        string packet = Escape + "_G" + header + Escape + "\\";
        writer.Write(tmux ? Escape + "Ptmux;" + packet.Replace(Escape, Escape + Escape) + Escape + "\\" : packet);
    }

    private static Dictionary<char, string> ParseFeatureQuery(List<string> control) {
        HashSet<char> keys = new HashSet<char>();
        foreach (string entry in control) {
            if (entry is null || entry.Length < 3 || entry[1] != '=' || !IsAsciiLetter(entry[0]) || !keys.Add(entry[0]) ||
                entry.Skip(2).Any(c => !IsAsciiLetter(c) && (c < '0' || c > '9') && c != '-')) {
                throw new ArgumentException("Invalid or duplicate feature query control: " + entry, nameof(control));
            }
        }
        string feature = control.First(entry => entry.StartsWith("e=", StringComparison.Ordinal)).Substring(2);
        if (feature.Length != 1 || !"tTqpdfac".Contains(feature[0])) {
            throw new ArgumentException("e must name one action: t, T, q, p, d, f, a or c.", nameof(control));
        }
        Dictionary<char, string> ids = control.Where(entry => entry[0] is 'i' or 'I').ToDictionary(entry => entry[0], entry => entry.Substring(2));
        if (!HasNonzero(ids, 'i') || ids.ContainsKey('I')) {
            throw new ArgumentException("Feature queries require a nonzero image ID (i), without I.", nameof(control));
        }
        Dictionary<char, string> values = control.ToDictionary(entry => entry[0], entry => entry.Substring(2));
        if (values.TryGetValue('q', out string? quiet) && quiet is not ("0" or "1" or "2")) {
            throw new ArgumentException("q must be 0, 1 or 2.", nameof(control));
        }
        return values;
    }

    internal static bool IsFeatureQuery(IEnumerable<string> control) =>
        control.Contains("a=q") && control.Any(entry => entry is not null && entry.StartsWith("e=", StringComparison.Ordinal));

    private static bool IsAsciiLetter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');

    internal static Dictionary<char, string> Parse(IEnumerable<string> control) {
        ThrowHelper.ThrowIfNull(control);
        List<string> entries = control.ToList();
        if (IsFeatureQuery(entries)) {
            return ParseFeatureQuery(entries);
        }
        return ParseEntries(entries);
    }

    private static Dictionary<char, string> ParseEntries(List<string> control) {
        Dictionary<char, string> values = new Dictionary<char, string>();
        foreach (string entry in control) {
            if (entry is null || entry.Length < 3 || entry[1] != '=') {
                throw new ArgumentException("Controls must be individual case-sensitive key=value entries.", nameof(control));
            }
            char key = entry[0];
            string value = entry.Substring(2);
            bool valid = key switch {
                'a' => value.Length == 1 && "tTqpdfac".Contains(value),
                't' => value.Length == 1 && "dfts".Contains(value),
                'o' => value == "z",
                'd' => value.Length == 1 && "aAcCnNiIpPqQrRxXyYzZfF".Contains(value),
                'f' => value is "8" or "16" or "24" or "32" or "100",
                'q' => value is "0" or "1" or "2",
                'C' or 'U' => value is "0" or "1",
                'z' or 'H' or 'V' => int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _),
                _ => "svSOiIpxywhXYcrPQN".Contains(key) &&
                    uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _)
            };
            if (!valid || !values.TryAdd(key, value)) {
                throw new ArgumentException("Invalid, duplicate, or encoder-owned control: " + entry, nameof(control));
            }
        }
        return values;
    }

    private static bool HasNonzero(Dictionary<char, string> values, char key) =>
        values.TryGetValue(key, out string? value) && uint.TryParse(value, out uint number) && number != 0;

    internal static byte[] Compress(byte[] data) => CompressBuffer(data, 0, data.Length).ToArray();

    private static ArraySegment<byte> CompressBuffer(byte[] data, int offset, int count) {
        using MemoryStream output = new MemoryStream();
#if NET472
        // RFC 1950 envelope around the RFC 1951 stream emitted by DeflateStream.
        output.WriteByte(0x78);
        output.WriteByte(0x9c);
        using (DeflateStream compressor = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true)) {
            compressor.Write(data, offset, count);
        }
        uint checksum = Adler32(data, offset, count);
        for (int shift = 24; shift >= 0; shift -= 8) {
            output.WriteByte((byte)(checksum >> shift));
        }
#else
        using (ZLibStream compressor = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true)) {
            compressor.Write(data, offset, count);
        }
#endif
        return new ArraySegment<byte>(output.GetBuffer(), 0, checked((int)output.Length));
    }

    internal static uint Adler32(byte[] data, int offset, int count) {
        uint first = 1;
        uint second = 0;
        int end = checked(offset + count);
        while (offset < end) {
            // zlib's NMAX bounds the sum before either 32-bit accumulator can overflow.
            int blockEnd = offset + Math.Min(5552, end - offset);
            while (offset < blockEnd) {
                first += data[offset++];
                second += first;
            }
            first %= 65521;
            second %= 65521;
        }
        return (second << 16) | first;
    }
}
