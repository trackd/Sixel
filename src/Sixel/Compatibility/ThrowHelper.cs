using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Sixel;

/// <summary>Shared guards for framework targets without the newer BCL throw helpers.</summary>
internal static class ThrowHelper {
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ThrowIfNull([NotNull] object? value, [CallerArgumentExpression(nameof(value))] string? parameterName = null) {
#if NET6_0_OR_GREATER
        ArgumentNullException.ThrowIfNull(value, parameterName);
#else
        if (value is null) {
            ThrowArgumentNull(parameterName);
        }
#endif
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ThrowIfDisposed(bool disposed, string objectName) {
        if (disposed) {
            ThrowObjectDisposed(objectName);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ThrowIfOutOfRange(bool condition, string parameterName) {
        if (condition) {
            ThrowArgumentOutOfRange(parameterName);
        }
    }

#if NET472
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowArgumentNull(string? parameterName) => throw new ArgumentNullException(parameterName);
#endif

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowObjectDisposed(string objectName) => throw new ObjectDisposedException(objectName);

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowArgumentOutOfRange(string parameterName) => throw new ArgumentOutOfRangeException(parameterName);
}
