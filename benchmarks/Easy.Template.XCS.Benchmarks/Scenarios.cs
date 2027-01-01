using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Easy.Template.XCS.Benchmarks.TemplateBuilder;

namespace Easy.Template.XCS.Benchmarks;

/// <summary>What a scenario asks of the library.</summary>
public enum Operation
{
    Process,
    ParseTags,
    GetText,
    GetXml,
}

/// <summary>A template, its data (dictionaries, lists and plain values) and how the data is passed.</summary>
public sealed record Work(byte[] Template, object? Data, Operation Operation = Operation.Process);

/// <summary>A document whose size is a parameter, so that growth can be measured and not only one point.</summary>
public sealed record Scenario(string Name, int[] Sizes, Func<int, Work> Create)
{
    public override string ToString() => Name;
}

/// <summary>Every document shape that is measured and whose output is compared (<see cref="Golden"/>).</summary>
public static class Scenarios
{
    private static readonly int[] Standard = [10, 100, 1000, 10000];
    private static readonly int[] UpTo1000 = [10, 100, 1000];
    private static readonly int[] UpTo4000 = [250, 1000, 4000];
    private static readonly int[] Parts = [10, 1000, 4000];

    private const string Lorem = "Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore. ";

    public static IReadOnlyList<Scenario> All { get; } =
    [
        // tags and text
        new("tags-paragraphs", Standard, n => Fields(Docx(Repeat(n, i => Paragraph($"Field {i}: {{f{i % 50}}} and ", $"{{f{(i + 1) % 50}}}", " end"))))),
        new("tags-one-run", UpTo4000, n => Fields(Docx(Paragraph(Repeat(n, i => $"text {{f{i % 50}}} "))))),
        new("tags-one-paragraph", UpTo4000, n => Fields(Docx(Paragraph([.. Enumerable.Range(0, n).Select(i => $"text {{f{i % 50}}} ")])))),
        new("tags-split-runs", UpTo4000, n => Fields(Docx(Paragraph([.. Enumerable.Range(0, n).SelectMany(i => new[] { "text {", $"f{i % 50}", "} " })])))),
        new("text-only", Standard, n => Fields(Docx(Repeat(n, _ => Paragraph(Lorem, Lorem, Lorem, Lorem, Lorem))))),
        new("text-one-run", Standard, n => Fields(Docx(Paragraph(Repeat(n, _ => Lorem))))),
        new("value-multiline", Standard, n => new Work(Docx(Paragraph("{text}")), Members(("text", string.Join('\n', Enumerable.Range(0, n).Select(i => $"line {i}")))))),

        // loops over n items
        new("loop-content", Standard, n => Rows(n, Paragraph("Items: {#rows}") + Paragraph("{name}: ", "{amount} ", "{city}") + Paragraph("{/rows}"))),
        new("loop-inline", Standard, n => Rows(n, Paragraph("Items: {#rows}{name} ({amount}), {/rows} end"))),
        new("loop-paragraph", Standard, n => Rows(n, Paragraph("{#rows [loopOver: \"paragraph\"]}{name}: ", "{amount} ", "{city}{/rows}"))),
        new("loop-list", Standard, n => Rows(n, ListItem("{#rows}{name}: {amount}") + ListItem("{city}{/rows}"))),
        new("loop-rows", Standard, n => Rows(n, Table(["Name", "Amount", "City"], ["{#rows}{name}", "{amount}", "{city}{/rows}"]))),
        new("loop-columns", UpTo1000, n => Rows(n, Table(["Name", "{#rows}{name}"], ["Amount", "{amount}"], ["City", "{city}{/rows}"]))),
        new("loop-nested", UpTo1000, n => new Work(
            Docx(Paragraph("{#groups}{title}") + Table(["Name", "Note"], ["{#rows}{name}", "{#vip}VIP {city}{/vip}{/rows}"]) + Paragraph("{/groups}")),
            Members(("company", "ACME"), ("groups", List(n, g => Members(("title", $"Group {g}"), ("rows", List(10, Row)))))))),
        new("conditions", Standard, n => new Work(
            Docx(Repeat(n, i => Paragraph($"{{#{(i % 2 == 0 ? "yes" : "no")}}}Shown {i}{{/}}"))), Members(("yes", true), ("no", false)))),
        new("condition-around-document", Standard, n => new Work(
            Docx(Paragraph("{#yes}") + Paragraph("{#yes}") + Repeat(n, i => Paragraph($"Paragraph {i} of ", "{company}")) + Paragraph("{/yes}") + Paragraph("{/yes}")),
            Members(("company", "ACME"), ("yes", true)))),
        new("condition-after-document", Standard, n => new Work(
            Docx(Repeat(n, i => Paragraph($"Paragraph {i}")) + Paragraph("{#yes}") + Repeat(n, i => Paragraph($"Paragraph {i} of ", "{company}")) + Paragraph("{/yes}")),
            Members(("company", "ACME"), ("yes", true)))),
        new("conditions-inline", UpTo4000, n => new Work(
            Docx(Paragraph([.. Enumerable.Range(0, n).Select(i => $"{{#{(i % 2 == 0 ? "yes" : "no")}}}Shown {i}{{/}}, ")])), Members(("yes", true), ("no", false)))),
        new("many-loops", UpTo1000, n => Rows(3, Repeat(n, i => Paragraph($"Section {i} {{#rows}}") + Paragraph("{name}") + Paragraph("{/rows}")))),

        // images, links, raw xml
        new("images-same", Parts, n => Items(n, Paragraph("Picture: {value}"), _ => Image(0, sized: true))),
        new("images-distinct", Parts, n => Items(n, Paragraph("Picture: {value}"), i => Image(i, sized: true))),
        new("images-placeholder", UpTo1000, n => Items(n, Picture(7, "{value}"), i => Image(i % 20, sized: false))),
        new("links", Parts, n => Items(n, Paragraph("See {value}."), i => Members(("_type", "link"), ("text", $"Link {i}"), ("target", $"https://example.com/{i}")))),
        new("raw-xml", UpTo1000, n => Items(n, Paragraph("{value}"), i => Members(("_type", "rawXml"), ("replaceParagraph", true), ("xml", Paragraph($"Raw {i}"))))),

        // reading
        new("parse-tags", Standard, n => Fields(Docx(Repeat(n, i => Paragraph($"Field {i}: {{f{i % 50}}} and ", "{", "other [a: 1]", "}", " end")))) with { Operation = Operation.ParseTags }),
        new("get-text", Standard, n => Fields(Docx(Repeat(n, _ => Paragraph(Lorem, Lorem, Lorem)))) with { Operation = Operation.GetText }),
        new("get-xml", Standard, n => Fields(Docx(Repeat(n, _ => Paragraph(Lorem, Lorem, Lorem)))) with { Operation = Operation.GetXml }),
    ];

