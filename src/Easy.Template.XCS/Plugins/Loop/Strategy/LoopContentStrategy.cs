using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Easy.Template.XCS.Compilation;
using Easy.Template.XCS.Errors;
using Easy.Template.XCS.Office;
using Easy.Template.XCS.Xml;

namespace Easy.Template.XCS.Plugins.Loop.Strategy;

/// <summary>
/// Repeats the content enclosed between the opening and closing tags.
/// This is the default strategy.
/// </summary>
public class LoopContentStrategy : ILoopStrategy
{
    public bool IsApplicable(TextNodeTag openTag, TextNodeTag closeTag, bool isCondition)
    {
        return true;
    }

    public SplitBeforeResult SplitBefore(TextNodeTag openTag, TextNodeTag closeTag)
    {
        // gather some info
        var firstParagraph = OfficeMarkup.Query.ContainingParagraphNode(openTag.XmlTextNode)
            ?? throw new TemplateSyntaxException($"Tag {openTag.RawText} is not inside a paragraph.");
        var lastParagraph = OfficeMarkup.Query.ContainingParagraphNode(closeTag.XmlTextNode)
            ?? throw new TemplateSyntaxException($"Tag {closeTag.RawText} is not inside a paragraph.");
        var areSame = firstParagraph == lastParagraph;

        // make sure the paragraphs are siblings
        if (firstParagraph.Parent != lastParagraph.Parent)
            throw new TemplateSyntaxException($"Open and close tags are not in the same container: {openTag.RawText} and {closeTag.RawText}. For example, one is inside a table cell and the other is not.");

        // the paragraph was already replaced by a loop that ends in it
        if (firstParagraph.Parent is null)
            throw new InvalidOperationException("The parent of this element is null.");

        // Split the paragraphs without inserting the new halves into the document: inserting and removing a paragraph
        // takes a scan of all the siblings before it, so a document of many small loops would take quadratic time.

        // split first paragraph - what comes before the tag stays in place
        var (beforeOpenTag, afterOpenTag) = OfficeMarkup.Modify.SplitRunByTextNode(openTag.XmlTextNode);

        // a single paragraph - what comes before and after the tags stays in place
        if (areSame)
        {
            var (beforeCloseTag, afterCloseTag) = OfficeMarkup.Modify.SplitRunByTextNode(closeTag.XmlTextNode);
            OfficeMarkup.Modify.RemoveEmptyRun(beforeCloseTag);
            if (afterOpenTag != afterCloseTag)
                OfficeMarkup.Modify.RemoveEmptyRun(afterOpenTag);

            var betweenTags = OfficeMarkup.Modify.CloneWithoutContent(firstParagraph);
            betweenTags.Append(XmlNodes.RemoveSiblings(beforeOpenTag, afterCloseTag));
            OfficeMarkup.Modify.RemoveEmptyRun(afterCloseTag);

            return new SplitBeforeResult
            {
                FirstNode = beforeOpenTag,
                NodesToRepeat = new List<OpenXmlElement> { betweenTags },
                LastNode = lastParagraph
            };
        }

        OfficeMarkup.Modify.RemoveEmptyRun(afterOpenTag);
        var afterFirstParagraph = OfficeMarkup.Modify.CloneWithoutContent(firstParagraph);
        afterFirstParagraph.Append(XmlNodes.RemoveSiblingsUntil(beforeOpenTag, null));
        OfficeMarkup.Modify.RemoveEmptyRun(beforeOpenTag);

        // split last paragraph - what comes after the tag stays in place
        var beforeLastParagraph = OfficeMarkup.Modify.DetachContentBefore(lastParagraph, closeTag.XmlTextNode);

        // extract all paragraphs in between
        var middleParagraphs = new List<OpenXmlElement> { afterFirstParagraph };
        middleParagraphs.AddRange(XmlNodes.RemoveSiblings(firstParagraph, lastParagraph));
        middleParagraphs.Add(beforeLastParagraph);

        return new SplitBeforeResult
        {
            FirstNode = firstParagraph,
            NodesToRepeat = middleParagraphs,
            LastNode = lastParagraph
        };
    }

    public void MergeBack(List<List<OpenXmlElement>> middleParagraphs, OpenXmlElement firstParagraph, OpenXmlElement lastParagraph)
    {
        // both tags were in a single paragraph
        if (firstParagraph is Run beforeOpenTag && lastParagraph is Paragraph paragraph)
        {
            if (middleParagraphs.TrueForAll(group => group.Count == 0 || group is [Paragraph]))
            {
                MergeIntoParagraph(middleParagraphs, beforeOpenTag);
                return;
            }

            // what comes before the opening tag gets a paragraph of its own
            var before = OfficeMarkup.Modify.CloneWithoutContent(paragraph);
            for (var child = paragraph.FirstChild; child != null;)
            {
                var next = child == beforeOpenTag ? null : child.NextSibling();
                if (child is not ParagraphProperties)
                {
                    child.Remove();
                    before.AppendChild(child);
                }
                child = next;
            }
            OfficeMarkup.Modify.RemoveEmptyRun(beforeOpenTag);
            paragraph.InsertBeforeSelf(before);
            firstParagraph = before;
        }

        // Note: after SplitBefore, 'firstParagraph' and 'lastParagraph' are
        // adjacent siblings. We always insert right after the last merged
        // paragraph (rather than before 'lastParagraph') since inserting after
        // a known node is O(1) in the OpenXml SDK while inserting before a node
        // requires a linear scan of its siblings.
        var mergeTo = firstParagraph;
        foreach (var curParagraphsGroup in middleParagraphs)
        {
            for (var i = 0; i < curParagraphsGroup.Count; i++)
            {
                // merge first paragraphs
                if (i == 0 && mergeTo is Paragraph && curParagraphsGroup[0] is Paragraph)
                {
                    OfficeMarkup.Modify.JoinParagraphs(mergeTo, curParagraphsGroup[0]);
                    continue;
                }

                // add middle and last paragraphs to the original document (and whatever replaced a paragraph, a table for
                // example, which cannot be joined)
                XmlNodes.InsertAfter(curParagraphsGroup[i], mergeTo);
                mergeTo = curParagraphsGroup[i];
            }
        }

        // merge last paragraph, and remove the old one
        if (mergeTo is Paragraph)
        {
            OfficeMarkup.Modify.JoinParagraphs(mergeTo, lastParagraph);
            XmlNodes.Remove(lastParagraph);
        }
    }

    /// <summary>
    /// Insert the content of the repeated paragraphs where the loop was.
    /// </summary>
    private static void MergeIntoParagraph(List<List<OpenXmlElement>> repeatedParagraphs, Run beforeOpenTag)
    {
        OpenXmlElement last = beforeOpenTag;
        foreach (var repeated in repeatedParagraphs.SelectMany(group => group))
        {
            foreach (var child in repeated.ChildElements.Where(child => child is not ParagraphProperties).ToList())
            {
                XmlNodes.InsertAfter(child, last);
                last = child;
            }
        }

        OfficeMarkup.Modify.RemoveEmptyRun(beforeOpenTag);
    }
}
