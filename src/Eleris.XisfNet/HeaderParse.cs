using System.Xml.Linq;
using Eleris.XisfNet.Blocks;

namespace Eleris.XisfNet;

/// <summary>
/// What the parse of one header carries from element to element: where the bytes are, the limits and the budget, and what the parse
/// collects (the attached blocks, the values and the elements whose data wait for their blocks). One for each header, passed down the
/// reader, <see cref="PropertyCodec"/>, <see cref="TableCodec"/> and <see cref="OptionalElements"/> in place of their parts.
/// </summary>
internal sealed class HeaderParse(ByteSource? source, BlockResources? resources, XisfReadOptions options, ReadBudget budget)
{
    public ByteSource? Source => source;
    public XisfReadOptions Options => options;
    public ReadBudget Budget => budget;

    /// <summary>The attached blocks found, to check that none starts in the header or overlaps another.</summary>
    public List<StoredBlock> Attachments { get; } = [];

    /// <summary>The properties and the cells of tables whose value waits for its block, in the order they were found.</summary>
    public List<PropertyCodec.Pending> Pending { get; } = [];

    /// <summary>The optional elements of images whose data waits for their blocks.</summary>
    public List<OptionalElements.PendingBlock> Blocks { get; } = [];

    /// <summary>
    /// Reads the data block attributes of an element. Only the values of properties and the cells of tables may be in another file of a
    /// distributed unit, so only they are given the resources (<paramref name="mayBeExternal"/>); the other blocks, read with the header or kept
    /// as they are, are not.
    /// </summary>
    public StoredBlock? ParseBlock(XElement element, string context, bool mayBeExternal = false) =>
        StoredBlock.Parse(element, context, source, options, budget, mayBeExternal ? resources : null);

    /// <summary>Notes a block that is attached to the file, to be checked once the header is parsed.</summary>
    public void AddIfAttached(StoredBlock? block)
    {
        if (block?.Info.Location == XisfBlockLocation.Attachment) Attachments.Add(block);
    }
}