    public static Scenario Get(string name) => All.Single(scenario => scenario.Name == name);

    /// <summary>The same data as json nodes, parsed from text: what every language binding passes.</summary>
    public static JsonNode? Json(object? data) => JsonText(data) is { } text ? JsonNode.Parse(text) : null;

    public static string? JsonText(object? data) => data is null ? null : JsonSerializer.Serialize(data);

    public static Dictionary<string, object?> Members(params (string Key, object? Value)[] members) =>
        members.ToDictionary(member => member.Key, member => member.Value, StringComparer.Ordinal);

    public static List<object?> List(int count, Func<int, object?> item) => [.. Enumerable.Range(0, count).Select(item)];

    /// <summary>The data of the loops over rows; <see cref="Person"/> is the same as a class.</summary>
    public static Dictionary<string, object?> Row(int i) =>
        Members(("name", $"Name {i}"), ("amount", i * 1.5), ("city", $"City {i % 17}"), ("vip", i % 3 == 0));

    private static Work Fields(byte[] template) =>
        new(template, Members([("company", "ACME"), .. Enumerable.Range(0, 50).Select(i => ($"f{i}", (object?)$"value {i}"))]));

    private static Work Rows(int n, string body) =>
        new(Docx(body), Members(("company", "ACME"), ("rows", List(n, Row))));

    /// <summary>A loop over <paramref name="n"/> items of one member each.</summary>
    private static Work Items(int n, string content, Func<int, object?> value) => new(
        Docx(Paragraph("{#rows}") + content + Paragraph("{/rows}")),
        Members(("company", "ACME"), ("rows", List(n, i => Members(("value", value(i)))))));

    /// <summary>20 KB that do not compress, as a photo does not. The library never decodes an image.</summary>
    private static Dictionary<string, object?> Image(int seed, bool sized)
    {
        var source = new byte[20_000];
        var state = (uint)(seed + 1) * 2654435761;
        for (var i = 0; i < source.Length; i++)
        {
            state = (state * 1664525) + 1013904223;
            source[i] = (byte)(state >> 24);
        }

        var image = Members(("_type", "image"), ("source", Convert.ToBase64String(source)), ("format", MimeType.Png), ("altText", string.Create(CultureInfo.InvariantCulture, $"Picture {seed}")));
        if (sized)
        {
            image["width"] = 100;
            image["height"] = 50;
        }
        return image;
    }
}

/// <summary>The data of "loop-rows" in every form the library accepts.</summary>
public sealed record DataForm(string Name, Func<int, object?> Create)
{
    public override string ToString() => Name;
}

public static class DataForms
{
    public static IReadOnlyList<DataForm> All { get; } =
    [
        new("dictionaries", Rows),
        new("objects", n => new { company = "ACME", rows = Enumerable.Range(0, n).Select(Person.Create).ToArray() }),
        new("lazy-sequence", n => new { company = "ACME", rows = Enumerable.Range(0, n).Select(Person.Create) }),
        new("json-nodes", n => Scenarios.Json(Rows(n))),
        new("json-elements", n => JsonSerializer.Deserialize<JsonElement>(Scenarios.JsonText(Rows(n))!)),
    ];

    private static Dictionary<string, object?> Rows(int n) => Scenarios.Members(("company", "ACME"), ("rows", Scenarios.List(n, Scenarios.Row)));
}

/// <summary>A row of the loops as a class, whose properties are read by reflection.</summary>
public sealed record Person(string Name, double Amount, string City, bool Vip)
{
    public static Person Create(int i) => new($"Name {i}", i * 1.5, $"City {i % 17}", i % 3 == 0);
}
