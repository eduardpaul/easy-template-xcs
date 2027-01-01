using System.Buffers;

namespace Easy.Template.XCS.Utils;

public static class TextUtils
{
    // Copied from: https://gist.github.com/thanpolas/244d9a13151caf5a12e42208b6111aa6
    // And see: https://unicode-table.com/en/sets/quotation-marks/
    private static readonly SearchValues<char> NonStandardDoubleQuotes = SearchValues.Create("“”«»„‟❝❞〝〞〟＂");

    public static string NormalizeDoubleQuotes(string text)
    {
        if (!text.AsSpan().ContainsAny(NonStandardDoubleQuotes))
            return text;

        var characters = text.ToCharArray();
        characters.AsSpan().ReplaceAny(NonStandardDoubleQuotes, '"');
        return new string(characters);
    }
}
