using System.IO.Packaging;
using System.Security.Cryptography;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using Easy.Template.XCS.Compilation;
using Easy.Template.XCS.Errors;
using Easy.Template.XCS.Office;
using Easy.Template.XCS.Xml;
using Drawing = DocumentFormat.OpenXml.Wordprocessing.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace Easy.Template.XCS.Plugins.Image;

public class ImagePlugin : TemplatePlugin
{
    public override string ContentType => ImageContent.ContentTypeName;

    private sealed class ImagePluginContext
    {
        /// <summary>
        /// Last drawing object ID for each OOXML part.
        /// Key is the OOXML part uri.
        /// </summary>
        public Dictionary<string, int> LastDrawingObjectId { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// Image parts already stored in the package, by content hash.
        /// </summary>
        public Dictionary<string, ImagePart>? MediaFilesByHash { get; set; }

        /// <summary>
        /// The relationships of each OOXML part that images were added to.
        /// </summary>
        public Dictionary<OpenXmlPart, PartRelationships> Relationships { get; } = new();
    }

    /// <summary>
    /// Finds the relationships of a part without going through all of them for every image.
    /// </summary>
    private sealed class PartRelationships
    {
        private readonly OpenXmlPart part;
        private readonly HashSet<string> ids = new(StringComparer.Ordinal);
        private readonly Dictionary<ImagePart, string> images = new();

        public PartRelationships(OpenXmlPart part)
        {
            this.part = part;
        }

        public string? FindImage(ImagePart imagePart)
        {
            // the relationship may have been removed by others
            if (images.TryGetValue(imagePart, out var id) && part.TryGetPartById(id, out var existing) && ReferenceEquals(existing, imagePart))
                return id;

            foreach (var pair in part.Parts)
            {
                if (ReferenceEquals(pair.OpenXmlPart, imagePart))
                    return images[imagePart] = pair.RelationshipId;
            }
            return null;
        }

        public void AddImage(ImagePart imagePart, string id)
        {
            images[imagePart] = id;
            ids.Add(id);
        }

        public string GenerateId()
        {
            // links, other plugins and extensions add relationships too
            if (ids.Count != part.Parts.Count() + part.ExternalRelationships.Count() + part.HyperlinkRelationships.Count() + part.DataPartReferenceRelationships.Count())
                ReadIds();

            var i = ids.Count + 1;
            while (ids.Contains("rId" + i))
                i++;
            return "rId" + i;
        }

        private void ReadIds()
        {
            ids.Clear();
            foreach (var pair in part.Parts)
                ids.Add(pair.RelationshipId);
            foreach (var rel in part.ExternalRelationships)
                ids.Add(rel.Id);
            foreach (var rel in part.HyperlinkRelationships)
                ids.Add(rel.Id);
            foreach (var rel in part.DataPartReferenceRelationships)
                ids.Add(rel.Id);
        }
    }

    public override Task SimpleTagReplacementsAsync(Tag tag, ScopeData data, TemplateContext context)
    {
        var content = data.GetScopeData<ImageContent>();
        if (content?.Source is null || content.Source.Length == 0)
        {
            OfficeMarkup.Modify.RemoveTag(tag);
            return Task.CompletedTask;
        }

        if (string.IsNullOrEmpty(content.Format))
            throw new TemplateDataException($"Image format is required for image tag \"{tag.RawText}\".");

        // validate the format
        MimeTypeHelper.GetOfficeRelType(content.Format);

        // add the image file into the package
        var imagePart = GetOrAddImagePart(context, content);
        var relId = GetOrAddRelationship(context, imagePart);

        // generate a unique image ID
        var imageId = GetNextImageId(context);

        switch (tag)
        {
            // for text tags, create xml markup from scratch
            case TextNodeTag textNodeTag:
                {
                    var imageXml = CreateImage.Create(imageId, relId, content);
                    XmlNodes.InsertAfter(imageXml, textNodeTag.XmlTextNode);
                    break;
                }

            // for attribute tags, modify the existing markup
            case AttributeTag attributeTag:
                {
                    var drawingNode = XmlNodes.FindParent<Drawing>(attributeTag.XmlNode)
                        ?? throw new TemplateSyntaxException($"Cannot find placeholder image for tag \"{tag.RawText}\".");
                    UpdateImage.Update(tag, drawingNode, imageId, relId, content);
                    break;
                }
        }

        OfficeMarkup.Modify.RemoveTag(tag);
        return Task.CompletedTask;
    }

