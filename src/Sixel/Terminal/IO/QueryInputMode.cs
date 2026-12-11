using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Sixel.Terminal;

internal interface IQueryInputMode {
    IDisposable EnterQueryMode();
}

/// <summary>Preserves APC/DCS responses through ConPTY while a query owns input.</summary>
internal sealed class QueryInputMode : IDisposable {
    private readonly IntPtr handle;
    private readonly uint originalMode;
    private bool restored;

    internal QueryInputMode() {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
            return;
        }
        handle = GetStdHandle(-10);
        if (!GetConsoleMode(handle, out originalMode) ||
            !SetConsoleMode(handle, (originalMode | 0x0200u) & ~0x0006u)) {
            throw new IOException("Unable to acquire VT input for terminal queries.", new Win32Exception(Marshal.GetLastWin32Error()));
        }
        // ENABLE_VIRTUAL_TERMINAL_INPUT, without LINE_INPUT or ECHO_INPUT.
        // Legacy ConPTY input parsing otherwise eats APC replies, leaving ST's
        // backslash behind. Acquire this BEFORE emitting any query.
    }

    public void Dispose() {
        if (restored || handle == IntPtr.Zero) {
            return;
        }
        restored = true;
        if (!SetConsoleMode(handle, originalMode)) {
            throw new IOException("Unable to restore console input mode.", new Win32Exception(Marshal.GetLastWin32Error()));
        }
    }

    internal static bool CanPeek => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    /// <summary>
    /// The character of the next pending key press, without consuming it. Windows only;
    /// elsewhere there is no console peek, so callers must not drain past a fence.
    /// </summary>
    internal static bool TryPeek(out char value) {
        value = '\0';
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
            return false;
        }
        IntPtr input = GetStdHandle(-10);
        InputRecord[] records = new InputRecord[16];
        if (!PeekConsoleInput(input, records, (uint)records.Length, out uint count)) {
            return false;
        }
        for (int index = 0; index < count; index++) {
            InputRecord record = records[index];
            // Console.ReadKey skips key releases and other event types the same way.
            if (record.EventType == KeyEvent && record.KeyDown != 0 && record.UnicodeChar != '\0') {
                value = record.UnicodeChar;
                return true;
            }
        }
        return false;
    }

    private const ushort KeyEvent = 0x0001;

    [StructLayout(LayoutKind.Explicit, Size = 20, CharSet = CharSet.Unicode)]
    private struct InputRecord {
        [FieldOffset(0)] internal ushort EventType;
        [FieldOffset(4)] internal int KeyDown;
        [FieldOffset(14)] internal char UnicodeChar;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "PeekConsoleInputW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekConsoleInput(IntPtr consoleInput, [Out] InputRecord[] buffer, uint length, out uint read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int standardHandle);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetConsoleMode(IntPtr consoleHandle, out uint mode);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetConsoleMode(IntPtr consoleHandle, uint mode);
}
