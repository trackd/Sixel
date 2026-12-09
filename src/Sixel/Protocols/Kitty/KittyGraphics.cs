#if !NET472
using System.Globalization;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Sixel.Protocols;

public static class KittyGraphics {
    internal static string Encode(ImageBackend image, ImageSize cells) => Encode(image.NativeImage, cells);
    internal static string Encode(ArraySegment<byte> image, ImageSize cells) => ConvertToKittyGraphics(image.Array!, image.Offset, image.Count, cells);

    /// <summary>
    /// Converts an image stream to Kitty Graphics Protocol format.
    /// </summary>
    /// <returns>The Kitty Graphics Protocol formatted string.</returns>
    public static string ImageToKitty(Stream imageStream) {
        ArraySegment<byte> original = ImageInputBuffer.Read(imageStream);
        using MemoryStream source = new(original.Array!, original.Offset, original.Count, writable: false);
        using ImageBackend image = ImageBackend.Load(source);
        CellSize cell = Compatibility.GetCellSize();
        ImageSize cells = ImageLayout.Measure(image.Width, image.Height, cell, sixel: false);
        if (ImageInputBuffer.IsPng(original) && image.FrameCount == 1) {
            return Encode(original, cells);
        }
        return Encode(image, cells);
    }
    public static string ImageToKitty(Image<Rgba32> image, ImageSize imageSize) {
        CellSize cell = Compatibility.GetCellSize();
        ImageLayout layout = ImageLayout.Calculate(image.Width, image.Height,
            imageSize.Width, imageSize.Height, cell, sixel: false);
        return Encode(image, layout.Cells);
    }

    internal static string Encode(Image<Rgba32> image, ImageSize imageSize) {
        using MemoryStream ms = new();
        image.SaveAsPng(ms);
        return ConvertToKittyGraphics(ms.GetBuffer(), 0, checked((int)ms.Length), imageSize);
    }
    private static string ConvertToKittyGraphics(byte[] image, int offset, int length, ImageSize imageSize) {
        string first = Constants.KittyStart + Constants.KittyPos + "t=d,q=2,c=" +
            imageSize.Width.ToString(CultureInfo.InvariantCulture) + ",r=" +
            imageSize.Height.ToString(CultureInfo.InvariantCulture) + ',';
        string continuation = Constants.KittyStart + "q=2,";
        int base64Length = checked((length + 2) / 3 * 4);
        int chunks = (base64Length + Constants.KittychunkSize - 1) / Constants.KittychunkSize;
        int outputLength = checked(base64Length + first.Length + (chunks - 1) * continuation.Length + chunks * 6);
        return string.Create(outputLength, (image, offset, length, first, continuation), static (output, state) => {
            int position = 0;
            int end = state.offset + state.length;
            for (int offset = state.offset; offset < end;) {
                string header = offset == state.offset ? state.first : state.continuation;
                header.AsSpan().CopyTo(output[position..]);
                position += header.Length;
                int count = Math.Min(Constants.KittychunkSize / 4 * 3, end - offset);
                (offset + count < end ? "m=1;" : "m=0;").AsSpan().CopyTo(output[position..]);
                position += 4;
                Convert.TryToBase64Chars(state.image.AsSpan(offset, count), output[position..], out int written);
                position += written;
                Constants.ST.AsSpan().CopyTo(output[position..]);
                position += Constants.ST.Length;
                offset += count;
            }
        });
    }
}
#endif
