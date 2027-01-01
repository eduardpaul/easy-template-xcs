using System.Globalization;
using System.Text;
using static Easy.Template.XCS.Benchmarks.TemplateBuilder;

namespace Easy.Template.XCS.Benchmarks;

/// <summary>
/// Small templates that mix everything in ways nobody would write down: tags next to each other, in pieces and inside
/// each other, in paragraphs, lists and tables, between links, bookmarks and pictures, and mistakes. For
/// <see cref="Golden"/>: what an optimization breaks is usually such a combination. The same seed gives the same template.
/// </summary>
#pragma warning disable CA5394 // Repeatable is the point.
internal static class RandomTemplates
{
    public const int Count = 3000;

    private static readonly string[] Names = ["a", "b", "text", "missing", "empty", "picture", "link", "xml", "0", "name"];
    private static readonly string[] Pictures = ["picture", "picture", "picture", "a", "missing"];
    private static readonly string[] Loops = ["yes", "no", "list", "one", "none", "missing"];
    private static readonly string[] Options = ["", "", "", "", " [loopOver: \"paragraph\"]", " [loopOver: \"row\"]", " [loopOver: “column”]", " [loopOver: \"content\"]"];
    private static readonly string[] Words = ["x", " ", "some text ", ", ", "é", "{", "}", "<w:tab/>"];

    public static (byte[] Template, TemplateHandlerOptions Options, Dictionary<string, object?> Data) Create(int seed)
    {
        var writer = new Writer(new Random(seed), twoCharacters: seed % 3 == 0);
        var body = writer.Body();
        var delimiters = seed % 3 == 0 ? new Delimiters { TagStart = "{{", TagEnd = "}}" } : new Delimiters();
        return (Docx(body, writer.Paragraph()), new TemplateHandlerOptions { Delimiters = delimiters, SkipEmptyTags = seed % 7 == 0 }, Data(depth: 0));
    }

    private static Dictionary<string, object?> Data(int depth)
    {
        var data = Scenarios.Members(
            ("a", $"A{depth}"),
            ("b", "first\nsecond\n"),
            ("text", "  spaces  "),
            ("empty", ""),
            ("picture", Scenarios.Members(("_type", "image"), ("format", depth == 1 ? MimeType.Bmp : MimeType.Png), ("source", Convert.ToBase64String([1, 2, (byte)depth])), ("width", 10), ("height", 20.5))),
            ("link", Scenarios.Members(("_type", "link"), ("target", "https://example.com/" + depth))),
            ("xml", Scenarios.Members(("_type", "rawXml"), ("replaceParagraph", depth == 2), ("xml", depth == 2 ? TemplateBuilder.Paragraph("raw") : "<w:br/>"))),
            ("yes", true),
            ("no", false),
            ("none", new List<object?>()));
        if (depth < 3)
        {
            data["list"] = new List<object?> { Data(depth + 1), Scenarios.Members(("a", "only a")), Data(depth + 2) };
            data["one"] = new List<object?> { Data(depth + 1) };
        }
        return data;
    }

    private sealed class Writer(Random random, bool twoCharacters)
    {
        private int ids = 5;

        public string Body()
        {
            var blocks = new StringBuilder();
            for (var i = random.Next(1, 6); i > 0; i--)
                blocks.Append(Block(depth: 0));
            return blocks.ToString();
        }

        public string Paragraph() => Paragraph(Inline(depth: 0));

        private string Block(int depth)
        {
            switch (random.Next(depth > 2 ? 4 : 9))
            {
                case 0:
                    return ListItem("").Replace(Run(""), Inline(depth), StringComparison.Ordinal);
                case 1:
                case 2:
                case 3:
                    return Paragraph(Inline(depth));
                case 4:
                    return Cells(depth);
                case 5:
                    return Picture(ids++, Tag(Pick(Pictures)));
                default:
                    // a loop over blocks, with something around its tags
                    var (open, close) = LoopTags();
                    var inside = new StringBuilder();
                    for (var i = random.Next(3); i > 0; i--)
                        inside.Append(Block(depth + 1));
                    return random.Next(4) == 0
                        ? ListItem(open + "item") + inside + ListItem(Tag(Pick(Names)) + close)
                        : Paragraph(Inline(3) + Pieces(open) + Inline(3)) + inside + Paragraph(Inline(3) + Pieces(close) + Inline(3));
            }
        }

