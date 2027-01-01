using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Easy.Template.XCS.Interop;

namespace Easy.Template.XCS.Cli;

/// <summary>The streams of a run, so that tests can run the command line in memory. Text is UTF-8 without a BOM.</summary>
internal sealed class CliConsole(Stream input, Stream output, Stream error)
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public Stream In { get; } = input;
    public Stream Out { get; } = output;

    public void WriteLine(string text) => Write(Out, text);
    public void Error(string text) => Write(error, text);

    private static void Write(Stream stream, string text)
    {
        stream.Write(Utf8.GetBytes(text + "\n"));
        stream.Flush();
    }
}

/// <summary>
/// The command line over the same calls the language bindings make. Exit codes: 0 success, 1 failed, 2 invalid input
/// or usage, 3 not found.
/// </summary>
internal static class Cli
{
    public const int Success = 0;
    public const int Failed = 1;
    public const int Invalid = 2;
    public const int NotFound = 3;

    public const string Usage = """
        usage: easytemplate <command> [arguments]

          process <template.docx> [<data.json>] -o <out.docx> [--set name=value]... [--skip-empty] [--force] [options]
              fill the template with JSON data: {"name":"Ana","items":[{"price":10}]}
          tags <file.docx> [--pretty] [options]
              the tags of the body, headers and footers, as JSON
          text <file.docx> [--part main|headers|footers]
              the text of a part
          xml <file.docx> [--part main|headers|footers]
              the XML of a part (of the first header or footer)
          version

        options:
          --delimiters <start> <end>    the marks of a tag, e.g. --delimiters '{{' '}}'
          --options <options.json>      every option: {"delimiters":{...},"skipEmptyTags":true,"maxXmlDepth":20}

        '-' reads a file from stdin, or writes the output file to stdout. An output file that exists is replaced only
        with --force. Images in the data are {"_type":"image","source":"<base64>","format":"image/png","width":100,
        "height":50}; links are {"_type":"link","text":"Home","target":"https://example.com"}.
        Exit codes: 0 ok, 1 failed, 2 invalid input, 3 not found.
        """;

