using System.Collections;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Easy.Template.XCS.Test.Unit.Performance;

/// <summary>
/// What grows with the document or the data has to grow in proportion. These tests count, or compare the memory
/// allocated for two sizes (which does not depend on the machine), rather than measure time. benchmarks/ does that.
/// </summary>
public class ScalingTests
{
    private const int Size = 300;

    [Fact]
    public async Task ALazySequenceIsReadAFixedNumberOfTimes()
    {
        var rows = new CountingSequence(Size);

        var text = await TextAsync(Paragraph("{#rows}{name}{/rows}"), new Dictionary<string, object?> { ["rows"] = rows });

        Assert.Equal(string.Concat(Enumerable.Range(0, Size).Select(i => $"Name{i}")), text);
        Assert.InRange(rows.ItemsRead, Size, Size * 5);
    }

    public static TheoryData<string> Templates => ["text", "tags in one run", "conditions in one paragraph", "conditions", "rows", "json rows"];

    [Theory]
    [MemberData(nameof(Templates))]
    public void MemoryGrowsInProportion(string template)
    {
        // once before measuring, for everything that is only allocated the first time
        Allocated(template, Size);

        var small = Allocated(template, Size);
        var large = Allocated(template, Size * 8);

        // 8 when in proportion and 64 when quadratic; what does not depend on the size makes it less than 8
        Assert.InRange(large / (double)small, 1, 14);
    }

    [Fact]
    public void SearchingTextWithoutTagsAllocatesLittle()
    {
        var text = new string('x', 100_000);
        var docx = TestDocx.Create(Paragraph(text));
        var handler = new TemplateHandler();
        ParseTags();

        var before = GC.GetAllocatedBytesForCurrentThread();
        ParseTags();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // the text itself is read a few times; an object for each character would be several MB
        Assert.InRange(allocated, 0, 1_500_000);

        void ParseTags() => Assert.Empty(Complete(handler.ParseTagsAsync(docx)));
    }

    private static long Allocated(string template, int size)
    {
        var (body, data) = Create(template, size);
        var docx = TestDocx.Create(body);
        var handler = new TemplateHandler();

        var before = GC.GetAllocatedBytesForCurrentThread();
        Complete(handler.ProcessAsync(docx, data));
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static (string Body, object Data) Create(string template, int size)
    {
        var data = new Dictionary<string, object?> { ["yes"] = true, ["name"] = "John" };
        switch (template)
        {
            case "text":
                return (Repeat(size, Paragraph("Some text without any tags.")), data);
            case "tags in one run":
                return (Paragraph(Repeat(size, "{name}, ")), data);
            case "conditions in one paragraph":
                return ("<w:p>" + Repeat(size, Run("{#yes}") + Run("shown") + Run("{/yes}")) + "</w:p>", data);
            case "conditions":
                return (Repeat(size, Paragraph("{#yes}") + Paragraph("shown") + Paragraph("{/yes}")), data);
            default:
                var rows = new JsonArray([.. Enumerable.Range(0, size).Select(i => new JsonObject { ["name"] = $"Name{i}" })]);
                var json = new JsonObject { ["rows"] = rows };
                return (Paragraph("{#rows}") + Paragraph("{name}") + Paragraph("{/rows}"),
                    template == "rows" ? json : JsonSerializer.SerializeToElement(json));
        }
    }

    private static async Task<string> TextAsync(string body, object data)
    {
        var handler = new TemplateHandler();
        return await handler.GetTextAsync(await handler.ProcessAsync(TestDocx.Create(body), data));
    }

    /// <summary>The library does not wait for anything here, so all of it runs on the thread that is measured.</summary>
    private static T Complete<T>(Task<T> task)
    {
        Assert.True(task.IsCompleted);
        return task.GetAwaiter().GetResult();
    }

    private static string Repeat(int times, string text) => new StringBuilder().Insert(0, text, times).ToString();

    private static string Paragraph(string text) => "<w:p>" + Run(text) + "</w:p>";

    private static string Run(string text) => $"<w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r>";

    private sealed class CountingSequence(int count) : IEnumerable<object>
    {
        public int ItemsRead { get; private set; }

        public IEnumerator<object> GetEnumerator()
        {
            for (var i = 0; i < count; i++)
            {
                ItemsRead++;
                yield return new Dictionary<string, object?> { ["name"] = $"Name{i}" };
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
