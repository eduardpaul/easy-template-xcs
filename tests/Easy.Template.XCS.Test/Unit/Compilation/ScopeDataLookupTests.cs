using System.Text.Json;
using Easy.Template.XCS.Utils;
using Xunit;

namespace Easy.Template.XCS.Test.Unit.Compilation;

/// <summary>
/// The values of a tag's path are kept while the path stays in them; a tag must still see the value of its own scope.
/// </summary>
public class ScopeDataLookupTests
{
    private const string Body =
        "<w:p><w:r><w:t>{name}{#list}({name}{#inner}[{name}{outer}]{/inner}{name}){/list}{name}{#other}{name}{/other}</w:t></w:r></w:p>";

    private const string Json = """
        {
          "name": "root ", "outer": "!",
          "list": [
            { "name": "a", "inner": [{ "name": "a1" }, { "name": "a2", "outer": "?" }] },
            { "inner": [{ "name": "b1" }, {}] },
            { "name": "c", "outer": "#", "inner": [{}] }
          ],
          "other": [{ "name": "last" }]
        }
        """;

    private const string Expected = "root (a[a1!][a2?]a)(root [b1!][root !]root )(c[c#]c)root last";

    public static TheoryData<string> Forms => ["node", "element", "lists", "lazy"];

    [Theory]
    [MemberData(nameof(Forms))]
    public async Task EachTagSeesTheValueOfItsOwnScope(string form)
    {
        using var document = JsonDocument.Parse(Json);
        var data = form switch
        {
            "node" => System.Text.Json.Nodes.JsonNode.Parse(Json)!,
            "element" => (object)document.RootElement,
            _ => Convert(document.RootElement, lazy: form == "lazy")!,
        };

        var handler = new TemplateHandler();
        var text = await handler.GetTextAsync(await handler.ProcessAsync(TestDocx.Create(Body), data));

        Assert.Equal(Expected, text);
    }

    [Theory]
    [InlineData("0", true, 1L)]
    [InlineData("1", true, "b")]
    [InlineData("2", false, null)]
    [InlineData("-1", false, null)]
    [InlineData("x", false, null)]
    public void JsonArrayItemsAreFoundByIndex(string key, bool found, object? expected)
    {
        Assert.Equal(found, TemplateData.TryGetMember(System.Text.Json.Nodes.JsonNode.Parse("""[1, "b"]"""), key, out var value));
        Assert.Equal(expected, value);
    }

    private static object? Convert(JsonElement element, bool lazy)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                return element.EnumerateObject().ToDictionary(p => p.Name, p => Convert(p.Value, lazy));
            case JsonValueKind.Array:
                var items = element.EnumerateArray().Select(item => Convert(item, lazy));
                return lazy ? items : items.ToList();
            default:
                return element.GetString();
        }
    }
}
