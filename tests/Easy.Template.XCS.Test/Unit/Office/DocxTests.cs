using Easy.Template.XCS.Office;
using Xunit;

namespace Easy.Template.XCS.Test.Unit.Office;

public class DocxTests
{
    [Fact]
    public async Task ADocumentThatIsNotEditableIsNotCopiedToATemporaryFile()
    {
        var file = TestDocx.Create("<w:p><w:r><w:t>text</w:t></w:r></w:p>");
        using var input = new MemoryStream(file, writable: false);

        var (document, backing) = await Docx.LoadAsync(input, isEditable: false);
        using (backing)
        {
            using (document)
            {
                // the Open XML SDK makes that copy when the access is Read
                Assert.Equal(FileAccess.ReadWrite, document.FileOpenAccess);
                document.MainDocumentPart!.Document!.Body!.RemoveAllChildren();
            }

            // the change is not written
            Assert.Equal(file, backing.ToArray());
        }
    }

    [Fact]
    public async Task AnEditableDocumentIsWrittenWhenItIsDisposed()
    {
        using var input = new MemoryStream(TestDocx.Create("<w:p><w:r><w:t>text</w:t></w:r></w:p>"), writable: false);

        var (document, backing) = await Docx.LoadAsync(input, isEditable: true);
        using (backing)
        {
            using (document)
                document.MainDocumentPart!.Document!.Body!.RemoveAllChildren();

            Assert.Equal("", await new TemplateHandler().GetTextAsync(backing.ToArray()));
        }
    }
}
