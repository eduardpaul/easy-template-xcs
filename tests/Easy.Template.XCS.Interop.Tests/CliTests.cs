using System.Text;
using Easy.Template.XCS.Cli;

namespace Easy.Template.XCS.Interop.Tests;

public sealed class CliTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("easytemplate-cli-").FullName;

    private static string Loop => TestFiles.Template("loop - simple.docx");

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void A_template_is_filled_from_a_json_file()
    {
        var (data, output) = (Path.Combine(folder, "data.json"), Path.Combine(folder, "out.docx"));
        File.WriteAllText(data, """{"loop_prop":[{"simple_prop":"ñ €"},{"simple_prop":2}]}""", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Assert.Equal((0, "", ""), Run(["process", Loop, data, "-o", output]));
        Assert.Equal((0, "ñ €!2!\n", ""), Run(["text", output]));

        var (code, _, error) = Run(["process", Loop, data, "-o", output]);
        Assert.Equal(2, code);
        Assert.Contains("--force", error, StringComparison.Ordinal);
        Assert.Equal(0, Run(["process", Loop, data, "-o", output, "--force"]).Code);
    }

    [Fact]
    public void Data_and_result_go_through_the_standard_streams()
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("""{"loop_prop":[{"simple_prop":"piped"}]}"""));
        using var output = new MemoryStream();
        using var error = new MemoryStream();

        Assert.Equal(0, Cli.Cli.Run(["process", Loop, "-", "-o", "-"], new CliConsole(input, output, error)));

        Assert.Equal((0, "piped!\n", ""), Run(["text", "-"], output.ToArray()));
    }

    [Fact]
    public void Values_and_options_can_be_given_on_the_command_line()
    {
        var (options, output) = (Path.Combine(folder, "options.json"), Path.Combine(folder, "set.docx"));
        Assert.Equal(0, Run(["process", TestFiles.Template("simple.docx"), "--set", "simple_prop=a=b", "-o", output]).Code);
        Assert.Equal("a=b\n", Run(["text", output]).Out);
        Assert.Equal(0, Run(["process", TestFiles.Template("simple.docx"), "--skip-empty", "-o", output, "--force"]).Code);
        Assert.Equal("{simple_prop}\n", Run(["text", output]).Out);

        File.WriteAllText(options, """{"delimiters":{"tagStart":"<","tagEnd":"}}"}}""");
        var (code, tags, _) = Run(["tags", TestFiles.Template("custom delimiters.docx"), "--options", options, "--delimiters", "{{", "}}", "--pretty"]);
        Assert.Equal(0, code);
        Assert.Contains("\"rawText\": \"{{", tags, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(0, "help")]
    [InlineData(0, "version")]
    [InlineData(2, "nope")]
    [InlineData(2, "tags")]
    [InlineData(2, "tags", "a.docx", "--force")]
    [InlineData(2, "process", "a.docx")]
    [InlineData(2, "process", "-", "-", "-o", "-")]
    [InlineData(2, "process", "a.docx", "-o")]
    [InlineData(2, "process", "a.docx", "-o", "b.docx", "--set", "novalue")]
    [InlineData(3, "text", "does-not-exist.docx")]
    public void Exit_codes(int expected, params string[] args) => Assert.Equal(expected, Run(args).Code);

    [Fact]
    public void A_file_that_is_not_a_document_is_invalid_input()
    {
        var (code, _, error) = Run(["text", "-"], "not a zip"u8.ToArray());
        Assert.Equal(2, code);
        Assert.StartsWith("error: ", error, StringComparison.Ordinal);
        Assert.Equal(2, Run(["text", Loop, "--part", "nope"]).Code);
    }

    private static (int Code, string Out, string Error) Run(string[] args, byte[]? stdin = null)
    {
        using var input = new MemoryStream(stdin ?? []);
        using var output = new MemoryStream();
        using var error = new MemoryStream();
        var code = Cli.Cli.Run(args, new CliConsole(input, output, error));
        return (code, Encoding.UTF8.GetString(output.ToArray()), Encoding.UTF8.GetString(error.ToArray()));
    }
}
