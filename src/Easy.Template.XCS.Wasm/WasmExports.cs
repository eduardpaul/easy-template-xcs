using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Easy.Template.XCS.Interop;

namespace Easy.Template.XCS.Wasm;

/// <summary>
/// The functions JavaScript calls (<c>bindings/wasm</c> wraps them). They mirror the C API one to one, with
/// JavaScript's conventions: a result is returned, and a failure is thrown. The wrapper then reads
/// <see cref="LastErrorCode"/> so the error it raises carries the same status code as in every other binding.
/// Byte arrays are copied across the boundary in both directions.
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class WasmExports
{
    /// <summary>ABI version of this build.</summary>
    [JSExport]
    public static int AbiVersion() => TemplateInterop.AbiVersion;

    /// <summary>Version of the library.</summary>
    [JSExport]
    public static string Version() => TemplateInterop.LibraryVersion;

    /// <summary>Status code of the last call: 0 unless it failed.</summary>
    [JSExport]
    public static int LastErrorCode() => (int)TemplateInterop.LastErrorStatus;

    /// <summary>Why the last call failed, or <c>null</c> if it did not.</summary>
    [JSExport]
    public static string? LastErrorMessage() => TemplateInterop.LastErrorMessage;

    /// <summary>Opens a .docx file held in memory and returns its handle.</summary>
    [JSExport]
    public static int DocumentOpen(byte[] data)
    {
        if (data is null || data.Length == 0)
        {
            throw Failure(TemplateInterop.Fail(TemplateStatus.InvalidArgument, "data must hold a .docx file."));
        }
        Check(TemplateInterop.DocumentOpen(data, out var document));
        return (int)document;
    }

    /// <summary>Releases a document.</summary>
    [JSExport]
    public static void DocumentClose(int document) => TemplateInterop.DocumentClose(document);

    /// <summary>The tags of the template as JSON; <paramref name="optionsJson"/> may be <c>null</c>.</summary>
    [JSExport]
    public static string DocumentTags(int document, string? optionsJson)
    {
        Check(TemplateInterop.DocumentTags(document, optionsJson, out var json));
        return json;
    }

    /// <summary>The text of a part: <c>main</c> (or <c>null</c>), <c>headers</c> or <c>footers</c>.</summary>
    [JSExport]
    public static string DocumentText(int document, string? part)
    {
        Check(TemplateInterop.DocumentText(document, part, out var text));
        return text;
    }

    /// <summary>The XML of a part: <c>main</c> (or <c>null</c>), or the first of <c>headers</c> or <c>footers</c>.</summary>
    [JSExport]
    public static string DocumentXml(int document, string? part)
    {
        Check(TemplateInterop.DocumentXml(document, part, out var xml));
        return xml;
    }

    /// <summary>Fills the template with JSON data and returns the bytes of the new .docx file.</summary>
    [JSExport]
    public static byte[] DocumentProcess(int document, string? dataJson, string? optionsJson)
    {
        Check(TemplateInterop.DocumentProcess(document, dataJson, optionsJson, out var data));
        return data;
    }

    /// <summary>Throws for anything but success; the wrapper turns the throw into its own error type.</summary>
    private static void Check(TemplateStatus status)
    {
        if (status != TemplateStatus.Ok)
        {
            throw Failure(status);
        }
    }

    private static InvalidOperationException Failure(TemplateStatus status) => new(TemplateInterop.LastErrorMessage ?? status.ToString());
}
