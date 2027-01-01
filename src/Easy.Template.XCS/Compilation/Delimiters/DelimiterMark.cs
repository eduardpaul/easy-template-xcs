using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Easy.Template.XCS.Compilation.Delimiters;

public abstract class DelimiterMark
{
    /// <summary>
    /// Is this an open delimiter or a close delimiter.
    /// </summary>
    public bool IsOpen { get; set; }

    /// <summary>
    /// Index inside the text node / attribute value.
    /// </summary>
    public int Index { get; set; }

    public abstract TagPlacement Placement { get; }
}

public sealed class TextNodeDelimiterMark : DelimiterMark
{
    public override TagPlacement Placement => TagPlacement.TextNode;

    public required Text XmlTextNode { get; set; }

    /// <summary>
    /// Is there nothing but the tag of this delimiter in its text node, because the rest was already split off.
    /// </summary>
    internal bool IsTrimmed { get; set; }
}

public sealed class AttributeDelimiterMark : DelimiterMark
{
    public override TagPlacement Placement => TagPlacement.Attribute;

    public required OpenXmlElement XmlNode { get; set; }

    public required string AttributeName { get; set; }
}
