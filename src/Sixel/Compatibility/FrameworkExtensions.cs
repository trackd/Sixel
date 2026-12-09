#if NET472
namespace Sixel.Protocols;

// PolySharp supplies language-support types; these BCL instance members need
// framework-only extensions. Modern targets use the native instance methods.
internal static class FrameworkExtensions {
    internal static bool Contains(this string text, char value) => text.IndexOf(value) >= 0;

    internal static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key, TValue value) where TKey : notnull {
        if (dictionary.ContainsKey(key)) {
            return false;
        }
        dictionary.Add(key, value);
        return true;
    }
}
#endif
