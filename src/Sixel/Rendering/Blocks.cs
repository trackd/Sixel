#if !NET472
using System.Text;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace Sixel.Protocols;

public static class Blocks {
    private static readonly Rgba32 s_transparent = new(0, 0, 0, 0);
    public static string ImageToBlocks(Image<Rgba32> image, ImageSize imageSize) {
        int targetWidth = imageSize.Width;
        int targetHeight = imageSize.Height * 2;

        if (targetWidth <= 0 || targetHeight <= 0) {
            return string.Empty;
        }

        if (image.Width != targetWidth || image.Height != targetHeight) {
            // Resize directly to the block sampling grid.
            image.Mutate(ctx => {
                ctx.Resize(new ResizeOptions {
                    Mode = ResizeMode.BoxPad,
                    Position = AnchorPositionMode.TopLeft,
                    PadColor = Color.Transparent,
                    // *2 because each cell is 2 pixels high for halfcell blocks.
                    Size = new Size(targetWidth, targetHeight),
                    Sampler = KnownResamplers.Bicubic,
                    PremultiplyAlpha = true
                });
            });
        }

        ImageFrame<Rgba32> targetFrame = image.Frames[0];
        return ProcessFrameBlocks(targetFrame);
    }

    internal static string ProcessFrameBlocks(ImageFrame<Rgba32> frame) {
        StringBuilder _buffer = new(frame.Width * frame.Height * 6);

        frame.ProcessPixelRows(rows => {
            for (int y = 0; y < rows.Height; y += 2) {
                ReadOnlySpan<Rgba32> top = rows.GetRowSpan(y);
                ReadOnlySpan<Rgba32> bottom = y + 1 < rows.Height ? rows.GetRowSpan(y + 1) : default;
                // Merge the previous reset into the next color's SGR. Blanks and
                // line endings still receive an explicit reset to prevent bleed.
                bool needsReset = false;
                for (int x = 0; x < top.Length; x++) {
                    ref readonly Rgba32 topPixel = ref top[x];
                    ref readonly Rgba32 bottomPixel = ref (bottom.IsEmpty ? ref s_transparent : ref bottom[x]);

                    needsReset = _buffer.ProcessPixelPairs(topPixel, bottomPixel, needsReset);
                }
                if (needsReset) {
                    _buffer.Append(Constants.Reset);
                }
                _ = _buffer.AppendLine();
            }
        });
        return _buffer.ToString();
    }
    private static bool ProcessPixelPairs(this StringBuilder _buffer, Rgba32 top, Rgba32 bottom, bool resetBefore) {
        bool topTransparent = IsTransparent(top);
        bool bottomTransparent = IsTransparent(bottom);

        if (topTransparent && bottomTransparent) {
            if (resetBefore) {
                _buffer.Append(Constants.Reset);
            }
            _buffer.AppendSpace();
            return false;
        }
        else if (topTransparent) {
            _buffer.AppendTopTransparent(bottom.R, bottom.G, bottom.B, resetBefore);
        }
        else if (bottomTransparent) {
            _buffer.AppendBottomTransparent(top.R, top.G, top.B, resetBefore);
        }
        else {
            _buffer.AppendBlock(top.R, top.G, top.B, bottom.R, bottom.G, bottom.B, resetBefore);
        }
        return true;
    }
    private static void AppendSpace(this StringBuilder Builder) => Builder.Append(' ');

    private static void AppendTopTransparent(this StringBuilder Builder, byte r, byte g, byte b, bool resetBefore) {
        // The caller handles resets between cells and at the row boundary.
        _ = Builder.
        Append(resetBefore ? "\x1b[0;38;2;" : "\x1b[38;2;").
        Append(r).
        Append(';').
        Append(g).
        Append(';').
        Append(b).
        Append('m').
        Append(Constants.LowerHalfBlock);
    }
    private static void AppendBottomTransparent(this StringBuilder Builder, byte r, byte g, byte b, bool resetBefore) {
        // The caller handles resets between cells and at the row boundary.
        _ = Builder.
        Append(resetBefore ? "\x1b[0;38;2;" : "\x1b[38;2;").
        Append(r).
        Append(';').
        Append(g).
        Append(';').
        Append(b).
        Append('m').
        Append(Constants.UpperHalfBlock);
    }
    private static void AppendBlock(this StringBuilder Builder, byte fr, byte fg, byte fb, byte br, byte bg, byte bb, bool resetBefore) {
        // The caller handles resets between cells and at the row boundary.
        _ = Builder.
        Append(resetBefore ? "\x1b[0;38;2;" : "\x1b[38;2;").
        Append(fr).
        Append(';').
        Append(fg).
        Append(';').
        Append(fb).
        Append(';').
        Append(48).
        Append(';').
        Append(2).
        Append(';').
        Append(br).
        Append(';').
        Append(bg).
        Append(';').
        Append(bb).
        Append('m').
        Append(Constants.UpperHalfBlock);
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
