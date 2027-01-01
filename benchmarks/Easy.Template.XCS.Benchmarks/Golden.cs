using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Easy.Template.XCS.Compilation;
using Easy.Template.XCS.Interop;

namespace Easy.Template.XCS.Benchmarks;

/// <summary>
/// Writes the output of every scenario and of every test fixture, and a manifest of their SHA-256 hashes: run it before
/// and after a change and compare the two manifests. Documents are recorded entry by entry (name, size and hash of the
/// decompressed content, in zip order), since a zip also holds the time it was written. Failures are recorded too.
/// </summary>
internal static partial class Golden
{
    private static readonly string[] Parts = ["main", "headers", "footers"];

    public static int Run(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var manifest = new StringBuilder();

        void Record(string name, Func<object?> run)
        {
            string text;
            try
            {
                text = Describe(run());
            }
#pragma warning disable CA1031 // A template that must fail is part of the output that is compared.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                text = $"{exception.GetType().Name}: {exception.Message}";
            }
            var bytes = Encoding.UTF8.GetBytes(text);
            File.WriteAllBytes(Path.Combine(outputDirectory, name + ".txt"), bytes);
            manifest.Append(Convert.ToHexStringLower(SHA256.HashData(bytes))).Append("  ").Append(name).Append('\n');
        }

        foreach (var scenario in Scenarios.All)
        {
            foreach (var size in new[] { 0, 1, 2, 3, scenario.Sizes[0], scenario.Sizes[1] })
            {
                var work = scenario.Create(size);
                Record($"{scenario.Name}.{size}.json", () => Runner.Run(new TemplateHandler(), work, Scenarios.Json(work.Data)));
                Record($"{scenario.Name}.{size}.objects", () => Runner.Run(new TemplateHandler(), work, work.Data));
                Record($"{scenario.Name}.{size}.no-data", () => Runner.Run(new TemplateHandler(), work, null));
            }
        }

        foreach (var form in DataForms.All)
        {
            var work = Scenarios.Get("loop-rows").Create(25);
            Record($"data.{form.Name}", () => Runner.Run(new TemplateHandler(), work, form.Create(25)));
        }

        for (var seed = 0; seed < RandomTemplates.Count; seed++)
        {
            var (template, options, data) = RandomTemplates.Create(seed);
            Record($"random.{seed}.objects", () => new TemplateHandler(options).ProcessAsync(template, data).GetAwaiter().GetResult());
            Record($"random.{seed}.json", () => new TemplateHandler(options).ProcessAsync(template, Scenarios.Json(data)).GetAwaiter().GetResult());
            Record($"random.{seed}.tags", () => new TemplateHandler(options).ParseTagsAsync(template).GetAwaiter().GetResult());
        }

        foreach (var path in Directory.EnumerateFiles(FixtureDirectory(), "*.docx").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var template = File.ReadAllBytes(path);
            // Both, since some fixtures use other delimiters than the default ones.
            foreach (var (label, delimiters) in new[] { ("", new Delimiters()), (".double", new Delimiters { TagStart = "{{", TagEnd = "}}", ContainerTagOpen = ">>", ContainerTagClose = "<<" }) })
            {
                TemplateHandler Handler(bool skipEmpty = false) => new(new TemplateHandlerOptions { Delimiters = delimiters, SkipEmptyTags = skipEmpty });
                Record($"{name}{label}.tags", () => Handler().ParseTagsAsync(template).GetAwaiter().GetResult());
                foreach (var items in new[] { 0, 1, 3 })
                {
                    Record($"{name}{label}.{items}.objects", () => Handler().ProcessAsync(template, DataFor(Handler(), template, items)).GetAwaiter().GetResult());
                    Record($"{name}{label}.{items}.json", () => Handler().ProcessAsync(template, Scenarios.Json(DataFor(Handler(), template, items))).GetAwaiter().GetResult());
                }
                Record($"{name}{label}.skip-empty", () => Handler(skipEmpty: true).ProcessAsync(template, new System.Text.Json.Nodes.JsonObject()).GetAwaiter().GetResult());
            }
            Record($"{name}.interop", () =>
            {
                TemplateInterop.DocumentOpen(template, out var document);
                var result = new StringBuilder();
                foreach (var part in Parts)
                {
                    TemplateInterop.DocumentText(document, part, out var text);
                    TemplateInterop.DocumentXml(document, part, out var xml);
                    result.Append(text).Append('\n').Append(xml).Append('\n');
                }
                TemplateInterop.DocumentTags(document, null, out var tags);
                result.Append(tags).Append('\n');
                TemplateInterop.DocumentProcess(document, JsonSerializer.Serialize(DataFor(new TemplateHandler(), template, 2)), null, out var output);
                result.Append(TemplateInterop.LastErrorMessage).Append('\n').Append(Describe(output));
                TemplateInterop.DocumentClose(document);
                return result.ToString();
            });
        }

