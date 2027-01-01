using System.IO.Compression;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;

namespace Easy.Template.XCS.Test.Unit.Plugins;

public class ImagePartTests
{
    [Fact]
    public async Task EveryImageAndLinkHasItsOwnRelationship()
    {
        // images between links, which add relationships of their own; every second image was there before
        var items = Enumerable.Range(0, 20).Select(i => new Dictionary<string, object?>
        {
            ["picture"] = Image(MimeType.Png, [1, 2, (byte)(i / 2)]),
            ["link"] = new Dictionary<string, object?> { ["_type"] = "link", ["target"] = $"https://example.com/{i}" },
        });
        var docx = await new TemplateHandler().ProcessAsync(
            TestDocx.Create(string.Concat(new[] { "{#items}", "{picture}", "{link}", "{/items}" }.Select(text => $"<w:p><w:r><w:t>{text}</w:t></w:r></w:p>"))),
            new Dictionary<string, object?> { ["items"] = items.ToList() });

        using var stream = new MemoryStream(docx);
        using var document = WordprocessingDocument.Open(stream, isEditable: false);
        var part = document.MainDocumentPart!;
        var images = part.Document!.Descendants<A.Blip>().Select(blip => ReadAll(part.GetPartById(blip.Embed!.Value!))).ToList();
        Assert.Equal(Enumerable.Range(0, 20).Select(i => new byte[] { 1, 2, (byte)(i / 2) }), images);
        Assert.Equal(10, part.ImageParts.Count());
        Assert.Equal(20, part.HyperlinkRelationships.Select(relationship => relationship.Id).Distinct().Count());
    }

    [Theory]
    [InlineData(MimeType.Png, true)]
    [InlineData(MimeType.Jpeg, true)]
    [InlineData(MimeType.Gif, true)]
    [InlineData(MimeType.Bmp, false)]
    [InlineData(MimeType.Svg, false)]
    public async Task OnlyFormatsThatAreNotCompressedAreCompressed(string format, bool stored)
    {
        var docx = await new TemplateHandler().ProcessAsync(
            TestDocx.Create("<w:p><w:r><w:t>{picture}</w:t></w:r></w:p>"),
            new Dictionary<string, object?> { ["picture"] = Image(format, new byte[10_000]) });

        using var zip = new ZipArchive(new MemoryStream(docx));
        var image = zip.Entries.Single(entry => entry.FullName.Contains("media/"));
        var document = zip.Entries.Single(entry => entry.FullName == "word/document.xml");
        Assert.Equal(10_000, image.Length);
        Assert.Equal(stored, image.CompressedLength >= image.Length);
        Assert.True(document.CompressedLength < document.Length);
    }

    private static Dictionary<string, object?> Image(string format, byte[] source) =>
        new() { ["_type"] = "image", ["format"] = format, ["source"] = source, ["width"] = 10, ["height"] = 10 };

    private static byte[] ReadAll(OpenXmlPart part)
    {
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }
}
