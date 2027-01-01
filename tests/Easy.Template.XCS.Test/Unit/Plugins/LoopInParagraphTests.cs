using Xunit;

namespace Easy.Template.XCS.Test.Unit.Plugins;

/// <summary>
/// Loops and conditions whose tags are in the same paragraph are replaced in place.
/// </summary>
public class LoopInParagraphTests
{
    private static readonly Dictionary<string, object?> Data = new()
    {
        ["yes"] = true,
        ["no"] = false,
        ["items"] = new[] { new { name = "a" }, new { name = "b" } },
        ["xml"] = new Dictionary<string, object?> { ["_type"] = "rawXml", ["xml"] = "<w:p><w:r><w:t>1</w:t></w:r></w:p><w:p><w:r><w:t>2</w:t></w:r></w:p>", ["replaceParagraph"] = true },
    };

    [Theory]
    [InlineData("before {#yes}shown{/yes} after", "before shown after")]
    [InlineData("before {#no}hidden{/no} after", "before  after")]
    [InlineData("{#yes}{/yes}", "")]
    [InlineData("{#yes}1{/yes}{#no}2{/no}{#yes}3{/yes}", "13")]
    [InlineData("{#items}{name}{#yes}+{/yes}{/items}.", "a+b+.")]
    public async Task OneParagraphStays(string template, string expected)
    {
        var paragraphs = await ProcessAsync(Paragraph("first") + Paragraph(template) + Paragraph("last"));

        Assert.Equal(["first", expected, "last"], paragraphs.Select(paragraph => paragraph.InnerText));
        Assert.Equal("center", paragraphs[1].ParagraphProperties!.Justification!.Val!.InnerText);
        Assert.Single(paragraphs[1].Elements<ParagraphProperties>());
        Assert.DoesNotContain(paragraphs[1].Elements<Run>(), run => run.InnerText.Length == 0);
    }

    [Fact]
    public async Task ContentThatBecomesSeveralParagraphsSplitsTheParagraph()
    {
        var paragraphs = await ProcessAsync(Paragraph("first") + Paragraph("before {#items}{xml}{/items} after") + Paragraph("last"));

        Assert.Equal(["first", "before 1", "21", "2 after", "last"], paragraphs.Select(paragraph => paragraph.InnerText));
    }

    private static async Task<List<Paragraph>> ProcessAsync(string body)
    {
        using var stream = new MemoryStream(await new TemplateHandler().ProcessAsync(TestDocx.Create(body), Data));
        using var docx = WordprocessingDocument.Open(stream, isEditable: false);
        return docx.MainDocumentPart!.Document!.Body!.Elements<Paragraph>().ToList();
    }

    private static string Paragraph(string text) =>
        $"<w:p><w:pPr><w:jc w:val=\"center\"/></w:pPr><w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r></w:p>";
}
