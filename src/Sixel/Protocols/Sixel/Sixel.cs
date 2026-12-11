using System.Runtime.CompilerServices;
using System.Text;
using Sixel.Terminal;
namespace Sixel.Protocols;

public static partial class Sixel {
    // Backends supply RGBA pixel runs row by row; palette assignment and band
    // encoding are independent of the image library.
    //
    // A band is six pixel rows. Usually each colour used in the band is written once:
    // "#n" followed by its sixel columns, colours separated by "$" (return to the
    // band start) and bands by "-". Transparent pixels are never painted, gaps
    // inside a colour are skipped with "?" and nothing is written after a colour's
    // last painted column. Compared with one pass per pixel row this writes each
    // painted column once per colour instead of up to six times. High-entropy
    // bands can be shorter and faster as row runs when colours rarely repeat.
    private sealed class FrameEncoder : IDisposable {
        private const int MaximumCachedCapacity = 65536;
        private const int MaximumCachedBytes = 256 * 1024;
        private const int MaximumSharedBytes = 8 * 1024 * 1024;
        private const int BandHeight = 6;
        private const int MaximumDenseColors = 24;
        private const int MaximumDenseBytes = 512 * 1024;
        private const int MinimumRowColors = 24;
        private const char SixelBase = '?';
        [ThreadStatic]
        private static FrameEncoder? cached;
        private static FrameEncoder? shared;
        private readonly StringBuilder data;
        private readonly StringBuilder paletteData;
        private readonly Dictionary<uint, int> palette = new(256);
        // A bounded shortcut for repeated RGB lookups; hash collisions still use the dictionary.
        private readonly ColorEntry[] colorCache = new ColorEntry[1024];
        private int width;
        private int height;
        private int row;
        private int column;
        private int bandRowStart;
        private bool inUse;

        /// <summary>Whether any pixel of the frame was transparent (left unpainted).</summary>
        internal bool HasTransparency { get; private set; }

        // Palette index per pixel for the current band, row-major; -1 is transparent.
        private int[] band = [];
        // Per colour: first and last entry of its column list in the current band.
        private int[] colorHead = [];
        private int[] colorTail = [];
        // Colours in the order they first appear in the band.
        private int[] bandColors = [];
        private int bandColorCount;
        // Column entries: one per colour per column, at most six per column.
        private int[] entryColumn = [];
        private int[] entryNext = [];
        private byte[] entryBits = [];
        // Bounded palettes use contiguous column masks instead of linked sparse entries.
        private byte[] denseBand = [];

        private FrameEncoder(int capacity) {
            data = new StringBuilder(capacity);
            // Quantized images normally need at most 256 palette entries. Grow for
            // unquantized input instead of reserving an image-sized palette buffer.
            paletteData = new StringBuilder(Math.Min(capacity / 2, 8192));
        }

        internal static FrameEncoder Rent(int width, int height) {
            // Sparse/flat frames need little output even when their pixel area is large.
            long pixels = (long)width * height;
            long bandBytes = (long)width * BandHeight * ((3 * sizeof(int)) + sizeof(byte));
            // A palette selector and row terminator can expand one pixel to six characters.
            bool needsShared = pixels > MaximumCachedCapacity / 6 || bandBytes > MaximumCachedBytes;
            FrameEncoder? encoder = needsShared ? Interlocked.Exchange(ref shared, null) : null;
            if (encoder is null) {
                encoder = cached;
                cached = null;
                encoder ??= Interlocked.Exchange(ref shared, null);
                encoder ??= new FrameEncoder((int)Math.Min(pixels / 4, 8192));
            }
            encoder.Reset(width, height);
            return encoder;
        }

        private void Reset(int width, int height) {
            data.Clear();
            paletteData.Clear();
            palette.Clear();
            Array.Clear(colorCache, 0, colorCache.Length);
            this.width = width;
            this.height = height;
            row = 0;
            column = 0;
            bandRowStart = 0;
            bandColorCount = 0;
            HasTransparency = false;
            int bandLength = checked(width * BandHeight);
            if (band.Length < bandLength) {
                band = new int[bandLength];
                entryColumn = new int[bandLength];
                entryNext = new int[bandLength];
                entryBits = new byte[bandLength];
            }
            // A failed encode can leave colour lists linked; start every frame clean.
            for (int index = 0; index < colorHead.Length; index++) {
                colorHead[index] = -1;
                colorTail[index] = -1;
            }
            inUse = true;
            paletteData.StartSixel(width, height);
        }

