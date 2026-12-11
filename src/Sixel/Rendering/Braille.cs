#if !NET472

using System.Text;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Sixel.Protocols;

public static class Braille {
    // Braille dot bit for each sample in a 2x4 cell, indexed by (dx * 4) + dy.
    private static ReadOnlySpan<byte> DotBit => [0, 1, 2, 6, 3, 4, 5, 7];

    public static (ImageSize Size, string Data) ImageToBraille(Image<Rgba32> image, int maxCellWidth, int maxCellHeight) {
        ImageSize imageSize = SizeHelperDev.GetBrailleTargetSize(image, maxCellWidth, maxCellHeight);
        Image<Rgba32> resizedImage = ResizerDev.ResizeForBraille(image, imageSize);
        ImageFrame<Rgba32> targetFrame = resizedImage.Frames[0];
        return (imageSize, ProcessFrameBraille(targetFrame));
    }
    private static string ProcessFrameBraille(ImageFrame<Rgba32> frame) {
        StringBuilder _buffer = new();
        int width = frame.Width;
        int height = frame.Height;

        frame.ProcessPixelRows(rows => {
            for (int y = 0; y < height; y += 4) {
                ReadOnlySpan<Rgba32> row0 = rows.GetRowSpan(y);
                ReadOnlySpan<Rgba32> row1 = y + 1 < height ? rows.GetRowSpan(y + 1) : default;
                ReadOnlySpan<Rgba32> row2 = y + 2 < height ? rows.GetRowSpan(y + 2) : default;
                ReadOnlySpan<Rgba32> row3 = y + 3 < height ? rows.GetRowSpan(y + 3) : default;
                // Adjacent colored cells can combine reset and foreground in one SGR.
                bool needsReset = false;
                for (int x = 0; x < width; x += 2) {
                    int dotBits = 0;
                    int colorWeightSum = 0;
                    int rSum = 0;
                    int gSum = 0;
                    int bSum = 0;

                    for (int dx = 0; dx < 2; dx++) {
                        for (int dy = 0; dy < 4; dy++) {
                            int sampleX = x + dx;
                            int sampleY = y + dy;

                            if (sampleX >= width || sampleY >= height) {
                                continue;
                            }

                            ReadOnlySpan<Rgba32> sampleRow = dy switch {
                                0 => row0,
                                1 => row1,
                                2 => row2,
                                _ => row3
                            };
                            ref readonly Rgba32 px = ref sampleRow[sampleX];
                            bool on = !IsTransparent(px);
                            if (on) {
                                dotBits |= 1 << DotBit[(dx * 4) + dy];
                                int alphaWeight = px.A;
                                rSum += px.R * alphaWeight;
                                gSum += px.G * alphaWeight;
                                bSum += px.B * alphaWeight;
                                colorWeightSum += alphaWeight;
                            }
                        }
                    }

                    if (dotBits == 0) {
                        if (needsReset) {
                            _buffer.Append(Constants.Reset);
                            needsReset = false;
                        }
                        _ = _buffer.Append(' ');
                    }
                    else {
                        int safeWeight = Math.Max(1, colorWeightSum);
                        byte R = (byte)(rSum / safeWeight);
                        byte G = (byte)(gSum / safeWeight);
                        byte B = (byte)(bSum / safeWeight);
                        int codepoint = 0x2800 + dotBits;
                        _buffer.AppendCodepoint(codepoint, R, G, B, needsReset);
                        needsReset = true;
                    }
                }

                if (needsReset) {
                    _buffer.Append(Constants.Reset);
                }
                _ = _buffer.AppendLine();
            }
        });

        return _buffer.ToString();
    }
    private static void AppendCodepoint(this StringBuilder Builder, int codepoint, byte r, byte g, byte b, bool resetBefore) {
        // The caller handles resets between cells and at the row boundary.
        _ = Builder.
        Append(resetBefore ? "\x1b[0;38;2;" : "\x1b[38;2;").
        Append(r).
        Append(';').
        Append(g).
        Append(';').
        Append(b).
        Append('m').
        Append((char)codepoint);
    }

    // private static bool IsTransparent(Rgba32 pixel) => pixel.A == 0;
    private static bool IsTransparent(Rgba32 pixel) {
        if (pixel.A <= 8) {
            return true;
        }
        if (pixel.A >= 240) {
            return false;
        }

        float luminance = ((0.299f * pixel.R) + (0.587f * pixel.G) + (0.114f * pixel.B)) / 255f;
        return (pixel.A < 32 && luminance < 0.15f) ||
                (pixel.A < 64 && pixel.R < 12 && pixel.G < 12 && pixel.B < 12) ||
                (pixel.A < 128 && luminance < 0.05f) ||
                (pixel.A < 240 && luminance < 0.01f);
    }
}
#endif
