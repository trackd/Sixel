using System.Diagnostics.CodeAnalysis;
using System.Management.Automation;
using System.Net.Http;
using Sixel.Terminal;
using Sixel.Terminal.Models;

namespace Sixel.Cmdlet;

/// <summary>
/// Shared image-source handling for the converters: opens Path, Stream, Base64, Url
/// and InputObject sources, owns what it opened, cancels downloads on stop and maps
/// failures to error records. Parameters stay on the concrete cmdlets so each keeps
/// its own binding metadata (positions, pipeline input and help).
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "ownedSource is record-scoped and always disposed in ProcessRecord's finally block.")]
public abstract class ImageInputCmdletBase : PSCmdlet {
    /// <summary>Above this length an InputObject string is base64, otherwise a path.</summary>
    private const int InputObjectBase64Threshold = 512;

    private readonly ImageDownload download;
    private Stream? ownedSource;

    protected ImageInputCmdletBase() {
        download = ImageDownload.ForSession(GetType().FullName!);
    }

    protected sealed override void ProcessRecord() {
        try {
            ProcessImageRecord();
        }
        catch (Exception exception) when (exception is not PipelineStoppedException) {
            WriteError(new ErrorRecord(exception, GetType().Name, Categorize(exception), MyInvocation.BoundParameters));
        }
        finally {
            // Caller-provided streams never become ownedSource (trackd/sixel#23).
            Stream? source = ownedSource;
            ownedSource = null;
            source?.Dispose();
        }
    }

    protected abstract void ProcessImageRecord();

    protected override void StopProcessing() => CancelDownload();

    /// <summary>Cancels a pending URL download and prevents later downloads for this invocation.</summary>
    protected void CancelDownload() => download.Stop();

    /// <summary>
    /// Opens the image for the bound parameter set. A caller's stream is rewound but
    /// never disposed; every other source is owned and released after the record.
    /// </summary>
    protected Stream OpenImage(string? path, Stream? stream, Uri? url, string? base64, TimeSpan timeout, string? inputObject = null) {
        switch (ParameterSetName) {
            case "Stream":
                ThrowHelper.ThrowIfNull(stream);
                if (stream.CanSeek && stream.Position != 0) {
                    stream.Position = 0;
                }
                return stream;
            case "Path":
                ownedSource = OpenFile(path);
                break;
            case "Base64":
                ownedSource = DecodeBase64(base64);
                break;
            case "Url":
                ownedSource = download.Read(url, timeout);
                break;
            case "InputObject":
                ownedSource = inputObject?.Length > InputObjectBase64Threshold
                    ? DecodeBase64(inputObject)
                    : OpenFile(inputObject);
                break;
            default:
                throw new ArgumentException("An image source is required.");
        }
        return ownedSource;
    }

    /// <summary>Explicit cell metrics win; zero falls back to the cached terminal metrics.</summary>
    protected static CellSize ResolveCell(int cellWidth, int cellHeight) {
        if (cellWidth != 0 && cellHeight != 0) {
            return new CellSize { PixelWidth = cellWidth, PixelHeight = cellHeight };
        }
        CellSize cached = Compatibility.GetCellSize();
        return new CellSize {
            PixelWidth = cellWidth == 0 ? cached.PixelWidth : cellWidth,
            PixelHeight = cellHeight == 0 ? cached.PixelHeight : cellHeight,
        };
    }

    /// <summary>Wraps protocol text with the cell size the formatter and callers read.</summary>
    protected static PSObject ImageOutput(string text, int columns, int rows) {
        PSObject output = PSObject.AsPSObject(text);
        output.Properties.Add(new PSNoteProperty("Width", columns));
        output.Properties.Add(new PSNoteProperty("Height", rows));
        return output;
    }

    /// <summary>Adds the encoded pixel size, for protocols that resize locally.</summary>
    protected static PSObject ImageOutput(string text, ImageSize cells, int pixelWidth, int pixelHeight) {
        PSObject output = ImageOutput(text, cells.Width, cells.Height);
        output.Properties.Add(new PSNoteProperty("PixelWidth", pixelWidth));
        output.Properties.Add(new PSNoteProperty("PixelHeight", pixelHeight));
        return output;
    }

    private FileStream OpenFile(string? path) =>
        File.OpenRead(SessionState.Path.GetUnresolvedProviderPathFromPSPath(path));

    private static MemoryStream DecodeBase64(string? base64) {
        byte[] decoded = Compatibility.DecodeBase64(base64!);
        // Publicly visible so buffered encoders can use the bytes without another copy.
        return new MemoryStream(decoded, 0, decoded.Length, writable: false, publiclyVisible: true);
    }

    internal static ErrorCategory Categorize(Exception exception) => exception switch {
        FileNotFoundException or DirectoryNotFoundException => ErrorCategory.ObjectNotFound,
        UnauthorizedAccessException => ErrorCategory.PermissionDenied,
        TimeoutException => ErrorCategory.OperationTimeout,
        OperationCanceledException => ErrorCategory.OperationStopped,
        HttpRequestException => ErrorCategory.ConnectionError,
        InvalidDataException or FormatException => ErrorCategory.InvalidData,
        IOException => ErrorCategory.ReadError,
        ArgumentException => ErrorCategory.InvalidArgument,
        PlatformNotSupportedException => ErrorCategory.NotImplemented,
        InvalidOperationException => ErrorCategory.InvalidOperation,
        _ => ErrorCategory.InvalidData,
    };
}
