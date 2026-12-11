using System.Management.Automation;
using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;


namespace Sixel.Cmdlet;

[Cmdlet(VerbsData.ConvertTo, "Sixel", DefaultParameterSetName = "Path")]
[Alias("cts")]
[OutputType(typeof(string))]
public sealed class ConvertSixelCmdlet : ImageInputCmdletBase {
    [Parameter(
        HelpMessage = "InputObject from Pipeline, can be filepath or base64 encoded image.",
        Mandatory = true,
        ValueFromPipeline = true,
        ParameterSetName = "InputObject"
    )]
    [ValidateNotNullOrEmpty]
    public string? InputObject { get; set; }
    [Parameter(
        HelpMessage = "A path to a local image to convert to sixel.",
        Mandatory = true,
        ValueFromPipelineByPropertyName = true,
        Position = 0,
        ParameterSetName = "Path"
    )]
    [ValidateNotNullOrEmpty]
    [Alias("FullName")]
    public string? Path { get; set; }

    [Parameter(
        HelpMessage = "A URL of the image to download and convert to sixel.",
        Mandatory = true,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true,
        Position = 0,
        ParameterSetName = "Url"
    )]
    [ValidateNotNullOrEmpty]
    [Alias("Uri")]
    public Uri? Url { get; set; }

    [Parameter(
        HelpMessage = "A stream of the image to convert to sixel.",
        Mandatory = true,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true,
        Position = 0,
        ParameterSetName = "Stream"
    )]
    [ValidateNotNullOrEmpty]
    [Alias("RawContentStream", "FileStream", "InputStream", "ContentStream")]
    public Stream? Stream { get; set; }

    [Parameter(
        HelpMessage = "The maximum number of colors to use in the image."
    )]
    [ValidateRange(1, 256)]
    public int MaxColors { get; set; } = 256;

    [Parameter(
        HelpMessage = "Requested width in character cells; may enlarge the image. Omit both dimensions or set both to zero to preserve native size."
    )]
    [ValidateTerminalWidth()]
    [ValidateRange(0, int.MaxValue)]
    public int Width { get; set; }

    [Parameter(
        HelpMessage = "Requested height in character cells; may enlarge the image. Omit both dimensions or set both to zero to preserve native size."
    )]
    [ValidateTerminalHeight()]
    [ValidateRange(0, int.MaxValue)]
    public int Height { get; set; }

    [Parameter(
        HelpMessage = "Attempt conversion without compatibility checks or automatic terminal probing."
    )]
    public SwitchParameter Force { get; set; }

    [Parameter(
        HelpMessage = "Choose ImageProtocol to output."
    )]
    public ImageProtocol Protocol { get; set; } = ImageProtocol.Auto;
    [Parameter(
        HelpMessage = "Timeout for web request",
        ParameterSetName = "Url"
    )]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(15);

    protected override void ProcessImageRecord() {
        TerminalExecution.Prepare(this, Force.IsPresent);
        Stream imageStream = OpenImage(Path, Stream, Url, null, Timeout, InputObject);
        (ImageSize size, string image) = ConvertTo.ConsoleImage(
            Protocol,
            imageStream,
            MaxColors,
            Width,
            Height,
            Force.IsPresent,
            out ImageProtocol resolvedProtocol
        );
        PSObject wrappedImage = ImageOutput(image, size.Width, size.Height);
        if (resolvedProtocol == ImageProtocol.GoodImageProtocol) {
            ImageFormatting.Mark(wrappedImage, GoodImageProtocol.OperationEnd);
        }
        else if (resolvedProtocol is ImageProtocol.Sixel or ImageProtocol.KittyGraphicsProtocol or ImageProtocol.InlineImageProtocol) {
            ImageFormatting.Mark(wrappedImage);
        }
        WriteObject(wrappedImage);
    }
}