    public static int Run(string[] args, CliConsole console)
    {
        if (args is [] or ["help" or "--help" or "-h", ..])
        {
            console.WriteLine(Usage);
            return args is [] ? Invalid : Success;
        }
        try
        {
            switch (args[0])
            {
                case "version" or "--version":
                    console.WriteLine(TemplateInterop.LibraryVersion);
                    return Success;
                case "process":
                    Process(new CliArguments(args[1..], ["-o", "--set", "--skip-empty", "--force", "--delimiters", "--options"]), console);
                    return Success;
                case "tags":
                    Tags(new CliArguments(args[1..], ["--pretty", "--delimiters", "--options"]), console);
                    return Success;
                case "text":
                    Part(new CliArguments(args[1..], ["--part"]), console, TemplateInterop.DocumentText);
                    return Success;
                case "xml":
                    Part(new CliArguments(args[1..], ["--part"]), console, TemplateInterop.DocumentXml);
                    return Success;
                default:
                    throw new CliException($"Unknown command '{args[0]}'. Run 'easytemplate help' for the commands.", Invalid);
            }
        }
#pragma warning disable CA1031 // A command line reports every failure as a message and an exit code.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            console.Error("error: " + exception.Message);
            return exception switch
            {
                CliException known => known.ExitCode,
                FileNotFoundException or DirectoryNotFoundException => NotFound,
                JsonException or ArgumentException => Invalid,
                _ => Failed,
            };
        }
    }

    private static void Process(CliArguments arguments, CliConsole console)
    {
        var (template, dataPath) = arguments.Values switch
        {
            [var file] => (file, null),
            [var file, var json] => (file, json),
            _ => throw new CliException("process needs <template.docx> and, unless --set gives the data, <data.json>.", Invalid),
        };
        var output = arguments.Output ?? throw new CliException("process needs -o <out.docx> (or -o - for stdout).", Invalid);
        if (template == "-" && dataPath == "-")
            throw new CliException("Only one of the template and the data can come from stdin.", Invalid);
        if (output != "-" && File.Exists(output) && !arguments.Force)
            throw new CliException($"{output} exists; --force replaces it.", Invalid);

        var data = dataPath is null ? [] : ReadObject(dataPath, "The data", console);
        foreach (var (name, value) in arguments.Set)
            data[name] = value;

        var result = WithDocument(template, console, document =>
        {
            Check(TemplateInterop.DocumentProcess(document, data.ToJsonString(), Options(arguments, console), out var docx));
            return docx;
        });
        if (output == "-")
        {
            console.Out.Write(result);
            console.Out.Flush();
        }
        else
        {
            File.WriteAllBytes(output, result);
        }
    }

    private static void Tags(CliArguments arguments, CliConsole console)
    {
        var json = WithDocument(Only(arguments), console, document =>
        {
            Check(TemplateInterop.DocumentTags(document, Options(arguments, console), out var tags));
            return tags;
        });
        console.WriteLine(arguments.Pretty ? Indent(json) : json);
    }

    private delegate TemplateStatus ReadPart(nint document, string? part, out string result);

    private static void Part(CliArguments arguments, CliConsole console, ReadPart read) =>
        console.WriteLine(WithDocument(Only(arguments), console, document =>
        {
            Check(read(document, arguments.Part, out var result));
            return result;
        }));

    private static string Only(CliArguments arguments) =>
        arguments.Values is [var file] ? file : throw new CliException("This command needs one <file.docx>.", Invalid);

    private static T WithDocument<T>(string path, CliConsole console, Func<nint, T> action)
    {
        Check(TemplateInterop.DocumentOpen(Read(path, console), out var document));
        try
        {
            return action(document);
        }
        finally
        {
            TemplateInterop.DocumentClose(document);
        }
    }

    /// <summary>The options as JSON: those of <c>--options</c>, with the other options of the command line on top.</summary>
    private static string Options(CliArguments arguments, CliConsole console)
    {
        var options = arguments.OptionsFile is { } path ? ReadObject(path, "The options", console) : [];
        if (arguments.SkipEmpty)
            options["skipEmptyTags"] = true;
        if (arguments.Delimiters is var (start, end))
        {
            if (options["delimiters"] is not JsonObject delimiters)
                options["delimiters"] = delimiters = [];
            delimiters["tagStart"] = start;
            delimiters["tagEnd"] = end;
        }
        return options.ToJsonString();
    }

    private static JsonObject ReadObject(string path, string what, CliConsole console) =>
        JsonNode.Parse(Read(path, console)) as JsonObject ?? throw new CliException($"{what} must be a JSON object.", Invalid);

    private static byte[] Read(string path, CliConsole console)
    {
        if (path != "-")
            return WithoutBom(File.ReadAllBytes(path));
        using var memory = new MemoryStream();
        console.In.CopyTo(memory);
        return WithoutBom(memory.ToArray());
    }

    /// <summary>Windows editors start UTF-8 files with a byte order mark, which JSON does not allow. A .docx never has one.</summary>
    private static byte[] WithoutBom(byte[] bytes) => bytes is [0xEF, 0xBB, 0xBF, .. var rest] ? rest : bytes;

    private static string Indent(string json)
    {
        using var document = JsonDocument.Parse(json);
        using var memory = new MemoryStream();
        using (var writer = new Utf8JsonWriter(memory, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            document.WriteTo(writer);
        return Encoding.UTF8.GetString(memory.ToArray());
    }

    private static void Check(TemplateStatus status)
    {
        if (status == TemplateStatus.Ok)
            return;
        var message = TemplateInterop.LastErrorMessage ?? status.ToString();
        throw new CliException(message, status is TemplateStatus.Failed or TemplateStatus.Io ? Failed : Invalid);
    }
}

/// <summary>A failure that says what to tell the user and how to exit.</summary>
internal sealed class CliException(string message, int exitCode) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}

/// <summary>The arguments after the command: values in order, and the options that the command allows.</summary>
internal sealed class CliArguments
{
    public CliArguments(string[] args, string[] allowed)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i] == "--out" ? "-o" : args[i];
            if (arg == "-" || !arg.StartsWith('-'))
            {
                Values.Add(arg);
                continue;
            }
            if (!allowed.Contains(arg))
                throw new CliException($"Unknown option '{arg}'.", Cli.Invalid);
            switch (arg)
            {
                case "-o": Output = Next(); break;
                case "--force": Force = true; break;
                case "--skip-empty": SkipEmpty = true; break;
                case "--pretty": Pretty = true; break;
                case "--part": Part = Next(); break;
                case "--options": OptionsFile = Next(); break;
                case "--delimiters": Delimiters = (Next(), Next()); break;
                case "--set":
                    var pair = Next().Split('=', 2);
                    Set.Add(pair is [{ Length: > 0 } name, var value] ? (name, value) : throw new CliException("--set takes name=value.", Cli.Invalid));
                    break;
            }

            string Next() => ++i < args.Length ? args[i] : throw new CliException($"{arg} needs a value.", Cli.Invalid);
        }
    }

    public List<string> Values { get; } = [];
    public List<(string Name, string Value)> Set { get; } = [];
    public string? Output { get; }
    public string? Part { get; }
    public string? OptionsFile { get; }
    public (string Start, string End)? Delimiters { get; }
    public bool Force { get; }
    public bool SkipEmpty { get; }
    public bool Pretty { get; }
}
