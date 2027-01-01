using System.Collections;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Easy.Template.XCS.Compilation;

namespace Easy.Template.XCS.Interop;

/// <summary>The options of a call, as JSON with camelCase names. What is not given keeps the library's default.</summary>
internal sealed record TemplateOptionsJson(bool? SkipEmptyTags, int? MaxXmlDepth, DelimitersJson? Delimiters)
{
    /// <summary>Reads the options; <c>null</c> or blank text gives the defaults.</summary>
    public static TemplateHandlerOptions Parse(string? json)
    {
        var options = new TemplateHandlerOptions();
        if (string.IsNullOrWhiteSpace(json) || JsonSerializer.Deserialize(json, InteropJson.Contract.TemplateOptionsJson) is not { } given)
            return options;

        options.SkipEmptyTags = given.SkipEmptyTags ?? options.SkipEmptyTags;
        options.MaxXmlDepth = given.MaxXmlDepth ?? options.MaxXmlDepth;
        if (given.Delimiters is { } delimiters)
        {
            var defaults = options.Delimiters;
            options.Delimiters = new Delimiters
            {
                TagStart = delimiters.TagStart ?? defaults.TagStart,
                TagEnd = delimiters.TagEnd ?? defaults.TagEnd,
                ContainerTagOpen = delimiters.ContainerTagOpen ?? defaults.ContainerTagOpen,
                ContainerTagClose = delimiters.ContainerTagClose ?? defaults.ContainerTagClose,
                TagOptionsStart = delimiters.TagOptionsStart ?? defaults.TagOptionsStart,
                TagOptionsEnd = delimiters.TagOptionsEnd ?? defaults.TagOptionsEnd,
            };
        }
        return options;
    }
}

/// <summary>The delimiters of <see cref="TemplateOptionsJson"/>.</summary>
internal sealed record DelimitersJson(
    string? TagStart,
    string? TagEnd,
    string? ContainerTagOpen,
    string? ContainerTagClose,
    string? TagOptionsStart,
    string? TagOptionsEnd);

/// <summary>One tag of a template, as JSON with camelCase names.</summary>
internal sealed record TagJson(string Name, string RawText, TagDisposition Disposition, TagPlacement Placement, JsonNode? Options)
{
    public static TagJson From(Tag tag) =>
        new(tag.Name, tag.RawText, tag.Disposition, tag.Placement, tag.Options is null ? null : ToNode(tag.Options));

    /// <summary>A value of the tag options parser (text, numbers, booleans, lists and objects of them) as JSON.</summary>
    private static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        string text => JsonValue.Create(text),
        bool flag => JsonValue.Create(flag),
        long number => JsonValue.Create(number),
        double number => JsonValue.Create(number),
        IReadOnlyDictionary<string, object?> members => new JsonObject(members.Select(pair => KeyValuePair.Create(pair.Key, ToNode(pair.Value)))),
        IEnumerable items => new JsonArray([.. items.Cast<object?>().Select(ToNode)]),
        _ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture)),
    };
}

/// <summary>
/// Source-generated serialization for every payload that crosses a language boundary: no reflection, so it works
/// trimmed, under Native AOT and in the browser.
/// </summary>
[JsonSerializable(typeof(TemplateOptionsJson))]
[JsonSerializable(typeof(List<TagJson>))]
internal sealed partial class InteropJson : JsonSerializerContext
{
    /// <summary>
    /// camelCase names; text is written as UTF-8 rather than \u escapes, which programs read better. A misspelled
    /// option is an error rather than ignored.
    /// </summary>
    public static InteropJson Contract { get; } = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters =
        {
            new JsonStringEnumConverter<TagDisposition>(JsonNamingPolicy.CamelCase),
            new JsonStringEnumConverter<TagPlacement>(JsonNamingPolicy.CamelCase),
        },
    });
}
