using Easy.Template.XCS.Plugins.Link;
using Easy.Template.XCS.Plugins.RawXml;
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
        ["none"] = Array.Empty<object>(),
        ["link"] = new LinkContent { Text = "link", Target = "https://example.com" },
        ["table"] = new RawXmlContent { Xml = "<w:tbl><w:tblPr/><w:tblGrid><w:gridCol/></w:tblGrid><w:tr><w:tc><w:p><w:r><w:t>cell</w:t></w:r></w:p></w:tc></w:tr></w:tbl>", ReplaceParagraph = true },
        ["nothing"] = new RawXmlContent { Xml = "", ReplaceParagraph = true },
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

    [Theory]
    [InlineData("{#items}{link}{/items}", "linklink", 2)]
    [InlineData("before {#items}{name}: {link}, {/items}after", "before a: link, b: link, after", 2)]
    [InlineData("{#yes}shown{/yes} {link} after", "shown link after", 1)]
    [InlineData("{#no}hidden{/no}{link} after", "link after", 1)]
    [InlineData("{link} {#yes}{link}{/yes} {link}", "link link link", 3)]
    [InlineData("{#items}{#yes}{link}{/yes}{/items}{link}", "linklinklink", 3)]
    public async Task LinksInsideAndAfterTheLoopStay(string template, string expected, int links)
    {
        var paragraph = Assert.Single(await ProcessAsync(Paragraph(template)));

        Assert.Equal(expected, paragraph.InnerText);
        Assert.Equal(links, paragraph.Elements<Hyperlink>().Count());
    }

    [Theory]
    [InlineData("items", "start link 1 link", "link 21 link", "link 2 link end")]
    [InlineData("no", "start link  link end")]
    public async Task LinksAtTheEdgesOfALoopOverSeveralParagraphsStay(string name, params string[] expected)
    {
        // the first and the last paragraph of the loop are joined with what is around it
        var paragraphs = await ProcessAsync(Paragraph($"start {{link}} {{#{name}}}1 {{link}}") + Paragraph($"{{link}} 2{{/{name}}} {{link}} end"));

        Assert.Equal(expected, paragraphs.Select(paragraph => paragraph.InnerText));
    }

    [Fact]
    public async Task BookmarksAndHyperlinksOfTheTemplateStayInOrder()
    {
        const string Body = """
            <w:p>
              <w:r><w:t>{#items}</w:t></w:r>
              <w:bookmarkStart w:id="0" w:name="inside"/><w:r><w:t>{name}</w:t></w:r><w:bookmarkEnd w:id="0"/>
              <w:r><w:t>{/items}</w:t></w:r>
              <w:bookmarkStart w:id="1" w:name="after"/><w:hyperlink w:anchor="after"><w:r><w:t>jump</w:t></w:r></w:hyperlink><w:bookmarkEnd w:id="1"/>
              <w:r><w:t>.</w:t></w:r>
            </w:p>
            """;
        var paragraph = Assert.Single(await ProcessAsync(Body));

        Assert.Equal(
            [
                "bookmarkStart", "r", "bookmarkEnd", "bookmarkStart", "r", "bookmarkEnd",
                "bookmarkStart", "hyperlink", "bookmarkEnd", "r"
            ],
            paragraph.ChildElements.Select(child => child.LocalName));
        Assert.Equal("abjump.", paragraph.InnerText);
        Assert.Equal(3, paragraph.Elements<BookmarkStart>().Select(bookmark => bookmark.Id!.Value).Distinct().Count());
    }

    [Theory]
    [InlineData("{#items [loopOver: \"paragraph\"]}{name}")]
    [InlineData("{#items [loopOver: \"paragraph\"]}{name}", "middle")]
    public async Task AConditionInTheParagraphWhereAParagraphLoopEndsIsRepeatedWithIt(params string[] before)
    {
        var body = string.Concat(before.Select(Paragraph));
        var paragraphs = await ProcessAsync(body + Paragraph("{/items}{#yes}shown {name}{/yes}{#no}hidden{/no}") + Paragraph("last"));

        string[] Item(string name) => [.. before.Select((text, i) => i == 0 ? name : text), $"shown {name}"];
        Assert.Equal([.. Item("a"), .. Item("b"), "last"], paragraphs.Select(paragraph => paragraph.InnerText));
    }

    [Fact]
    public async Task AConditionInTheParagraphWhereAListLoopEndsIsRepeatedWithIt()
    {
        static string Item(string text) => Paragraph(text).Replace("<w:jc w:val=\"center\"/>", "<w:numPr><w:ilvl w:val=\"0\"/><w:numId w:val=\"1\"/></w:numPr>", StringComparison.Ordinal);
        var paragraphs = await ProcessAsync(Item("{#items}{name}") + Item("{/items}{#yes}shown{/yes}") + Paragraph("last"));

        Assert.Equal(["a", "shown", "b", "shown", "last"], paragraphs.Select(paragraph => paragraph.InnerText));
    }

    [Fact]
    public async Task AParagraphLoopWithoutItemsRemovesTheConditionInItsLastParagraph()
    {
        var paragraphs = await ProcessAsync(Paragraph("first") + Paragraph("{#none [loopOver: \"paragraph\"]}{name}") + Paragraph("{/none}{#yes}shown{/yes}") + Paragraph("last"));

        Assert.Equal(["first", "last"], paragraphs.Select(paragraph => paragraph.InnerText));
    }

    [Fact]
    public async Task ATableThatReplacesTheParagraphOfALoopStays()
    {
        var body = await ProcessBodyAsync(Paragraph("before {#items}{table}{/items} after"));

        Assert.Equal(["before ", "cell", "cell", " after"], body.ChildElements.Select(child => child.InnerText));
        Assert.Equal(["p", "tbl", "tbl", "p"], body.ChildElements.Select(child => child.LocalName));
        Assert.Equal("center", ((Paragraph)body.LastChild!).ParagraphProperties!.Justification!.Val!.InnerText);
    }

    [Theory]
    [InlineData("before {#yes}{nothing}{/yes} after")]
    [InlineData("before {#yes}{#none [loopOver: \"paragraph\"]}{name}{/none}{/yes} after")]
    public async Task ALoopWhoseContentIsRemovedLeavesWhatIsAroundIt(string template)
    {
        var paragraph = Assert.Single(await ProcessAsync(Paragraph(template)));

        Assert.Equal("before  after", paragraph.InnerText);
    }

    private static async Task<List<Paragraph>> ProcessAsync(string body) =>
        (await ProcessBodyAsync(body)).Elements<Paragraph>().ToList();

    private static async Task<Body> ProcessBodyAsync(string body)
    {
        using var stream = new MemoryStream(await new TemplateHandler().ProcessAsync(TestDocx.Create(body), Data));
        using var docx = WordprocessingDocument.Open(stream, isEditable: false);
        return docx.MainDocumentPart!.Document!.Body!;
    }

    private static string Paragraph(string text) =>
        $"<w:p><w:pPr><w:jc w:val=\"center\"/></w:pPr><w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r></w:p>";
}
