using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using Easy.Template.XCS.Errors;
using Easy.Template.XCS.Office;

namespace Easy.Template.XCS.Interop;

/// <summary>
/// Everything a language binding can ask of the library. The rules hold for every method:
/// <list type="bullet">
/// <item>No exception leaves it. A failure is a <see cref="TemplateStatus"/> other than <see cref="TemplateStatus.Ok"/>,
/// with the explanation in <see cref="LastErrorMessage"/> for the calling thread.</item>
/// <item>Documents are named by handles that are never reused; a closed or made-up handle gives
/// <see cref="TemplateStatus.InvalidHandle"/>.</item>
/// <item>A document never changes, so a handle may be used from any number of threads at once.</item>
/// <item>Structured arguments and results are JSON with camelCase names.</item>
/// </list>
/// The transports (<c>Easy.Template.XCS.Native</c>, <c>Easy.Template.XCS.Wasm</c>) only convert arguments and results;
/// they hold no behaviour of their own.
/// </summary>
public static class TemplateInterop
{
    /// <summary>Bumped on any breaking change to the binding contract (<c>EASYTEMPLATE_ABI_VERSION</c>).</summary>
    public const int AbiVersion = 1;

    /// <summary>The open documents: the bytes of each .docx file, which are never written to.</summary>
    private static readonly HandleTable<byte[]> Documents = new();

    [ThreadStatic]
    private static TemplateStatus lastErrorStatus;

    [ThreadStatic]
    private static string? lastErrorMessage;

    /// <summary>Version of the library.</summary>
    public static string LibraryVersion => TemplateHandler.Version;

    /// <summary>Status of the last call on this thread: <see cref="TemplateStatus.Ok"/> unless it failed.</summary>
    public static TemplateStatus LastErrorStatus => lastErrorStatus;

    /// <summary>Why the last call on this thread failed, or <c>null</c> if it did not.</summary>
    public static string? LastErrorMessage => lastErrorMessage;

    /// <summary>Number of documents that are open, for leak checks in tests.</summary>
    public static int OpenDocumentCount => Documents.Count;

    /// <summary>Opens the .docx file held by <paramref name="data"/>, which is copied.</summary>
    public static TemplateStatus DocumentOpen(ReadOnlySpan<byte> data, out nint document)
    {
        // Copied first: the span cannot be captured, and the caller's memory is not ours to keep.
        var copy = data.ToArray();
        return Run(() => Register(copy), 0, out document);
    }

    /// <summary>Opens a .docx file.</summary>
    public static TemplateStatus DocumentOpenFile(string path, out nint document) =>
        Run(() => Register(File.ReadAllBytes(path)), 0, out document);

    /// <summary>The tags of the template (main document, headers and footers) as a JSON array.</summary>
    public static TemplateStatus DocumentTags(nint document, string? optionsJson, out string json) =>
        WithDocument(document, docx =>
        {
            var tags = Complete(Handler(optionsJson).ParseTagsAsync(docx));
            return JsonSerializer.Serialize([.. tags.Select(TagJson.From)], InteropJson.Contract.ListTagJson);
        }, string.Empty, out json);

    /// <summary>
    /// The text of <paramref name="part"/>: <c>main</c> (also <c>null</c> or empty), <c>headers</c> or <c>footers</c>.
    /// </summary>
    public static TemplateStatus DocumentText(nint document, string? part, out string text) =>
        WithDocument(document, docx => Complete(new TemplateHandler().GetTextAsync(docx, RelationshipType(part))), string.Empty, out text);

    /// <summary>
    /// The XML of <paramref name="part"/> (the first one, for headers and footers); empty when the document has none.
    /// </summary>
    public static TemplateStatus DocumentXml(nint document, string? part, out string xml) =>
        WithDocument(document, docx =>
            Complete(new TemplateHandler().GetXmlAsync(docx, RelationshipType(part)))?.ToString(SaveOptions.DisableFormatting) ?? string.Empty,
            string.Empty, out xml);

    /// <summary>
    /// Fills the template with JSON data and returns the new .docx file. The document itself is not changed, so it can
    /// be processed again with other data.
    /// </summary>
    public static TemplateStatus DocumentProcess(nint document, string? dataJson, string? optionsJson, out byte[] data) =>
        WithDocument(document, docx => Process(docx, dataJson, optionsJson), [], out data);