    private ImagePluginContext GetPluginContext(TemplateContext context)
    {
        if (!context.PluginContext.TryGetValue(ContentType, out var pluginContext))
        {
            pluginContext = new ImagePluginContext();
            context.PluginContext[ContentType] = pluginContext;
        }
        return (ImagePluginContext)pluginContext;
    }

    /// <summary>
    /// Store the image in the package. Identical images are stored only once.
    /// </summary>
    private ImagePart GetOrAddImagePart(TemplateContext context, ImageContent content)
    {
        var pluginContext = GetPluginContext(context);

        // index existing media files on first use
        if (pluginContext.MediaFilesByHash is null)
        {
            pluginContext.MediaFilesByHash = new Dictionary<string, ImagePart>(StringComparer.Ordinal);
            foreach (var existingPart in context.Docx.GetAllParts().OfType<ImagePart>())
            {
                using var stream = existingPart.GetStream(FileMode.Open, FileAccess.Read);
                var existingHash = Convert.ToHexString(SHA256.HashData(stream));
                pluginContext.MediaFilesByHash.TryAdd(existingHash, existingPart);
            }
        }

        var hash = Convert.ToHexString(SHA256.HashData(content.Source!));
        if (pluginContext.MediaFilesByHash.TryGetValue(hash, out var imagePart))
            return imagePart;

        var relationships = GetRelationships(context);
        var relId = relationships.GenerateId();
        imagePart = AddImagePart(context, content.Format!, relId);
        relationships.AddImage(imagePart, relId);
        using (var stream = new MemoryStream(content.Source!, writable: false))
        {
            imagePart.FeedData(stream);
        }

        pluginContext.MediaFilesByHash[hash] = imagePart;
        return imagePart;
    }

    private static ImagePart AddImagePart(TemplateContext context, string format, string relId)
    {
        var docx = context.Docx;
        var compression = docx.CompressionOption;
        try
        {
            // These formats are compressed already. Trying again takes most of the time a photo needs and saves nothing.
            if (format is MimeType.Png or MimeType.Jpeg or MimeType.Gif)
                docx.CompressionOption = CompressionOption.NotCompressed;
            return context.CurrentPart.AddNewPart<ImagePart>(format, relId);
        }
        finally
        {
            docx.CompressionOption = compression;
        }
    }

    private string GetOrAddRelationship(TemplateContext context, ImagePart imagePart)
    {
        var relationships = GetRelationships(context);
        var relId = relationships.FindImage(imagePart);
        if (relId is null)
        {
            relId = relationships.GenerateId();
            context.CurrentPart.AddPart(imagePart, relId);
            relationships.AddImage(imagePart, relId);
        }
        return relId;
    }

    private PartRelationships GetRelationships(TemplateContext context)
    {
        var relationships = GetPluginContext(context).Relationships;
        if (!relationships.TryGetValue(context.CurrentPart, out var partRelationships))
        {
            partRelationships = new PartRelationships(context.CurrentPart);
            relationships[context.CurrentPart] = partRelationships;
        }
        return partRelationships;
    }

    private int GetNextImageId(TemplateContext context)
    {
        var pluginContext = GetPluginContext(context);
        var lastIdMap = pluginContext.LastDrawingObjectId;
        var lastIdKey = context.CurrentPart.Uri.OriginalString;

        // get next image ID if already initialized
        if (lastIdMap.TryGetValue(lastIdKey, out var lastId))
        {
            lastIdMap[lastIdKey] = lastId + 1;
            return lastId + 1;
        }

        // init next image ID - start counting from the current max
        var partRoot = context.CurrentPart.RootElement;
        var maxId = 0;
        if (partRoot != null)
        {
            foreach (var docPr in partRoot.Descendants<DW.DocProperties>())
            {
                if (docPr.Id?.HasValue == true && docPr.Id.Value > maxId)
                    maxId = (int)docPr.Id.Value;
            }
        }

        lastIdMap[lastIdKey] = maxId + 1;
        return maxId + 1;
    }
}
