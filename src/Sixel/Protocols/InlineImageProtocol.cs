using System.Globalization;
using Sixel.Terminal;

namespace Sixel.Protocols;

public static class InlineImage {
    private static readonly string s_end = Constants.InlineImageEnd.ToString();
    /// <summary>
    /// Converts an image to an inline image protocol string.
    /// </summary>
    internal static string ImageToInline(Stream image, int width = 0, int height = 0) {
        if (image.GetType() == typeof(MemoryStream) && ((MemoryStream)image).TryGetBuffer(out ArraySegment<byte> segment)) {
            image.Position = image.Length;
            return Encode(segment.Array!, segment.Offset, segment.Count, width, height);
        }
        byte[] imageBytes;
        int count;
        if (image.CanSeek) {
            // If the stream supports seeking, read it directly
            image.Seek(0, SeekOrigin.Begin);
            imageBytes = new byte[image.Length];
            count = imageBytes.Length;
#if NET472
            int bytesRead = 0;
            int totalBytesRead = 0;
            while (totalBytesRead < imageBytes.Length &&
                    (bytesRead = image.Read(imageBytes, totalBytesRead, imageBytes.Length - totalBytesRead)) > 0) {
                totalBytesRead += bytesRead;
            }
            // Preserve the framework path's handling of streams shorter than their reported Length.
            count = totalBytesRead;
#else
            // Use ReadExactly in .NET 6+ or handle partial reads in older versions
            image.ReadExactly(imageBytes, 0, imageBytes.Length);
#endif
        }
        else {
            // For non-seekable streams, using CopyTo is already efficient
            using MemoryStream ms = new();
            image.CopyTo(ms);
            return Encode(ms.GetBuffer(), 0, checked((int)ms.Length), width, height);
        }
        return Encode(imageBytes, 0, count, width, height);
    }

    internal static string ImageToInline(byte[] image, int width, int height) => Encode(image, 0, image.Length, width, height);

    internal static string ImageToInline(ArraySegment<byte> image, int width, int height) => Encode(image.Array!, image.Offset, image.Count, width, height);

    private static string Encode(byte[] image, int offset, int count, int width, int height) {
        string size = count.ToString(CultureInfo.InvariantCulture);
        string widthString = width > 0 ? "width=" + width.ToString(CultureInfo.InvariantCulture) + ";" : "width=auto;";
        string heightString = height > 0 ? "height=" + height.ToString(CultureInfo.InvariantCulture) + ";" : "height=auto;";
        string prefix = Constants.InlineImageStart + "1337;File=inline=1;size=" + size + ";" +
            widthString + heightString + "preserveAspectRatio=0:";
        return Base64Framing.Encode(prefix, image, offset, count, s_end);
    }
}