        private string Cells(int depth)
        {
            var (open, close) = LoopTags();
            return random.Next(3) switch
            {
                0 => Table(["Head", "Head"], [open + Tag("a"), Tag("b") + close], ["Foot", Tag("text")]),
                1 => Table(["Head", open + Tag("a")], ["Head", Tag("b") + close], ["Foot", Tag("text")]),
                _ => Table(["Head", "@"], ["Head", Tag("b")]).Replace(Run("@"), Inline(depth), StringComparison.Ordinal),
            };
        }

        private static string Paragraph(string content) =>
            "<w:p w:rsidR=\"00AB12CD\"><w:pPr><w:jc w:val=\"center\"/></w:pPr>" + content + "</w:p>";

        /// <summary>Runs, and what stands between them.</summary>
        private string Inline(int depth)
        {
            var content = new StringBuilder();
            for (var i = random.Next(5); i > 0; i--)
            {
                switch (random.Next(10))
                {
                    case 0:
                        var id = ids++;
                        content.Append(CultureInfo.InvariantCulture, $"<w:bookmarkStart w:id=\"{id}\" w:name=\"b{id}\"/>").Append(Pieces("marked" + Tag("a"))).Append(CultureInfo.InvariantCulture, $"<w:bookmarkEnd w:id=\"{id}\"/>");
                        break;
                    case 1:
                        content.Append("<w:hyperlink w:anchor=\"b5\">").Append(Run("go " + Tag(Pick(Names)))).Append("</w:hyperlink>");
                        break;
                    case 2:
                        var picture = Picture(ids++, Tag(Pick(Pictures)));
                        content.Append(picture.AsSpan(5, picture.Length - 11));
                        break;
                    case 3 or 4 when depth < 3:
                        var (open, close) = LoopTags();
                        content.Append(Pieces(open + Pick(Words))).Append(Inline(depth + 1)).Append(Pieces(Pick(Words) + close));
                        break;
                    case 5 when depth < 3:
                        var (start, end) = LoopTags();
                        content.Append(Run(start + Tag("a") + end + Tag("b") + start + "again" + end));
                        break;
                    case 6:
                        content.Append(Run(Tag(Pick(Names)) + Pick(Words) + Tag(Pick(Names)) + Tag(Pick(Names))));
                        break;
                    default:
                        content.Append(Pieces(Pick(Words) + Tag(Pick(Names)) + Pick(Words)));
                        break;
                }
            }
            return content.ToString();
        }

        /// <summary>The text in one run, or cut into several at any place.</summary>
        private string Pieces(string text)
        {
            if (random.Next(3) > 0)
                return Run(text);

            text = text.Replace("<w:tab/>", "", StringComparison.Ordinal);
            var runs = new StringBuilder();
            while (text.Length > 0)
            {
                var length = random.Next(1, text.Length + 1);
                runs.Append(Run(text[..length]));
                text = text[length..];
            }
            return runs.ToString();
        }

        private static string Run(string text) =>
            TemplateBuilder.Run(text.Replace("<w:tab/>", "</w:t><w:tab/><w:t>", StringComparison.Ordinal));

        private (string Open, string Close) LoopTags() =>
            (Tag("#" + Pick(Loops) + Pick(Options)), random.Next(300) == 0 ? "" : Tag("/"));

        private string Tag(string content) => twoCharacters ? "{{" + content + "}}" : "{" + content + "}";

        private string Pick(string[] values)
        {
            // stray delimiters fail the whole template, so they are rare
            var value = values[random.Next(values.Length)];
            return value is "{" or "}" && random.Next(twoCharacters ? 2 : 15) > 0 ? "-" : value;
        }
    }
}
#pragma warning restore CA5394
