using System.Management.Automation;
using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;


namespace Sixel.Cmdlet;

[Cmdlet(VerbsData.ConvertTo, "SixelGif", DefaultParameterSetName = "Path")]
[Alias("gif")]
[OutputType(typeof(SixelGif))]
public sealed class ConvertSixelGifCmdlet : ImageInputCmdletBase, IDisposable {
    private volatile bool _stopping;

    [Parameter(
        HelpMessage = "InputObject from Pipeline, can be filepath or base64 encoded image.",
        Mandatory = true,
        ValueFromPipeline = true,
        ParameterSetName = "InputObject"
    )]
    [ValidateNotNullOrEmpty]
    public string? InputObject { get; set; }
    [Parameter(
        HelpMessage = "A path to a local gif to convert to sixelgif.",
        Mandatory = true,
        ValueFromPipelineByPropertyName = true,
        Position = 0,
        ParameterSetName = "Path"
    )]
    [ValidateNotNullOrEmpty]
    [Alias("FullName")]
    public string? Path { get; set; }

    [Parameter(
        HelpMessage = "A URL of the gif to download and convert to sixelgif.",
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
        HelpMessage = "A stream of the gif to convert to sixelgif.",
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
        HelpMessage = "Requested width in character cells; may enlarge the GIF. Omit it or use zero to preserve native size."
    )]
    [ValidateTerminalWidth()]
    [ValidateRange(0, int.MaxValue)]
    public int Width { get; set; }

    [Parameter(
        HelpMessage = "Attempt conversion without compatibility checks or automatic terminal probing."
    )]
    public SwitchParameter Force { get; set; }
    [Parameter(
        HelpMessage = "The number of times to loop the gif. Use 0 for infinite loop."
    )]
    [ValidateRange(0, 256)]
    public int LoopCount { get; set; } = 3;

    [Parameter(
        HelpMessage = "Timeout for web request",
        ParameterSetName = "Url"
    )]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(15);

    protected override void BeginProcessing() =>
        // Show-SixelGif consumes Ctrl+C (args.Cancel = true) so StopProcessing() is never called on
        // this cmdlet. Register our own handler so we can stop the pipeline from this side as well.
        Console.CancelKeyPress += OnCancelKeyPress;

    protected override void ProcessImageRecord() {
        // Check before converting each GIF so a Ctrl+C during playback stops the whole pipeline.
        if (_stopping) {
            return;
        }
        TerminalExecution.Prepare(this, Force.IsPresent);
        Stream imageStream;
        try {
            imageStream = OpenImage(Path, Stream, Url, null, Timeout, InputObject);
        }
        catch (OperationCanceledException) when (_stopping) {
            return;
        }
        WriteObject(GifToSixel.ConvertGif(imageStream, MaxColors, Width, LoopCount));
    }
    protected override void StopProcessing() {
        _stopping = true;
        // Also cancels a pending URL download.
        base.StopProcessing();
    }
    protected override void EndProcessing() =>
        Dispose();
    public void Dispose() {
        Console.CancelKeyPress -= OnCancelKeyPress;
        GC.SuppressFinalize(this);
    }
    private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args) {
        _stopping = true;
        CancelDownload();
    }
}
