using System.Management.Automation;
using System.Net.Http;
using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;


namespace Sixel.Cmdlet;

[Cmdlet(VerbsData.ConvertTo, "SixelGif", DefaultParameterSetName = "Path")]
[Alias("gif")]
[OutputType(typeof(SixelGif))]
public sealed class ConvertSixelGifCmdlet : PSCmdlet, IDisposable {
    private static readonly HttpClient _httpClient = new();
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
        HelpMessage = "Width of the image in character cells, the height will be scaled to maintain aspect ratio."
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

    protected override void ProcessRecord() {
        Stream? imageStream = null;
        try {

            // Check before converting each GIF so a Ctrl+C during playback stops the whole pipeline.
            if (_stopping) return;

            TerminalExecution.Prepare(this, Force.IsPresent);

            switch (ParameterSetName) {
                case "InputObject": {
                        if (InputObject?.Length > 512) {
                            // assume it's a base64 encoded image
                            imageStream = new MemoryStream(Compatibility.DecodeBase64(InputObject));
                        }
                        else {
                            // assume it's a path to a file
                            string resolvedPath = SessionState.Path.GetUnresolvedProviderPathFromPSPath(InputObject);
                            imageStream = new FileStream(resolvedPath, FileMode.Open, FileAccess.Read);
                        }
                        break;
                    }
                case "Path": {
                        string resolvedPath = SessionState.Path.GetUnresolvedProviderPathFromPSPath(Path);
                        imageStream = new FileStream(resolvedPath, FileMode.Open, FileAccess.Read);
                    }
                    break;
                case "Url": {
                        using var timeoutTokenSource = new CancellationTokenSource(Timeout);
                        using HttpResponseMessage response = _httpClient.GetAsync(Url, timeoutTokenSource.Token).GetAwaiter().GetResult();
                        _ = response.EnsureSuccessStatusCode();

                        imageStream = new MemoryStream();
                        response.Content.CopyToAsync(imageStream).GetAwaiter().GetResult();
                        imageStream.Position = 0;
                        break;
                    }
                case "Stream": {
                        if (Stream?.CanSeek is true && Stream.Position is not 0) {
                            Stream.Position = 0;
                        }
                        imageStream = Stream;
                        break;
                    }
                default:
                    // just to stop analyzer from complaining..
                    break;
            }
            if (imageStream is null) {
                return;
            }
            WriteObject(GifToSixel.ConvertGif(imageStream, MaxColors, Width, LoopCount));
        }
        catch (Exception ex) when (ex is not PipelineStoppedException) {
            WriteError(new ErrorRecord(ex, "ConvertSixelGifCmdlet", ErrorCategory.NotSpecified, MyInvocation.BoundParameters));
        }
        finally {
            // if someone passes a Stream object, we should not dispose it.
            // that breaks Invoke-Webrequest etc. trackd/sixel#23
            if (ParameterSetName != "Stream" && imageStream is not null) {
                imageStream.Dispose();
            }
        }
    }
    protected override void StopProcessing() =>
        _stopping = true;
    protected override void EndProcessing() =>
        Dispose();
    public void Dispose() {
        Console.CancelKeyPress -= OnCancelKeyPress;
        GC.SuppressFinalize(this);
    }
    private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args) =>
        _stopping = true;
}
