using System.Text.Json.Nodes;

namespace Easy.Template.XCS.Interop.Tests;

/// <summary>The binding contract: what every language relies on, tested without any native build.</summary>
public class ContractTests
{
    [Fact]
    public void A_template_is_opened_listed_processed_and_closed()
    {
        var document = Open("simple.docx");

        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentTags(document, null, out var json));
        var tag = JsonNode.Parse(json)!.AsArray()[0]!;
        var name = (string)tag["name"]!;
        Assert.Equal("{" + name + "}", (string?)tag["rawText"]);
        Assert.Equal("selfClosed", (string?)tag["disposition"]);
        Assert.Equal("textNode", (string?)tag["placement"]);

        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentProcess(document, new JsonObject { [name] = "Peña 日本" }.ToJsonString(), null, out var output));
        var result = Open(output);
        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentText(result, "main", out var text));
        Assert.Contains("Peña 日本", text, StringComparison.Ordinal);

        // The template itself did not change.
        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentText(document, null, out var original));
        Assert.Contains("{" + name + "}", original, StringComparison.Ordinal);

        TemplateInterop.DocumentClose(result);
        TemplateInterop.DocumentClose(document);
        TemplateInterop.DocumentClose(document);
        Assert.Equal(TemplateStatus.InvalidHandle, TemplateInterop.DocumentTags(document, null, out json));
        Assert.Equal(string.Empty, json);
        Assert.NotNull(TemplateInterop.LastErrorMessage);
    }

    [Fact]
    public void Tag_options_are_json()
    {
        var document = Open("loop - table - loopOver.docx");

        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentTags(document, null, out var json));

        Assert.Contains(JsonNode.Parse(json)!.AsArray(), tag => tag!["options"]?["loopOver"] is not null && (string?)tag["disposition"] == "open");
        TemplateInterop.DocumentClose(document);
    }

    [Fact]
    public void Custom_delimiters_are_taken_from_the_options()
    {
        var document = Open("custom delimiters.docx");
        const string Options = """{"delimiters":{"tagStart":"{{","tagEnd":"}}"}}""";

        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentTags(document, Options, out var json));

        Assert.All(JsonNode.Parse(json)!.AsArray(), tag => Assert.StartsWith("{{", (string)tag!["rawText"]!, StringComparison.Ordinal));
        TemplateInterop.DocumentClose(document);
    }

    [Fact]
    public void The_xml_of_a_part_is_returned_and_a_missing_part_is_empty()
    {
        var document = Open("simple.docx");

        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentXml(document, null, out var xml));
        Assert.StartsWith("<w:document", xml, StringComparison.Ordinal);
        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentXml(document, "headers", out xml));
        Assert.Equal(string.Empty, xml);
        Assert.Equal(TemplateStatus.InvalidArgument, TemplateInterop.DocumentXml(document, "nope", out xml));
        TemplateInterop.DocumentClose(document);
    }

    [Fact]
    public void Failures_have_their_status()
    {
        Assert.Equal(TemplateStatus.InvalidFormat, TemplateInterop.DocumentOpen("not a zip"u8, out var none));
        Assert.Equal(0, none);
        Assert.Equal(TemplateStatus.Io, TemplateInterop.DocumentOpenFile(TestFiles.Template("nope.docx"), out none));
        Assert.Equal(TemplateStatus.InvalidArgument, TemplateInterop.DocumentOpenFile("", out none));

        var document = Open("simple.docx");
        Assert.Equal(TemplateStatus.InvalidArgument, TemplateInterop.DocumentProcess(document, "{ not json", null, out _));
        Assert.Equal(TemplateStatus.InvalidArgument, TemplateInterop.DocumentProcess(document, null, """{"skipEmptyTag":true}""", out _));
        Assert.Contains("skipEmptyTag", TemplateInterop.LastErrorMessage, StringComparison.Ordinal);
        Assert.Equal(TemplateStatus.InvalidArgument, TemplateInterop.DocumentProcess(document, null, """{"maxXmlDepth":0}""", out _));
        Assert.Equal(TemplateStatus.InvalidFormat, TemplateInterop.DocumentProcess(document, null, """{"maxXmlDepth":1}""", out _));
        // With another closing mark, nothing closes the loop.
        var loop = Open("loop - simple.docx");
        Assert.Equal(TemplateStatus.TemplateSyntax, TemplateInterop.DocumentProcess(loop, "{}", """{"delimiters":{"containerTagClose":"@"}}""", out _));
        TemplateInterop.DocumentClose(loop);

        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentTags(document, null, out var json));
        Assert.Null(TemplateInterop.LastErrorMessage);
        var name = (string)JsonNode.Parse(json)!.AsArray()[0]!["name"]!;
        Assert.Equal(TemplateStatus.TemplateData, Process(document, name, new JsonObject { ["_type"] = "nope" }));
        Assert.Equal(TemplateStatus.TemplateData, Process(document, name, new JsonObject { ["_type"] = "image", ["source"] = "AAAA" }));
        Assert.Equal(TemplateStatus.TemplateData, Process(document, name, new JsonObject { ["_type"] = "image", ["source"] = "***", ["format"] = "image/png" }));
        TemplateInterop.DocumentClose(document);
    }

    [Fact]
    public void Images_links_and_raw_xml_come_from_json()
    {
        var document = Open("simple.docx");
        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentTags(document, null, out var json));
        var name = (string)JsonNode.Parse(json)!.AsArray()[0]!["name"]!;

        var image = new JsonObject
        {
            ["_type"] = "image",
            ["source"] = Convert.ToBase64String(File.ReadAllBytes(TestFiles.Resource("panda2.png"))),
            ["format"] = "image/png",
            ["width"] = 100,
            ["height"] = 50.5,
        };
        Assert.Contains("<w:drawing", ProcessedXml(document, name, image), StringComparison.Ordinal);
        var link = new JsonObject { ["_type"] = "link", ["text"] = "Home", ["target"] = "https://example.com" };
        Assert.Contains("<w:hyperlink", ProcessedXml(document, name, link), StringComparison.Ordinal);
        var raw = new JsonObject { ["_type"] = "rawXml", ["xml"] = new JsonArray("<w:sym w:font=\"Wingdings\" w:char=\"F04A\"/>") };
        Assert.Contains("Wingdings", ProcessedXml(document, name, raw), StringComparison.Ordinal);
        TemplateInterop.DocumentClose(document);
    }

    [Fact]
    public void Nothing_is_written_when_processing_fails()
    {
        var path = Path.Combine(Path.GetTempPath(), $"easytemplate-{Guid.NewGuid():N}-ñ.docx");
        var document = Open("simple.docx");
        try
        {
            Assert.Equal(TemplateStatus.InvalidArgument, TemplateInterop.DocumentProcessFile(document, "{", null, path));
            Assert.False(File.Exists(path));
            Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentProcessFile(document, "{}", null, path));
            Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentOpenFile(path, out var saved));
            TemplateInterop.DocumentClose(saved);
        }
        finally
        {
            File.Delete(path);
            TemplateInterop.DocumentClose(document);
        }
    }

    [Fact]
    public void One_document_is_processed_by_many_threads_at_once()
    {
        var document = Open("loop - simple.docx");

        Parallel.For(0, 32, _ => Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentProcess(document, "{}", null, out var _)));

        TemplateInterop.DocumentClose(document);
    }

    private static TemplateStatus Process(nint document, string name, JsonNode value) =>
        TemplateInterop.DocumentProcess(document, new JsonObject { [name] = value }.ToJsonString(), null, out _);

    private static string ProcessedXml(nint document, string name, JsonNode value)
    {
        var status = TemplateInterop.DocumentProcess(document, new JsonObject { [name] = value }.ToJsonString(), null, out var output);
        Assert.True(status == TemplateStatus.Ok, TemplateInterop.LastErrorMessage);
        var result = Open(output);
        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentXml(result, null, out var xml));
        TemplateInterop.DocumentClose(result);
        return xml;
    }

    private static nint Open(string template) => Open(File.ReadAllBytes(TestFiles.Template(template)));

    private static nint Open(byte[] docx)
    {
        Assert.Equal(TemplateStatus.Ok, TemplateInterop.DocumentOpen(docx, out var document));
        return document;
    }
}