        public void Dispose() {
            if (!inUse) {
                return;
            }
            inUse = false;
            // Small workspaces stay local. Keep at most one larger workspace across
            // all threads (at most 8 MiB of buffers), rather than one per runspace.
            // A checked-out workspace is absent from both caches until encoding ends.
            if (palette.Count > 256) {
                return;
            }
            long bufferBytes = ((long)data.Capacity + paletteData.Capacity) * sizeof(char) +
                ((long)band.Length + colorHead.Length + colorTail.Length + bandColors.Length +
                    entryColumn.Length + entryNext.Length) * sizeof(int) + entryBits.Length + denseBand.Length + colorCache.Length * (sizeof(uint) + sizeof(int));
            if (data.Capacity <= MaximumCachedCapacity && paletteData.Capacity <= 8192 && bufferBytes <= MaximumCachedBytes) {
                cached ??= this;
            }
            else if (bufferBytes <= MaximumSharedBytes) {
                _ = Interlocked.CompareExchange(ref shared, this, null);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Pixel(byte red, byte green, byte blue, byte alpha, int count) {
            int color = -1;
            if (alpha != 0) {
                uint rgb = (uint)(red | (green << 8) | (blue << 16));
                if (!TryGetColor(rgb, out color)) {
                    color = AddColor(rgb, red, green, blue);
                    ref ColorEntry entry = ref colorCache[(int)(unchecked(rgb * 2654435761u) >> 22)];
                    entry.Color = rgb;
                    entry.Index = color + 1;
                }
            }
            else {
                HasTransparency = true;
            }
            int start = bandRowStart + column;
            if (count == 1) {
                band[start] = color;
            }
            else {
#if NET8_0_OR_GREATER
                band.AsSpan(start, count).Fill(color);
#else
                int end = start + count;
                for (int index = start; index < end; index++) {
                    band[index] = color;
                }
#endif
            }
            column += count;
        }

        private struct ColorEntry {
            internal uint Color;
            internal int Index;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool TryGetColor(uint rgb, out int color) {
            ref ColorEntry entry = ref colorCache[(int)(unchecked(rgb * 2654435761u) >> 22)];
            if (entry.Index != 0 && entry.Color == rgb) {
                color = entry.Index - 1;
                return true;
            }
            if (palette.TryGetValue(rgb, out color)) {
                entry.Color = rgb;
                entry.Index = color + 1;
                return true;
            }
            return false;
        }
        private int AddColor(uint rgb, byte red, byte green, byte blue) {
            int color = palette.Count;
            palette.Add(rgb, color);
            paletteData.AddColorToPalette(red, green, blue, color);
            EnsureColorCapacity(palette.Count);
            return color;
        }

        internal void EndRow() {
            row++;
            column = 0;
            if (row % BandHeight == 0 || row == height) {
                WriteBand(((row - 1) % BandHeight) + 1);
                bandRowStart = 0;
                if (row < height) {
                    data.Append(Constants.SixelDECGNL);
                }
            }
            else {
                bandRowStart += width;
            }
        }

        internal string Finish() {
            data.AppendExitSixel();
#if NET472
            return paletteData.Append(data).ToString();
#else
            return string.Create(checked(paletteData.Length + data.Length), this, static (output, encoder) => {
                int prefix = encoder.paletteData.Length;
                encoder.paletteData.CopyTo(0, output, prefix);
                encoder.data.CopyTo(0, output[prefix..], encoder.data.Length);
            });
#endif
        }

        private void EnsureColorCapacity(int count) {
            if (colorHead.Length >= count) {
                return;
            }
            int capacity = Math.Max(count, Math.Max(256, colorHead.Length * 2));
            int previous = colorHead.Length;
            Array.Resize(ref colorHead, capacity);
            Array.Resize(ref colorTail, capacity);
            Array.Resize(ref bandColors, capacity);
            for (int index = previous; index < capacity; index++) {
                colorHead[index] = -1;
                colorTail[index] = -1;
            }
        }

        /// <summary>Encodes the first <paramref name="rows"/> rows of the band buffer.</summary>
        private void WriteBand(int rows) {
            if (palette.Count >= MinimumRowColors && PreferRowRuns(rows)) {
                WriteRowRuns(rows);
                return;
            }
            if (palette.Count <= MaximumDenseColors && (long)palette.Count * width <= MaximumDenseBytes) {
                WriteDenseBand(rows);
                return;
            }
            WriteSparseBand(rows);
        }

        private void WriteSparseBand(int rows) {
            int entries = 0;
            bandColorCount = 0;
            // Column-major so each colour's entries are linked in column order.
            for (int x = 0; x < width; x++) {
                for (int y = 0; y < rows; y++) {
                    int color = band[(y * width) + x];
                    if (color < 0) {
                        continue;
                    }
                    byte bit = (byte)(1 << y);
                    int tail = colorTail[color];
                    if (tail >= 0 && entryColumn[tail] == x) {
                        entryBits[tail] |= bit;
                        continue;
                    }
                    if (tail < 0) {
                        colorHead[color] = entries;
                        bandColors[bandColorCount++] = color;
                    }
                    else {
                        entryNext[tail] = entries;
                    }
                    entryColumn[entries] = x;
                    entryBits[entries] = bit;
                    entryNext[entries] = -1;
                    colorTail[color] = entries;
                    entries++;
                }
            }

            for (int index = 0; index < bandColorCount; index++) {
                int color = bandColors[index];
                if (index > 0) {
                    data.Append(Constants.SixelDECGCR);
                }
                data.Append(Constants.SixelColorStart).Append(color);
                int position = 0;
                int entry = colorHead[color];
                while (entry >= 0) {
                    int x = entryColumn[entry];
                    byte bits = entryBits[entry];
                    if (x > position) {
                        data.AppendRun(SixelBase, x - position);
                    }
                    int run = 1;
                    int next = entryNext[entry];
                    while (next >= 0 && entryColumn[next] == x + run && entryBits[next] == bits) {
                        run++;
                        next = entryNext[next];
                    }
                    data.AppendRun((char)(SixelBase + bits), run);
                    position = x + run;
                    entry = next;
                }
                colorHead[color] = -1;
                colorTail[color] = -1;
            }
        }

        private bool PreferRowRuns(int rows) {
            // Sampling chooses a lossless wire representation, never different pixels.
            // Rows suit bands with little horizontal or vertical colour repetition.
            const int sampleCount = 32;
            if (width < sampleCount * 2) {
                return false;
            }
            int matches = 0;
            int rowPairs = rows * (rows - 1) / 2;
            int comparisons = sampleCount * rowPairs + (sampleCount - 1) * rows;
            // Smaller palettes repeat by chance more often. Allow twice their
            // uniform collision rate; correlated bands still keep colour planes.
            int maximumMatches = comparisons / Math.Min(64, palette.Count / 2);
            for (int sample = 0; sample < sampleCount; sample++) {
                int x = (int)((long)sample * (width - 1) / (sampleCount - 1));
                for (int y = 0; y < rows; y++) {
                    int color = band[y * width + x];
                    if (color < 0) {
                        return false;
                    }
                    if (x + 1 < width) {
                        if (band[y * width + x + 1] == color) {
                            matches++;
                        }
                    }
                    for (int previous = 0; previous < y; previous++) {
                        if (band[previous * width + x] == color) {
                            matches++;
                        }
                    }
                }
                // Once the final budget is exceeded, later samples cannot change the choice.
                if (matches > maximumMatches) {
                    return false;
                }
            }
            return true;
        }

        private void WriteRowRuns(int rows) {
            for (int y = 0; y < rows; y++) {
                if (y > 0) {
                    data.Append(Constants.SixelDECGCR);
                }
                char[] pixels = RowColorSelectors.Pixels[y];
                int offset = y * width;
                int end = width;
                while (end > 0 && band[offset + end - 1] < 0) {
                    end--;
                }
                char sixel = (char)(SixelBase + (1 << y));
                for (int x = 0; x < end;) {
                    int color = band[offset + x];
                    int run = 1;
                    if (x + 1 < end && band[offset + x + 1] == color) {
#if NET8_0_OR_GREATER
                        int different = band.AsSpan(offset + x + 2, end - x - 2).IndexOfAnyExcept(color);
                        run = different < 0 ? end - x : different + 2;
#else
                        while (x + run < end && band[offset + x + run] == color) {
                            run++;
                        }
#endif
                    }
                    if (color < 0) {
                        data.AppendRun(SixelBase, run);
                    }
                    else if (run == 1 && (uint)color < (uint)RowColorSelectors.Values.Length) {
                        int tokenStart = color * RowColorSelectors.PixelStride;
                        int tokenLength = RowColorSelectors.Values[color].Length + 1;
#if NET8_0_OR_GREATER
                        data.Append(pixels.AsSpan(tokenStart, tokenLength));
#else
                        data.Append(pixels, tokenStart, tokenLength);
#endif
                    }
                    else {
                        AppendColor(data, color);
                        data.AppendRun(sixel, run);
                    }
                    x += run;
                }
            }
        }

        private void WriteDenseBand(int rows) {
            int length = checked(palette.Count * width);
            if (denseBand.Length < length) {
                denseBand = new byte[length];
            }
            else {
                Array.Clear(denseBand, 0, length);
            }
            bandColorCount = 0;
            for (int x = 0; x < width; x++) {
                for (int y = 0; y < rows; y++) {
                    int color = band[(y * width) + x];
                    if (color < 0) {
                        continue;
                    }
                    if (colorTail[color] < 0) {
                        bandColors[bandColorCount++] = color;
                    }
                    denseBand[(color * width) + x] |= (byte)(1 << y);
                    colorTail[color] = x + 1;
                }
            }
            for (int index = 0; index < bandColorCount; index++) {
                int color = bandColors[index];
                if (index > 0) {
                    data.Append(Constants.SixelDECGCR);
                }
                data.Append(Constants.SixelColorStart).Append(color);
                int offset = color * width;
                int end = colorTail[color];
                for (int x = 0; x < end;) {
                    byte bits = denseBand[offset + x];
                    int run = 1;
                    if (x + 1 < end && denseBand[offset + x + 1] == bits) {
#if NET8_0_OR_GREATER
                        int different = denseBand.AsSpan(offset + x + 2, end - x - 2).IndexOfAnyExcept(bits);
                        run = different < 0 ? end - x : different + 2;
#else
                        while (x + run < end && denseBand[offset + x + run] == bits) {
                            run++;
                        }
#endif
                    }
                    data.AppendRun((char)(SixelBase + bits), run);
                    x += run;
                }
                colorTail[color] = -1;
            }
        }
    }

    // Row runs can select a colour for every pixel. Avoid formatting those IDs repeatedly.
    private static class RowColorSelectors {
        // "#255" plus one sixel character. Six bounded tables avoid formatting or
        // separate selector/pixel writes for the common single-pixel row run.
        internal const int PixelStride = 5;
        internal static readonly string[] Values = Create();
        internal static readonly char[][] Pixels = CreatePixels();
        private static char[][] CreatePixels() {
            char[][] pixels = new char[6][];
            for (int row = 0; row < pixels.Length; row++) {
                char[] colors = new char[Values.Length * PixelStride];
                for (int color = 0; color < Values.Length; color++) {
                    string selector = Values[color];
                    int start = color * PixelStride;
                    selector.CopyTo(0, colors, start, selector.Length);
                    colors[start + selector.Length] = (char)('?' + (1 << row));
                }
                pixels[row] = colors;
            }
            return pixels;
        }
        private static string[] Create() {
            string[] selectors = new string[256];
            for (int color = 0; color < selectors.Length; color++) {
                selectors[color] = "#" + color.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return selectors;
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AppendColor(StringBuilder builder, int color) {
        if ((uint)color < (uint)RowColorSelectors.Values.Length) {
            builder.Append(RowColorSelectors.Values[color]);
        }
        else {
            builder.Append(Constants.SixelColorStart).Append(color);
        }
    }
    private static void AddColorToPalette(this StringBuilder sixelBuilder, byte red, byte green, byte blue, int colorIndex) {
        // rgb 0-255 needs to be translated to 0-100 for sixel, rounded to nearest.
        (int r, int g, int b) = (
            ((red * 100) + 127) / 255,
            ((green * 100) + 127) / 255,
            ((blue * 100) + 127) / 255
        );

        _ = sixelBuilder
        .Append(Constants.SixelColorStart)
        .Append(colorIndex)
        .Append(Constants.SixelColorParam)
        .Append(r)
        .Append(Constants.Divider)
        .Append(g)
        .Append(Constants.Divider)
        .Append(b);
    }

    /// <summary>Writes a sixel repeated <paramref name="count"/> times; "!n" only when it is shorter.</summary>
    private static void AppendRun(this StringBuilder sixelBuilder, char sixel, int count) {
        if (count == 1) {
            _ = sixelBuilder.Append(sixel);
            return;
        }
        if (count <= 3) {
            _ = sixelBuilder.Append(sixel, count);
            return;
        }
        _ = sixelBuilder
        .Append(Constants.SixelRepeat)
        .Append(count)
        .Append(sixel);
    }

    private static void AppendExitSixel(this StringBuilder sixelBuilder) {
        _ = sixelBuilder
        .Append(Constants.ST);
    }

    private static void StartSixel(this StringBuilder sixelBuilder, int width, int height) {
        _ = sixelBuilder
        .Append(Constants.SixelStart)
        .Append(Constants.SixelRaster)
        .Append(width)
        .Append(Constants.Divider)
        .Append(height)
        .Append(Constants.SixelTransparentColor);
    }
}
