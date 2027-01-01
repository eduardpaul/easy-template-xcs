namespace Easy.Template.XCS.Interop;

/// <summary>
/// Result of a call across a language boundary. The numbers are part of the ABI: they are the
/// <c>EASYTEMPLATE_OK</c> / <c>EASYTEMPLATE_ERR_*</c> values of <c>include/easytemplate.h</c> and the status constants
/// generated into every binding. A value is never renumbered or reused; new ones are added at the end.
/// </summary>
public enum TemplateStatus
{
    /// <summary>The call succeeded.</summary>
    Ok = 0,

    /// <summary>An unexpected failure; the message names the exception.</summary>
    Failed = -1,

    /// <summary>The handle is not an open document (never was, or was closed).</summary>
    InvalidHandle = -2,

    /// <summary>An argument is missing or malformed.</summary>
    InvalidArgument = -3,

    /// <summary>The input is not a usable .docx file.</summary>
    InvalidFormat = -4,

    /// <summary>The operation is not valid now (a second native library in one process, for example).</summary>
    InvalidOperation = -5,

    /// <summary>Reading or writing a file failed.</summary>
    Io = -6,

    /// <summary>The tags of the template are wrong: a delimiter or a loop is not closed, for example.</summary>
    TemplateSyntax = -7,

    /// <summary>The data does not fit the template: an unknown content type, an image without a format.</summary>
    TemplateData = -8,
}
