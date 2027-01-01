using Easy.Template.XCS.Xml;
using Xunit;

namespace Easy.Template.XCS.Test.Unit.Office;

public class XmlNodesTests
{
    // few nodes are removed one by one, and more of them in another way
    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(0, 30, 2)]
    [InlineData(3, 3, 3)]
    [InlineData(3, 30, 3)]
    [InlineData(3, 30, 0)]
    [InlineData(30, 2, 0)]
    public void RemoveSiblingsKeepsTheOthersInOrder(int before, int between, int after)
    {
        var paragraphs = Enumerable.Range(0, before + between + after + 2).Select(_ => new Paragraph()).ToList();
        var body = new Body(paragraphs);
        var from = paragraphs[before];
        var to = paragraphs[before + between + 1];

        var removed = XmlNodes.RemoveSiblings(from, to);

        Assert.Equal(paragraphs.Skip(before + 1).Take(between), removed);
        Assert.All(removed, node => Assert.Null(node.Parent));
        Assert.Equal(paragraphs.Take(before + 1).Concat(paragraphs.Skip(before + between + 1)), body.ChildElements);
    }

    [Fact]
    public void RemoveSiblingsOfTheSameNodeDoesNothing()
    {
        var body = new Body(new Paragraph(), new Paragraph());

        Assert.Empty(XmlNodes.RemoveSiblings(body.FirstChild!, body.FirstChild!));
        Assert.Equal(2, body.ChildElements.Count);
    }
}
