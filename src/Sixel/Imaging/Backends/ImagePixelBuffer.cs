#if !NET472
using System.Buffers;

namespace Sixel.Terminal;

/// <summary>Single-owner scratch pixels. The range is valid only until disposal.</summary>
internal sealed class ImagePixelBuffer : IDisposable {
    private byte[]? buffer;
    private readonly int length;

    internal ImagePixelBuffer(int length) {
        this.length = length;
        buffer = ArrayPool<byte>.Shared.Rent(length);
    }

    internal ArraySegment<byte> Range => new(buffer ?? throw new ObjectDisposedException(nameof(ImagePixelBuffer)), 0, length);

    public void Dispose() {
        byte[]? returned = Interlocked.Exchange(ref buffer, null);
        if (returned is not null) {
            ArrayPool<byte>.Shared.Return(returned);
        }
    }
}
#endif
