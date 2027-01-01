using Easy.Template.XCS.Compilation;
using Xunit;

namespace Easy.Template.XCS.Test.Unit.Compilation;

/// <summary>
/// A text node with many tags is split once, not once for each tag.
/// </summary>
public class ManyTagsInOneNodeTests
{
    [Theory]
    [InlineData("{a}{b}{c}", "ABC")]
    [InlineData(" {a} , {b} ", " A , B ")]
    [InlineData("x{a}{b}y{c}z", "xAByCz")]
    [InlineData("{a}|{b}|{", "}{a}", null)]
    [InlineData("x{a", "}y{b}z{c}w{a", "}.", "xAyBzCwA.")]
    [InlineData("x{a", "}{b}{c}{a", "}", "xABCA")]
    [InlineData("{a", "}", "A")]
    public async Task EveryTagIsReplaced(params string?[] runsAndExpected)
    {
        var runs = runsAndExpected[..^1];
        var expected = runsAndExpected[^1];
        foreach (var delimiters in new[] { new Delimiters(), new Delimiters { TagStart = "{{", TagEnd = "}}" } })
        {
            var twice = delimiters.TagStart.Length == 2;
            var body = "<w:p>" + string.Concat(runs.Select(run =>
                $"<w:r><w:rPr><w:b/></w:rPr><w:t xml:space=\"preserve\">{(twice ? run!.Replace("{", "{{").Replace("}", "}}") : run)}</w:t></w:r>")) + "</w:p>";
            var handler = new TemplateHandler(new TemplateHandlerOptions { Delimiters = delimiters });
            var data = new Dictionary<string, object?> { ["a"] = "A", ["b"] = "B", ["c"] = "C" };

            if (expected is null)
            {
                // "{}" is a tag without a name
                Assert.Equal(4, (await handler.ParseTagsAsync(TestDocx.Create(body))).Count);
                continue;
            }
            Assert.Equal(expected, await handler.GetTextAsync(await handler.ProcessAsync(TestDocx.Create(body), data)));
        }
    }
}
