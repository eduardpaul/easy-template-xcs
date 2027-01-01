using System.Text.Json.Nodes;

namespace Easy.Template.XCS.Benchmarks;

internal static class Runner
{
    /// <summary>Runs the work once with its data as <paramref name="data"/>; returns the document, the text, or null.</summary>
    public static object? Run(TemplateHandler handler, Work work, object? data)
    {
        switch (work.Operation)
        {
            case Operation.ParseTags:
                return handler.ParseTagsAsync(work.Template).GetAwaiter().GetResult();
            case Operation.GetText:
                return handler.GetTextAsync(work.Template).GetAwaiter().GetResult();
            case Operation.GetXml:
                return handler.GetXmlAsync(work.Template).GetAwaiter().GetResult();
            default:
                return data is JsonNode json
                    ? handler.ProcessAsync(work.Template, json).GetAwaiter().GetResult()
                    : handler.ProcessAsync(work.Template, data).GetAwaiter().GetResult();
        }
    }
}
