using System.Runtime.InteropServices;
using System.Text;
using System.Text.Unicode;
using Easy.Template.XCS.Interop;

namespace Easy.Template.XCS.Native;

/// <summary>
/// The exported C functions; <c>include/easytemplate.h</c> declares and documents each one, and
/// <c>tests/Easy.Template.XCS.Abi.Tests</c> fails when the two disagree on a name, a parameter or a type.
/// Everything here converts pointers to managed values and back, and calls <see cref="TemplateInterop"/>.
/// </summary>
internal static unsafe class NativeExports
{
    private static byte* version;

    [ThreadStatic]
    private static byte* lastErrorMessage;

    [ThreadStatic]
    private static string? lastErrorMessageSource;

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_abi_version")]
    public static int AbiVersion() => TemplateInterop.AbiVersion;

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_version")]
    public static byte* Version()
    {
        if (version is null)
        {
            // Two threads may both get here; the loser's copy is a one-off leak of a few bytes.
            version = AllocateUtf8(TemplateInterop.LibraryVersion);
        }
        return version;
    }

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_last_error_code")]
    public static int LastErrorCode() => (int)TemplateInterop.LastErrorStatus;

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_last_error_message")]
    public static byte* LastErrorMessage()
    {
        var message = TemplateInterop.LastErrorMessage;
        if (!ReferenceEquals(message, lastErrorMessageSource))
        {
            NativeMemory.Free(lastErrorMessage);
            lastErrorMessage = message is null ? null : AllocateUtf8(message);
            lastErrorMessageSource = message;
        }
        return lastErrorMessage;
    }

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_free")]
    public static void Free(void* pointer) => NativeMemory.Free(pointer);

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_document_open")]
    public static int DocumentOpen(byte* data, nuint length, nint* document)
    {
        if (document is null)
        {
            return Fail("document must not be NULL.");
        }
        *document = 0;
        if (data is null || length == 0)
        {
            return Fail("data must hold a .docx file.");
        }
        if (length > (nuint)Array.MaxLength)
        {
            return Fail("data is larger than a document can be.");
        }
        try
        {
            var status = TemplateInterop.DocumentOpen(new ReadOnlySpan<byte>(data, (int)length), out var handle);
            *document = handle;
            return (int)status;
        }
#pragma warning disable CA1031 // Nothing may escape into native code (the copy of the data is made outside the library's own guard).
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return (int)TemplateInterop.Fail(exception);
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_document_open_file")]
    public static int DocumentOpenFile(byte* path, nint* document)
    {
        if (document is null)
        {
            return Fail("document must not be NULL.");
        }
        *document = 0;
        if (!TryReadUtf8(path, "path", out var value))
        {
            return (int)TemplateInterop.LastErrorStatus;
        }
        var status = TemplateInterop.DocumentOpenFile(value, out var handle);
        *document = handle;
        return (int)status;
    }

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_document_close")]
    public static void DocumentClose(nint document) => TemplateInterop.DocumentClose(document);

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_document_tags")]
    public static int DocumentTags(nint document, byte* optionsJson, byte** json)
    {
        if (!TryPrepare(json, "json") || !TryReadOptionalUtf8(optionsJson, "options_json", out var options))
        {
            return (int)TemplateInterop.LastErrorStatus;
        }
        return Text(TemplateInterop.DocumentTags(document, options, out var result), result, json);
    }

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_document_text")]
    public static int DocumentText(nint document, byte* part, byte** text)
    {
        if (!TryPrepare(text, "text") || !TryReadOptionalUtf8(part, "part", out var name))
        {
            return (int)TemplateInterop.LastErrorStatus;
        }
        return Text(TemplateInterop.DocumentText(document, name, out var result), result, text);
    }

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_document_xml")]
    public static int DocumentXml(nint document, byte* part, byte** xml)
    {
        if (!TryPrepare(xml, "xml") || !TryReadOptionalUtf8(part, "part", out var name))
        {
            return (int)TemplateInterop.LastErrorStatus;
        }
        return Text(TemplateInterop.DocumentXml(document, name, out var result), result, xml);
    }

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_document_process")]
    public static int DocumentProcess(nint document, byte* dataJson, byte* optionsJson, byte** data, nuint* length)
    {
        if (data is null || length is null)
        {
            return Fail("data and length must not be NULL.");
        }
        *data = null;
        *length = 0;
        if (!TryReadOptionalUtf8(dataJson, "data_json", out var values) || !TryReadOptionalUtf8(optionsJson, "options_json", out var options))
        {
            return (int)TemplateInterop.LastErrorStatus;
        }
        var status = TemplateInterop.DocumentProcess(document, values, options, out var bytes);
        if (status == TemplateStatus.Ok)
        {
            *data = AllocateCopy(bytes);
            *length = (nuint)bytes.Length;
        }
        return (int)status;
    }

    [UnmanagedCallersOnly(EntryPoint = "easytemplate_document_process_file")]
    public static int DocumentProcessFile(nint document, byte* dataJson, byte* optionsJson, byte* path) =>
        TryReadOptionalUtf8(dataJson, "data_json", out var values)
        && TryReadOptionalUtf8(optionsJson, "options_json", out var options)
        && TryReadUtf8(path, "path", out var file)
            ? (int)TemplateInterop.DocumentProcessFile(document, values, options, file)
            : (int)TemplateInterop.LastErrorStatus;

    // ---- helpers ----------------------------------------------------------------------------------------------

    private static int Fail(string message) => (int)TemplateInterop.Fail(TemplateStatus.InvalidArgument, message);

    /// <summary>
    /// Reads a NUL-terminated UTF-8 argument. Text that is not UTF-8 is refused instead of being repaired with
    /// replacement characters: a path or an id that silently changed would fail later, somewhere less obvious.
    /// </summary>
    private static bool TryReadUtf8(byte* value, string name, out string result)
    {
        result = string.Empty;
        if (value is null)
        {
            TemplateInterop.Fail(TemplateStatus.InvalidArgument, $"{name} must not be NULL.");
            return false;
        }
        var bytes = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(value);
        if (!Utf8.IsValid(bytes))
        {
            TemplateInterop.Fail(TemplateStatus.InvalidArgument, $"{name} is not valid UTF-8.");
            return false;
        }
        result = Encoding.UTF8.GetString(bytes);
        return true;
    }

    /// <summary>An optional UTF-8 argument: NULL reads as <c>null</c>; anything else must be valid UTF-8.</summary>
    private static bool TryReadOptionalUtf8(byte* value, string name, out string? result)
    {
        if (value is null)
        {
            result = null;
            return true;
        }
        var ok = TryReadUtf8(value, name, out var text);
        result = text;
        return ok;
    }

    /// <summary>Checks an out parameter for text and clears it.</summary>
    private static bool TryPrepare(byte** text, string name)
    {
        if (text is null)
        {
            Fail($"{name} must not be NULL.");
            return false;
        }
        *text = null;
        return true;
    }

    /// <summary>Hands text to the caller when the call succeeded, and returns the status.</summary>
    private static int Text(TemplateStatus status, string result, byte** text)
    {
        if (status == TemplateStatus.Ok)
        {
            *text = AllocateUtf8(result);
        }
        return (int)status;
    }

    /// <summary>A copy the caller releases with easytemplate_free. Never NULL, so NULL always means "no result".</summary>
    private static byte* AllocateCopy(ReadOnlySpan<byte> bytes)
    {
        var buffer = (byte*)NativeMemory.Alloc((nuint)Math.Max(bytes.Length, 1));
        bytes.CopyTo(new Span<byte>(buffer, bytes.Length));
        return buffer;
    }

    private static byte* AllocateUtf8(string value)
    {
        var length = Encoding.UTF8.GetByteCount(value);
        var buffer = (byte*)NativeMemory.Alloc((nuint)length + 1);
        Encoding.UTF8.GetBytes(value, new Span<byte>(buffer, length));
        buffer[length] = 0;
        return buffer;
    }
}
