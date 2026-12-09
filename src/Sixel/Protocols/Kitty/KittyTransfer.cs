using System.ComponentModel;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Sixel.Protocols;

/// <summary>Owns a local transfer resource. Keep alive until the terminal acknowledges reading it.</summary>
public sealed class KittyTransfer : IDisposable {
    private readonly MemoryMappedFile? mapping;
    private bool disposed;
    public string Reference { get; }
    public char Medium { get; }
    public int Length { get; }
    public int UncompressedLength { get; }
    public bool Compressed { get; }

    private KittyTransfer(string reference, char medium, int length, int uncompressedLength, bool compressed, MemoryMappedFile? mapping = null) {
        Reference = reference;
        Medium = medium;
        Length = length;
        UncompressedLength = uncompressedLength;
        Compressed = compressed;
        this.mapping = mapping;
    }

    /// <summary>Creates a protocol-named temporary file, deleted by the terminal or Dispose.</summary>
    public static KittyTransfer CreateTemporaryFile(byte[] payload, bool compress = false) {
        ValidatePayload(payload);
        int uncompressedLength = payload.Length;
        if (compress) {
            payload = KittyProtocol.Compress(payload);
        }
        string path = Path.Combine(Path.GetTempPath(), "tty-graphics-protocol-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        try {
#if NET472
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) {
#else
            FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.Read };
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }
            using (FileStream stream = new(path, options)) {
#endif
                created = true;
                stream.Write(payload, 0, payload.Length);
            }
            return new KittyTransfer(path, 't', payload.Length, uncompressedLength, compress);
        }
        catch {
            if (created) {
                File.Delete(path);
            }
            throw;
        }
    }

    /// <summary>Creates Windows named memory or a POSIX shm object on Linux/macOS.</summary>
    public static KittyTransfer CreateSharedMemory(byte[] payload, bool compress = false) {
        ValidatePayload(payload);
        int uncompressedLength = payload.Length;
        if (compress) {
            payload = KittyProtocol.Compress(payload);
        }
        Guid id = Guid.NewGuid();
        string name = "tty-graphics-protocol-" + id.ToString("N");
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
            MemoryMappedFile memory = MemoryMappedFile.CreateNew(name, payload.Length);
            try {
                using (MemoryMappedViewAccessor view = memory.CreateViewAccessor()) {
                    view.WriteArray(0, payload, 0, payload.Length);
                }
                return new KittyTransfer(name, 's', payload.Length, uncompressedLength, compress, memory);
            }
            catch {
                memory.Dispose();
                throw;
            }
        }
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && !RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) {
            throw new PlatformNotSupportedException("Shared memory is implemented for Windows, Linux, and macOS.");
        }
        bool mac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        // Darwin limits POSIX shm names to 31 bytes, including the leading slash.
        name = mac ? "/sixel-" + Convert.ToBase64String(id.ToByteArray()).Replace('/', '_') : "/" + name;
        // O_RDWR | O_CREAT | O_EXCL, mode 0600. Never open an existing object.
        int descriptor = mac ? Native.OpenMac(name) : Native.LinuxOpen(name, 0xC2, 0x180);
        if (descriptor < 0) {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        try {
            using SafeFileHandle handle = new(new IntPtr(descriptor), ownsHandle: true);
            if (mac) {
                WriteMacSharedMemory(handle, payload);
            }
            else {
                using FileStream stream = new(handle, FileAccess.ReadWrite);
                stream.SetLength(payload.Length);
                stream.Write(payload, 0, payload.Length);
            }
            return new KittyTransfer(name, 's', payload.Length, uncompressedLength, compress);
        }
        catch {
            Unlink(name);
            throw;
        }
    }

    /// <summary>Encodes a reference to this resource. Bytes are already in their final wire format.</summary>
    public string Encode(IEnumerable<string> control, bool tmux = false) {
        ThrowHelper.ThrowIfDisposed(disposed, nameof(KittyTransfer));
        Dictionary<char, string> values = KittyProtocol.Parse(control);
        if (values.ContainsKey('t') || values.ContainsKey('S') || values.ContainsKey('O') || values.ContainsKey('o')) {
            throw new ArgumentException("The resource owns t/S/O/o. Request compression when creating the resource.", nameof(control));
        }
        List<string> entries = [.. values.Select(pair => pair.Key + "=" + pair.Value)];
        entries.Add("t=" + Medium);
        entries.Add(KittyImage.Number('S', Compressed && values.TryGetValue('f', out string? format) && format == "100" ? UncompressedLength : Length));
        if (Compressed) {
            entries.Add("o=z");
        }
        return KittyProtocol.Encode(entries, Encoding.UTF8.GetBytes(Reference), tmux);
    }

    public void Dispose() {
        if (disposed) {
            return;
        }
        if (Medium == 't') {
            File.Delete(Reference);
        }
        else if (mapping is not null) {
            mapping.Dispose();
        }
        else {
            Unlink(Reference);
        }
        disposed = true;
    }

    private static void ValidatePayload(byte[] payload) {
        ThrowHelper.ThrowIfNull(payload);
        if (payload.Length == 0) {
            throw new ArgumentException("A nonempty image payload is required.", nameof(payload));
        }
    }

    private static void WriteMacSharedMemory(SafeFileHandle handle, byte[] payload) {
        if (Native.MacTruncate(handle, payload.Length) != 0) {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        nuint length = (nuint)payload.Length;
        // PROT_READ | PROT_WRITE, MAP_SHARED. Darwin shm descriptors require mapped I/O.
        IntPtr address = Native.MacMap(IntPtr.Zero, length, 3, 1, handle, 0);
        if (address == new IntPtr(-1)) {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        try {
            Marshal.Copy(payload, 0, address, payload.Length);
        }
        finally {
            _ = Native.MacUnmap(address, length);
        }
    }

    private static void Unlink(string name) {
        int result = RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? Native.MacUnlink(name) : Native.LinuxUnlink(name);
        int error = Marshal.GetLastWin32Error();
        if (result != 0 && error != 2) {
            throw new Win32Exception(error); // ENOENT: terminal already consumed it.
        }
    }

    private static class Native {
        // LibraryImport is unavailable in the net472 target. Names are generated ASCII.
        internal static int LinuxOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags, uint mode) {
            try {
                return LibcOpen(name, flags, mode);
            }
            catch (DllNotFoundException) {
                return RtOpen(name, flags, mode);
            }
            catch (EntryPointNotFoundException) {
                return RtOpen(name, flags, mode);
            }
        }
        internal static int LinuxUnlink(string name) {
            try {
                return LibcUnlink(name);
            }
            catch (DllNotFoundException) {
                return RtUnlink(name);
            }
            catch (EntryPointNotFoundException) {
                return RtUnlink(name);
            }
        }
        internal static int OpenMac(string name) => RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? MacOpenArm64(name, 0xA02, 0, 0, 0, 0, 0, 0, 0x180)
            : MacOpen(name, 0xA02, 0x180);
        [DllImport("libc", EntryPoint = "shm_open", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        private static extern int LibcOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags, uint mode);
        [DllImport("libc", EntryPoint = "shm_unlink", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        private static extern int LibcUnlink([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport("librt.so.1", EntryPoint = "shm_open", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        private static extern int RtOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags, uint mode);
        [DllImport("librt.so.1", EntryPoint = "shm_unlink", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        private static extern int RtUnlink([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "shm_open", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        internal static extern int MacOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags, uint mode);
        // Darwin arm64 places variadic arguments on the stack, after x0..x7.
        // Six unused register slots put the promoted mode argument in its ABI stack slot.
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "shm_open", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        private static extern int MacOpenArm64([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7, uint mode);
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "shm_unlink", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
        internal static extern int MacUnlink([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "ftruncate", SetLastError = true)]
        internal static extern int MacTruncate(SafeFileHandle descriptor, long length);
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "mmap", SetLastError = true)]
        internal static extern IntPtr MacMap(IntPtr address, nuint length, int protection, int flags, SafeFileHandle descriptor, long offset);
        [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "munmap")]
        internal static extern int MacUnmap(IntPtr address, nuint length);
    }
}
