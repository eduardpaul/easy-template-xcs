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
            if (middleParagraphs.TrueForAll(group => group.Count == 1))
            {
                MergeIntoParagraph(middleParagraphs, beforeOpenTag, paragraph);
                return;
            }

            // what comes before the opening tag gets a paragraph of its own
            firstParagraph = OfficeMarkup.Modify.CloneWithoutContent(paragraph);
            while (paragraph.FirstChild is { } child && child != beforeOpenTag)
            {
                child.Remove();
                if (child is not ParagraphProperties)
                    firstParagraph.AppendChild(child);
            }
            beforeOpenTag.Remove();
            firstParagraph.AppendChild(beforeOpenTag);
            OfficeMarkup.Modify.RemoveEmptyRun(beforeOpenTag);
            paragraph.InsertBeforeSelf(firstParagraph);
        }

        // Note: after SplitBefore, 'firstParagraph' and 'lastParagraph' are
        // adjacent siblings. We always insert right after the last merged
        // paragraph (rather than before 'lastParagraph') since inserting after
        // a known node is O(1) in the OpenXml SDK while inserting before a node
        // requires a linear scan of its siblings.
        var mergeTo = firstParagraph;
        foreach (var curParagraphsGroup in middleParagraphs)
        {
            // merge first paragraphs
            OfficeMarkup.Modify.JoinParagraphs(mergeTo, curParagraphsGroup[0]);

            // add middle and last paragraphs to the original document
            for (var i = 1; i < curParagraphsGroup.Count; i++)
            {
                XmlNodes.InsertAfter(curParagraphsGroup[i], mergeTo);
                mergeTo = curParagraphsGroup[i];
            }
        }

        // merge last paragraph
        OfficeMarkup.Modify.JoinParagraphs(mergeTo, lastParagraph);

        // remove the old last paragraph (was merged into the new one)
        XmlNodes.Remove(lastParagraph);
    }

    /// <summary>
    /// Insert the runs of the repeated paragraphs where the loop was. The result is the same as when joining them one
    /// by one: only runs are joined, also of what comes after the loop.
    /// </summary>
    private static void MergeIntoParagraph(List<List<OpenXmlElement>> repeatedParagraphs, Run beforeOpenTag, Paragraph paragraph)
    {
        OpenXmlElement last = beforeOpenTag;
        foreach (var group in repeatedParagraphs)
        {
            foreach (var run in group[0].ChildElements.OfType<Run>().ToList())
            {
                XmlNodes.InsertAfter(run, last);
                last = run;
            }
        }

        // what is left out stays in a paragraph, for the tags in it
        Paragraph? leftOut = null;
        for (var child = last.NextSibling(); child != null;)
        {
            var next = child.NextSibling();
            if (child is not Run)
                XmlNodes.AppendChild(leftOut ??= OfficeMarkup.Modify.CloneWithoutContent(paragraph), child);
            child = next;
        }

        OfficeMarkup.Modify.RemoveEmptyRun(beforeOpenTag);
    }
}
