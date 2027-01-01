namespace Easy.Template.XCS.Test;

/// <summary>
/// Documents made from the XML of their body.
/// </summary>
public static class TestDocx
{
    public static byte[] Create(string bodyXml)
    {
        using var stream = new MemoryStream();
        using (var docx = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var part = docx.AddMainDocumentPart();
            part.Document = new Document($"<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>{bodyXml}</w:body></w:document>");
        }
        return stream.ToArray();
    }
}