    /// <summary><see cref="DocumentProcess"/> into a file. Nothing is written when processing fails.</summary>
    public static TemplateStatus DocumentProcessFile(nint document, string? dataJson, string? optionsJson, string path) =>
        WithDocument(document, docx =>
        {
            File.WriteAllBytes(path, Process(docx, dataJson, optionsJson));
            return true;
        }, false, out _);

    /// <summary>
    /// Releases a document. Closing a handle twice, or one that never existed, does nothing: finalizers in garbage
    /// collected languages may run after an explicit close.
    /// </summary>
    public static void DocumentClose(nint document) => Documents.Remove(document);

    /// <summary>Records a failure found by a transport before it could call in (a null pointer, text that is not UTF-8).</summary>
    public static TemplateStatus Fail(TemplateStatus status, string message)
    {
        lastErrorStatus = status;
        lastErrorMessage = message;
        return status;
    }

    /// <summary>Records an exception caught by a transport, with the same mapping every method here uses.</summary>
    public static TemplateStatus Fail(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var status = exception switch
        {
            TemplateSyntaxException => TemplateStatus.TemplateSyntax,
            TemplateDataException or UnsupportedFileTypeException => TemplateStatus.TemplateData,
            MalformedFileException or MaxXmlDepthException or XmlException or InvalidDataException => TemplateStatus.InvalidFormat,
            ArgumentException or JsonException => TemplateStatus.InvalidArgument,
            // A value of the data that cannot become what its tag needs: an image source that is not base64, a width of "x".
            FormatException or InvalidCastException => TemplateStatus.TemplateData,
            IOException or UnauthorizedAccessException => TemplateStatus.Io,
            _ => TemplateStatus.Failed,
        };
        // A failure we did not foresee names its type: that is what makes a bug report useful.
        return Fail(status, status == TemplateStatus.Failed ? $"{exception.GetType().Name}: {exception.Message}" : exception.Message);
    }

    /// <summary>Checks that the bytes are a Word document before handing out a handle for them.</summary>
    private static nint Register(byte[] docx)
    {
        using var stream = new MemoryStream(docx, writable: false);
        var (document, backing) = Complete(Docx.LoadAsync(stream, isEditable: false));
        using (backing)
        using (document)
        {
            return Documents.Add(docx);
        }
    }

    private static TemplateHandler Handler(string? optionsJson) => new(TemplateOptionsJson.Parse(optionsJson));

    private static byte[] Process(byte[] docx, string? dataJson, string? optionsJson)
    {
        var data = string.IsNullOrWhiteSpace(dataJson) ? null : JsonNode.Parse(dataJson);
        return Complete(Handler(optionsJson).ProcessAsync(docx, data));
    }

    private static string RelationshipType(string? part) => part switch
    {
        null or "" or "main" => RelType.MainDocument,
        "headers" => RelType.Header,
        "footers" => RelType.Footer,
        _ => throw new ArgumentException($"part must be main, headers or footers, not '{part}'."),
    };

    /// <summary>
    /// The result of a call of the library. Everything here is in memory and the built-in plugins do not wait, so its
    /// tasks are complete when they are returned; that matters in the browser, whose only thread cannot block.
    /// </summary>
    private static T Complete<T>(Task<T> task) =>
        task.IsCompleted ? task.GetAwaiter().GetResult() : throw new InvalidOperationException("The library did not finish synchronously.");

    private static TemplateStatus WithDocument<T>(nint document, Func<byte[], T> action, T failed, out T result)
    {
        if (!Documents.TryGet(document, out var docx))
        {
            result = failed;
            return Fail(TemplateStatus.InvalidHandle, "The handle is not an open document.");
        }
        return Run(() => action(docx), failed, out result);
    }

    private static TemplateStatus Run<T>(Func<T> action, T failed, out T result)
    {
        try
        {
            lastErrorStatus = TemplateStatus.Ok;
            lastErrorMessage = null;
            result = action();
            return TemplateStatus.Ok;
        }
#pragma warning disable CA1031 // Nothing may escape into another language's runtime.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            result = failed;
            return Fail(exception);
        }
    }
}