        File.WriteAllText(Path.Combine(outputDirectory, "manifest.sha256"), manifest.ToString());
        Console.WriteLine($"{manifest.ToString().Count(c => c == '\n')} outputs, manifest: {Path.Combine(outputDirectory, "manifest.sha256")}");
        return 0;
    }

    /// <summary>Data for any template, made from its tags: text for a tag, a list of <paramref name="items"/> for a loop.</summary>
    private static Dictionary<string, object?> DataFor(TemplateHandler handler, byte[] template, int items)
    {
        var index = 0;
        var tags = handler.ParseTagsAsync(template).GetAwaiter().GetResult();
        return Fill("", tags, ref index, items);
    }

    private static Dictionary<string, object?> Fill(string prefix, IReadOnlyList<Tag> tags, ref int index, int items)
    {
        var members = new Dictionary<string, object?>(StringComparer.Ordinal);
        while (index < tags.Count)
        {
            var tag = tags[index++];
            if (tag.Disposition == TagDisposition.Close)
                break;
            if (tag.Disposition == TagDisposition.Open)
            {
                var start = index;
                var rows = new List<object?>();
                for (var i = 0; i < Math.Max(items, 1); i++)
                {
                    index = start;
                    rows.Add(Fill($"{prefix}{tag.Name}{i}.", tags, ref index, items));
                }
                // Every other loop is a condition, so that both are covered.
                members[tag.Name] = start % 2 == 0 ? items > 0 : rows[..items];
                continue;
            }
            members[tag.Name] = tag.Placement == TagPlacement.Attribute
                ? Scenarios.Members(("_type", "image"), ("format", MimeType.Png), ("source", Convert.ToBase64String(Encoding.UTF8.GetBytes(prefix + tag.Name))), ("altText", "alt"), ("width", 30))
                : $"{prefix}{tag.Name}\nvalue";
        }
        return members;
    }

    private static string Describe(object? output) => output switch
    {
        null => "null",
        string text => text,
        XElement xml => xml.ToString(SaveOptions.DisableFormatting),
        IReadOnlyList<Tag> tags => string.Join('\n', tags.Select(tag => $"{tag.Disposition} {tag.Placement} {tag.Name} {tag.RawText} {JsonSerializer.Serialize(tag.Options)}")),
        byte[] { Length: 0 } => "empty",
        byte[] docx => DescribeZip(docx),
        _ => throw new ArgumentException($"No description of {output.GetType()}"),
    };

    private static string DescribeZip(byte[] docx)
    {
        var builder = new StringBuilder();
        var generatedIds = new Dictionary<string, string>(StringComparer.Ordinal);
        string Number(string id) => generatedIds.TryGetValue(id, out var number) ? number : generatedIds[id] = $"R#{generatedIds.Count}";

        using var zip = new ZipArchive(new MemoryStream(docx), ZipArchiveMode.Read);
        foreach (var entry in zip.Entries)
        {
            using var content = new MemoryStream();
            using (var stream = entry.Open())
                stream.CopyTo(content);
            var bytes = content.ToArray();
            var isText = entry.FullName.EndsWith(".xml", StringComparison.Ordinal) || entry.FullName.EndsWith(".rels", StringComparison.Ordinal);
            if (isText)
                bytes = Encoding.UTF8.GetBytes(GeneratedId().Replace(Encoding.UTF8.GetString(bytes), match => Number(match.Value)));
            builder.Append(CultureInfo.InvariantCulture, $"{entry.FullName} {bytes.Length} {Convert.ToHexStringLower(SHA256.HashData(bytes))}\n");
            if (isText)
                builder.Append(Encoding.UTF8.GetString(bytes)).Append('\n');
        }
        return builder.ToString();
    }

    /// <summary>The random relationship ids System.IO.Packaging gives to links: compared by order of appearance.</summary>
    [GeneratedRegex("\\bR[0-9a-f]{16}\\b")]
    private static partial Regex GeneratedId();

    private static string FixtureDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Easy.Template.XCS.slnx")))
                return Path.Combine(directory.FullName, "tests", "fixtures", "files");
        }
        throw new DirectoryNotFoundException($"No Easy.Template.XCS.slnx above {AppContext.BaseDirectory}.");
    }
}
