using System.Reflection;
using System.Runtime.InteropServices;
using Sixel.Terminal;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class QueryInputModeTests {
    [Theory]
    [InlineData(0x0041)]
    [InlineData(0x001B)]
    [InlineData(0x041B)]
    [InlineData(0x6F22)]
    public void NativeConsoleInputPreservesUnicodeCharacters(int codePoint) {
        Type recordType = typeof(QueryInputMode).GetNestedType("InputRecord", BindingFlags.NonPublic)!;
        FieldInfo character = recordType.GetField("UnicodeChar", BindingFlags.Instance | BindingFlags.NonPublic)!;
        IntPtr memory = Marshal.AllocHGlobal(20);
        try {
            Marshal.Copy(new byte[20], 0, memory, 20);
            Marshal.WriteInt16(memory, 0, 1);
            Marshal.WriteInt32(memory, 4, 1);
            Marshal.WriteInt16(memory, 14, (short)codePoint);
            object record = Marshal.PtrToStructure(memory, recordType)!;
            Assert.Equal(20, Marshal.SizeOf(recordType));
            Assert.Equal((char)codePoint, (char)character.GetValue(record)!);
        }
        finally {
            Marshal.FreeHGlobal(memory);
        }
    }
}
