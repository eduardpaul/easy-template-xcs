// Fills a template with the published Easy.Template.XCS package from nuget.org, and checks the result: dotnet run.
// Writes out/demo.docx, and exits with 1 when anything is not as expected.
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Easy.Template.XCS;
using Easy.Template.XCS.Plugins.Image;

var here = Folder();
var fixtures = Path.GetFullPath(Path.Combine(here, "..", "..", "..", "tests", "fixtures"));
var output = Path.Combine(here, "out");
Directory.CreateDirectory(output);
var failures = 0;
void Check(bool condition, string what)
{
    Console.WriteLine($"{(condition ? "ok   " : "FAIL ")} {what}");
    failures += condition ? 0 : 1;
}

Console.WriteLine($"Easy.Template.XCS {TemplateHandler.Version} on .NET {Environment.Version}");
var handler = new TemplateHandler();

// A loop, from an object and from JSON.
var loop = File.ReadAllBytes(Path.Combine(fixtures, "files", "loop - simple.docx"));
var filled = await handler.ProcessAsync(loop, new { loop_prop = new[] { new { simple_prop = "first" }, new { simple_prop = "second" } } });
Check(await handler.GetTextAsync(filled) == "first!second!", "a loop is filled from an object");
filled = await handler.ProcessAsync(loop, JsonNode.Parse("""{ "loop_prop": [{ "simple_prop": "from JSON" }] }"""));
Check(await handler.GetTextAsync(filled) == "from JSON!", "and from JSON");

// An image.
var simple = File.ReadAllBytes(Path.Combine(fixtures, "files", "simple.docx"));
var image = new ImageContent { Source = File.ReadAllBytes(Path.Combine(fixtures, "res", "panda1.jpg")), Format = MimeType.Jpeg, Width = 200, Height = 120 };
filled = await handler.ProcessAsync(simple, new { simple_prop = image });
Check((await handler.GetXmlAsync(filled))!.ToString().Contains("<w:drawing>", StringComparison.Ordinal), "an image is placed");
File.WriteAllBytes(Path.Combine(output, "demo.docx"), filled);
Check((await handler.ParseTagsAsync(filled)).Count == 0, "no tag is left in out/demo.docx");

Console.WriteLine(failures == 0 ? "all checks passed" : $"{failures} checks failed");
return failures == 0 ? 0 : 1;

static string Folder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
