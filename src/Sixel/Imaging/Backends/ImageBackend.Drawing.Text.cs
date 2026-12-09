#if NET472
using System.Drawing;
using System.Text;
using Sixel.Terminal.Models;

namespace Sixel.Terminal;

internal sealed partial class ImageBackend {
    // Braille dot bit for each sample in a 2x4 cell, indexed by (dx * 4) + dy.
    private static readonly byte[] BrailleDotBit = [0, 1, 2, 6, 3, 4, 5, 7];

    internal (ImageSize Size, string Data) Text(ImageSize cells, bool braille) => (cells, TextImage(image, cells, braille));
    private static string TextImage(Image image, ImageSize size, bool braille) {
        int columns = braille ? 2 : 1;
        int rows = braille ? 4 : 2;
        int targetWidth = checked(size.Width * columns);
        int targetHeight = checked(size.Height * rows);
        double scale = Math.Min((double)targetWidth / image.Width, (double)targetHeight / image.Height);
        using Bitmap fitted = DrawingRaster.Resize(image, Math.Max(1, (int)Math.Floor(image.Width * scale)), Math.Max(1, (int)Math.Floor(image.Height * scale)));
        using Bitmap bitmap = DrawingRaster.Pad(fitted, targetWidth, targetHeight);
        DrawingRaster raster = new DrawingRaster(bitmap);
        StringBuilder result = new StringBuilder();
        for (int y = 0; y < bitmap.Height; y += rows) {
            for (int x = 0; x < bitmap.Width; x += columns) {
                if (!braille) {
                    Color top = Color.FromArgb(raster.Pixels[y * bitmap.Width + x]);
                    Color bottom = Color.FromArgb(raster.Pixels[(y + 1) * bitmap.Width + x]);
                    bool topTransparent = IsTransparent(top);
                    bool bottomTransparent = IsTransparent(bottom);
                    if (topTransparent && bottomTransparent) {
                        result.Append(' ');
                    }
                    else {
                        Color foreground = topTransparent ? bottom : top;
                        result.Append("\x1b[38;2;").Append(foreground.R).Append(';').Append(foreground.G).Append(';').Append(foreground.B).Append('m');
                        if (!topTransparent && !bottomTransparent) {
                            result.Append("\x1b[48;2;").Append(bottom.R).Append(';').Append(bottom.G).Append(';').Append(bottom.B).Append('m');
                        }
                        result.Append(topTransparent ? '▄' : '▀').Append("\x1b[0m");
                    }
                    continue;
                }
                int mask = 0;
                int red = 0;
                int green = 0;
                int blue = 0;
                int count = 0;
                for (int dx = 0; dx < 2; dx++) {
                    for (int dy = 0; dy < 4; dy++) {
                        Color pixel = Color.FromArgb(raster.Pixels[(y + dy) * bitmap.Width + x + dx]);
                        if (IsTransparent(pixel)) {
                            continue;
                        }
                        mask |= 1 << BrailleDotBit[(dx * 4) + dy];
                        red += pixel.R;
                        green += pixel.G;
                        blue += pixel.B;
                        count++;
                    }
                }
                if (count == 0) {
                    result.Append(' ');
                }
                else {
                    result.Append("\x1b[38;2;").Append(red / count).Append(';').Append(green / count).Append(';').Append(blue / count)
                    .Append('m').Append((char)(0x2800 + mask)).Append("\x1b[0m");
                }
            }
            result.AppendLine();
        }
        return result.ToString();
    }

    private static bool IsTransparent(Color pixel) {
        if (pixel.A <= 8) {
            return true;
        }
        if (pixel.A >= 240) {
            return false;
        }
        float luminance = ((0.299f * pixel.R) + (0.587f * pixel.G) + (0.114f * pixel.B)) / 255f;
        return (pixel.A < 32 && luminance < 0.15f) ||
            (pixel.A < 64 && pixel.R < 12 && pixel.G < 12 && pixel.B < 12) ||
            (pixel.A < 128 && luminance < 0.05f) || (pixel.A < 240 && luminance < 0.01f);
    }
}
#endif

