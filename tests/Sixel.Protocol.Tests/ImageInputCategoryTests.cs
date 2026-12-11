using System.Management.Automation;
using System.Net.Http;
using Sixel.Cmdlet;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class ImageInputCategoryTests {
    public static TheoryData<Type, ErrorCategory> Cases => new() {
        { typeof(InvalidDataException), ErrorCategory.InvalidData },
        { typeof(FormatException), ErrorCategory.InvalidData },
        { typeof(FileNotFoundException), ErrorCategory.ObjectNotFound },
        { typeof(DirectoryNotFoundException), ErrorCategory.ObjectNotFound },
        { typeof(UnauthorizedAccessException), ErrorCategory.PermissionDenied },
        { typeof(TimeoutException), ErrorCategory.OperationTimeout },
        { typeof(OperationCanceledException), ErrorCategory.OperationStopped },
        { typeof(HttpRequestException), ErrorCategory.ConnectionError },
        { typeof(ArgumentOutOfRangeException), ErrorCategory.InvalidArgument },
        { typeof(PlatformNotSupportedException), ErrorCategory.NotImplemented },
        { typeof(InvalidOperationException), ErrorCategory.InvalidOperation },
        { typeof(IOException), ErrorCategory.ReadError },
        { typeof(NotSupportedException), ErrorCategory.InvalidData },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void FailuresMapToSpecificCategories(Type exception, ErrorCategory expected) =>
        Assert.Equal(expected, ImageInputCmdletBase.Categorize((Exception)Activator.CreateInstance(exception)!));
}
