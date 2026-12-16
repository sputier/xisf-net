using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Eleris.XisfNet.Blocks;

namespace Eleris.XisfNet;

/// <summary>
/// An image of an XISF file: its geometry (any number of dimensions, and channels), the format and order of its samples, its color
/// space, and the FITS keywords and properties attached to it. The pixels of an image read with <see cref="XisfFile.Open(string, XisfReadOptions?, CancellationToken)"/>
/// stay in the file until they are asked for; those of an image read with <c>Read</c> or created with <c>Create</c> are in memory.
/// </summary>
public sealed partial class XisfImage
{
    private readonly int[] _dimensions;
    private readonly IReadOnlyList<int> _readOnlyDimensions;
    private XisfColorSpace _colorSpace;
    private XisfPixelStorage _pixelStorage;
    private XisfImageOrientation _orientation;
    private XisfCompression? _compression;
    private string? _id;
    private string? _uuid;
    private string? _imageType;
    private double _offset;

    // The pixels: either in memory, in the machine's byte order, or in a block of a file. _dataLayout is the order of either.
    private byte[]? _memory;
    private StoredBlock? _stored;
    private XisfPixelStorage _dataLayout;

    private XisfImage(int[] dimensions, int channelCount, XisfSampleFormat format)
    {
        _dimensions = dimensions;
        _readOnlyDimensions = Array.AsReadOnly(dimensions);
        ChannelCount = channelCount;
        SampleFormat = format;
    }

    /// <summary>Creates a two-dimensional image from samples in planar order (all the samples of channel 0, then of channel 1...).</summary>
    /// <typeparam name="T">The .NET type of a sample format: <see cref="byte"/>, <see cref="ushort"/>, <see cref="uint"/>, <see cref="ulong"/>,
    /// <see cref="float"/>, <see cref="double"/>, <see cref="XisfComplex32"/> or <see cref="System.Numerics.Complex"/>.</typeparam>
    /// <param name="samples">The samples, row by row (the first dimension varies fastest), copied into the image.</param>
    /// <param name="width">The number of columns.</param>
    /// <param name="height">The number of rows.</param>
    /// <param name="channelCount">The number of channels, 1 by default. With 3 or more, set <see cref="ColorSpace"/> to RGB for a color image.</param>
    public static XisfImage Create<T>(ReadOnlySpan<T> samples, int width, int height, int channelCount = 1) where T : unmanaged =>
        Create(samples, [width, height], channelCount, XisfPixelStorage.Planar);

    /// <summary>Creates an image of any number of dimensions from samples in a given order.</summary>
    /// <typeparam name="T">The .NET type of a sample format (see <see cref="Create{T}(ReadOnlySpan{T}, int, int, int)"/>).</typeparam>
    /// <param name="samples">The samples, the first dimension varying fastest, copied into the image.</param>
    /// <param name="dimensions">The size of each dimension (width, height, depth...), at least one, each at least 1.</param>
    /// <param name="channelCount">The number of channels, at least 1.</param>
    /// <param name="layout">The order of <paramref name="samples"/>. It also becomes the <see cref="PixelStorage"/> of the image.</param>
    /// <exception cref="ArgumentException">The geometry is not valid, its number of samples is not the length of <paramref name="samples"/>,
    /// or <typeparamref name="T"/> is not the type of a sample format.</exception>
    public static XisfImage Create<T>(ReadOnlySpan<T> samples, IReadOnlyList<int> dimensions, int channelCount, XisfPixelStorage layout = XisfPixelStorage.Planar)
        where T : unmanaged
    {
        var format = FormatOf<T>();
        ArgumentNullException.ThrowIfNull(dimensions);
        if (!Enum.IsDefined(layout)) throw new ArgumentOutOfRangeException(nameof(layout));
        int[] dims = [.. dimensions];
        long count = CheckGeometry(dims, channelCount);
        if (count != samples.Length)
            throw new ArgumentException($"The geometry holds {count} samples, but {samples.Length} were given.", nameof(samples));
        var image = new XisfImage(dims, channelCount, format)
        {
            _pixelStorage = layout,
            _dataLayout = layout,
            _memory = MemoryMarshal.AsBytes(samples).ToArray(),
        };
        if (SampleFormats.IsReal(format)) image.Bounds = new XisfBounds(0, 1);
        return image;
    }

    /// <summary>An image read from a file, before its children are added.</summary>
    internal static XisfImage FromFile(int[] dimensions, int channelCount, XisfSampleFormat format, XisfPixelStorage storage, StoredBlock block)
    {
        return new XisfImage(dimensions, channelCount, format)
        {
            _pixelStorage = storage,
            _dataLayout = storage,
            _stored = block,
            DataBlock = block.Info,
        };
    }

    private static long CheckGeometry(int[] dimensions, int channelCount)
    {
        if (dimensions.Length == 0) throw new ArgumentException("An image has at least one dimension.", nameof(dimensions));
        if (channelCount < 1) throw new ArgumentOutOfRangeException(nameof(channelCount), "An image has at least one channel.");
        long count = channelCount;
        foreach (int d in dimensions)
        {
            if (d < 1) throw new ArgumentException($"Every dimension is at least 1; {d} is not.", nameof(dimensions));
            count = count * d;
            if (count > Array.MaxLength) throw new ArgumentException("The image has more samples than an array can hold.", nameof(dimensions));
        }
        return count;
    }

    private static XisfSampleFormat FormatOf<T>() where T : unmanaged =>
        SampleFormats.FromClr(typeof(T))
        ?? throw new ArgumentException($"{typeof(T).Name} is not the type of an XISF sample format: use byte, ushort, uint, ulong, float, double, XisfComplex32 or Complex.");

    /// <summary>The size of each dimension: width, height, then the others. An image has at least one.</summary>
    public IReadOnlyList<int> Dimensions => _readOnlyDimensions;

    /// <summary>The first dimension: the number of columns.</summary>
    public int Width => _dimensions[0];

    /// <summary>The second dimension, the number of rows; 1 for an image of one dimension.</summary>
    public int Height => _dimensions.Length > 1 ? _dimensions[1] : 1;

    /// <summary>The number of channels.</summary>
    public int ChannelCount { get; }

    /// <summary>The number of pixels of one channel: the product of the dimensions.</summary>
    public long PixelCount
    {
        get
        {
            long n = 1;
            foreach (int d in _dimensions) n *= d;
            return n;
        }
    }

    /// <summary>The number of samples: <see cref="PixelCount"/> times <see cref="ChannelCount"/>.</summary>
    public long SampleCount => PixelCount * ChannelCount;

    /// <summary>The type of the samples. It changes only with <see cref="SetPixels{T}(ReadOnlySpan{T}, XisfPixelStorage)"/>.</summary>
    public XisfSampleFormat SampleFormat { get; private set; }

    /// <summary>
    /// The order of the samples in the file: <see cref="XisfPixelStorage.Planar"/> (the default of XISF) or
    /// <see cref="XisfPixelStorage.Normal"/>. Changing it changes how the image is written; the samples are reordered when it is saved.
    /// Reading pixels gives the order you ask for, whatever this is.
    /// </summary>
    public XisfPixelStorage PixelStorage
    {
        get => _pixelStorage;
        set => _pixelStorage = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>The color space. RGB and CIE L*a*b* need at least 3 channels; channels beyond the nominal ones are alpha channels.</summary>
    /// <exception cref="ArgumentException">The image has fewer channels than the color space needs.</exception>
    public XisfColorSpace ColorSpace
    {
        get => _colorSpace;
        set
        {
            if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (ChannelCount < SampleFormats.NominalChannels(value))
                throw new ArgumentException($"The color space {value} needs at least {SampleFormats.NominalChannels(value)} channels; the image has {ChannelCount}.", nameof(value));
            _colorSpace = value;
        }
    }

    /// <summary>The range of the sample values. XISF requires it for floating point images; <c>Create</c> sets 0 to 1 for them.</summary>
    public XisfBounds? Bounds { get; set; }

    /// <summary>
    /// The type of the image, such as <c>Light</c>, <c>MasterDark</c> or <c>RejectionMapLow</c>, or null. It must be one of the values of
    /// XISF 1.0 (section 11.5.2): Bias, Dark, Flat, Light, MasterBias, MasterDark, MasterFlat, MasterLight, DefectMap, RejectionMapHigh,
    /// RejectionMapLow, BinaryRejectionMapHigh, BinaryRejectionMapLow, SlopeMap, WeightMap. An image read from a file keeps the value it
    /// was written with, even another one; a save refuses that value until it is corrected.
    /// </summary>
    /// <exception cref="ArgumentException">The value set is not one of XISF 1.0.</exception>
    public string? ImageType
    {
        get => _imageType;
        set => _imageType = value is null || IsValidImageType(value)
            ? value
            : throw new ArgumentException($"The image type '{Quoted(value)}' is not one of XISF 1.0 (section 11.5.2): {string.Join(", ", ImageTypes)}.", nameof(value));
    }

    /// <summary>
    /// An offset (pedestal) added to the sample values, 0 by default: a finite number of at least 0 (section 11.5.2). An image read from a
    /// file keeps the value it was written with, even another one; a save refuses that value until it is corrected.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative, infinite or NaN.</exception>
    public double Offset
    {
        get => _offset;
        set => _offset = IsValidOffset(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "The offset of an image must be a finite number of at least 0 (section 11.5.2).");
    }

    /// <summary>The orientation in which the image is meant to be shown.</summary>
    public XisfImageOrientation Orientation
    {
        get => _orientation;
        set => _orientation = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>
    /// The identifier of the image in the file (the <c>id</c> attribute), or null. XISF requires <c>[_a-zA-Z][_a-zA-Z0-9]*</c> (section
    /// 11.5.2), unique among the images of the unit (a save checks it). An image read with another id keeps it, but cannot be saved before
    /// it is corrected.
    /// </summary>
    /// <exception cref="ArgumentException">The value set does not follow the rule of XISF.</exception>
    public string? Id
    {
        get => _id;
        set => _id = value is null || IsValidId(value)
            ? value
            : throw new ArgumentException($"The image id '{Quoted(value)}' is not valid: XISF requires [_a-zA-Z][_a-zA-Z0-9]* (section 11.5.2).", nameof(value));
    }

    /// <summary>Whether an image id follows the rule of XISF (section 11.5.2): <c>[_a-zA-Z][_a-zA-Z0-9]*</c>.</summary>
    internal static bool IsValidId(string id) => IdPattern().IsMatch(id);

    [GeneratedRegex(@"^[_a-zA-Z][_a-zA-Z0-9]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    /// <summary>
    /// The UUID of the image (the <c>uuid</c> attribute), or null: a version 4 UUID (random, RFC 9562) in its canonical text form, such as
    /// <c>Guid.NewGuid().ToString()</c> gives (section 11.5.2: "Version 4 UUIDs must be used"). It is written in lowercase. An image read
    /// from a file keeps the text it was written with, even of another form or version; a save refuses that text until it is corrected.
    /// </summary>
    /// <exception cref="ArgumentException">The value set is not a version 4 UUID in its canonical text form.</exception>
    public string? Uuid
    {
        get => _uuid;
        set => _uuid = value is null || IsValidUuid(value)
            ? value
            : throw new ArgumentException($"The image uuid '{Quoted(value)}' is not a version 4 UUID in its canonical text form (section 11.5.2).", nameof(value));
    }

    /// <summary>The values of the <c>imageType</c> attribute (section 11.5.2).</summary>
    internal static readonly IReadOnlySet<string> ImageTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "Bias", "Dark", "Flat", "Light", "MasterBias", "MasterDark", "MasterFlat", "MasterLight", "DefectMap",
        "RejectionMapHigh", "RejectionMapLow", "BinaryRejectionMapHigh", "BinaryRejectionMapLow", "SlopeMap", "WeightMap",
    };

    internal static bool IsValidImageType(string type) => ImageTypes.Contains(type);

    /// <summary>
    /// Whether a text is a version 4 UUID in its canonical form (8-4-4-4-12 hexadecimal digits, any case): its version digit is 4 and its
    /// variant is the one of RFC 9562 (8, 9, a or b), as section 11.5.2 requires.
    /// </summary>
    internal static bool IsValidUuid(string uuid) =>
        Guid.TryParseExact(uuid, "D", out _) && uuid[14] == '4' && uuid[19] is '8' or '9' or 'a' or 'b' or 'A' or 'B';

    internal static bool IsValidOffset(double offset) => offset >= 0 && double.IsFinite(offset);

    /// <summary>A value quoted in a message: shortened, and escaped as the messages of <see cref="XisfException"/>.</summary>
    private static string Quoted(string value) => XisfException.Bounded(XisfText.Shorten(value));

    /// <summary>Sets the attributes read from a file, as they were written: a save checks them (see <see cref="XisfWriter"/>).</summary>
    internal void SetAttributesUnchecked(string? id, string? imageType, string? uuid, double offset)
    {
        _id = id;
        _imageType = imageType;
        _uuid = uuid;
        _offset = offset;
    }

    /// <summary>The FITS keywords of the image, in order. Adding or setting a null keyword throws an <see cref="ArgumentNullException"/>.</summary>
    public IList<XisfFitsKeyword> FitsKeywords { get; } = new NonNullList<XisfFitsKeyword>();

    /// <summary>The properties of the image.</summary>
    public XisfPropertyCollection Properties { get; } = new();

    /// <summary>The color filter array of a raw image (a <c>ColorFilterArray</c> element), or null.</summary>
    public XisfColorFilterArray? ColorFilterArray { get; set; }

    /// <summary>The spatial resolution of the image (a <c>Resolution</c> element), or null.</summary>
    public XisfResolution? Resolution { get; set; }

    /// <summary>How the image is meant to be displayed (a <c>DisplayFunction</c> element), or null.</summary>
    public XisfDisplayFunction? DisplayFunction { get; set; }

    /// <summary>The RGB working space of the image (an <c>RGBWorkingSpace</c> element), or null.</summary>
    public XisfRgbWorkingSpace? RgbWorkingSpace { get; set; }

    /// <summary>The ICC color profile of the image (an <c>ICCProfile</c> element), or null. It is read into memory with the header.</summary>
    public XisfIccProfile? IccProfile { get; set; }

    /// <summary>A small version of the image (a <c>Thumbnail</c> element), or null. It is read into memory with the header.</summary>
    public XisfThumbnail? Thumbnail { get; set; }

    /// <summary>
    /// The child elements of the image that this version of the library does not interpret. They are written back as they were, with their
    /// data blocks. This includes an optional element (<c>ColorFilterArray</c>, <c>Resolution</c>, <c>ICCProfile</c>, <c>Thumbnail</c>,
    /// <c>DisplayFunction</c>, <c>RGBWorkingSpace</c>) that has an attribute or a child element that XISF 1.0 does not define, or whose data
    /// is in another file; the matching property is then null. Adding or setting a null element throws an
    /// <see cref="ArgumentNullException"/>.
    /// </summary>
    public IList<XElement> UnknownElements { get; } = new NonNullList<XElement>();

    /// <summary>
    /// How the pixels of this image are compressed when it is written, instead of <see cref="XisfWriteOptions.Compression"/>; null
    /// (the default) to follow the options of the file, <see cref="XisfCompression.None"/> to store this image uncompressed. This is a
    /// choice for writing: it is not read from a file. <see cref="XisfDataBlock.Compression"/> of <see cref="DataBlock"/> says how the pixels
    /// were stored, with this type: <c>image.Compression = image.DataBlock?.Compression</c> writes them the same way. For a codec that
    /// XISF 1.0 does not define, that is null: leave this property null to copy such a block as it was stored.
    /// </summary>
    public XisfCompression? Compression
    {
        get => _compression;
        set
        {
            XisfCompression.Validate(value, nameof(value));
            _compression = value;
        }
    }

    /// <summary>How the pixels were stored in the file the image was read from; null for an image created in memory.</summary>
    public XisfDataBlock? DataBlock { get; private set; }

    /// <summary>The attributes of the element that this version of the library does not interpret, written back as they were.</summary>
    internal List<XAttribute> UnknownAttributes { get; } = [];

    /// <summary>The data blocks of the unknown elements, by element.</summary>
    internal Dictionary<XElement, StoredBlock> UnknownBlocks { get; } = new(ReferenceEqualityComparer.Instance);

    internal void SetColorSpaceUnchecked(XisfColorSpace space) => _colorSpace = space;

    /// <summary>
    /// Replaces the samples, keeping the geometry. The sample format becomes the one of <typeparamref name="T"/>; the
    /// <see cref="PixelStorage"/> becomes <paramref name="layout"/>.
    /// </summary>
    /// <typeparam name="T">The type of the samples, which gives the sample format (see <see cref="XisfSampleFormat"/>).</typeparam>
    /// <param name="samples">The samples, <see cref="SampleCount"/> of them, copied into the image.</param>
    /// <param name="layout">The order of <paramref name="samples"/>.</param>
    public void SetPixels<T>(ReadOnlySpan<T> samples, XisfPixelStorage layout = XisfPixelStorage.Planar) where T : unmanaged
    {
        var format = FormatOf<T>();
        if (!Enum.IsDefined(layout)) throw new ArgumentOutOfRangeException(nameof(layout));
        if (samples.Length != SampleCount)
            throw new ArgumentException($"The image has {SampleCount} samples, but {samples.Length} were given.", nameof(samples));
        _memory = MemoryMarshal.AsBytes(samples).ToArray();
        _stored = null;
        DataBlock = null;
        _dataLayout = layout;
        _pixelStorage = layout;
        SampleFormat = format;
    }

    /// <summary>Reads all the samples.</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/> (see <see cref="XisfSampleFormat"/>).</typeparam>
    /// <param name="layout">The order of the returned samples: planar (the default) or normal, whatever the order in the file.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format, or the samples of the image do not fit in an array (read it by rows).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layout"/> is not a defined value.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public T[] ReadPixels<T>(XisfPixelStorage layout = XisfPixelStorage.Planar, CancellationToken cancellationToken = default) where T : unmanaged
    {
        CheckType<T>();
        _stored?.Preflight(cancellationToken);
        var result = new T[ArrayLength(SampleCount)];
        Fill(result.AsSpan(), layout, -1, cancellationToken);
        return result;
    }

    /// <summary>Reads all the samples, with asynchronous I/O (see <see cref="ReadPixels{T}"/>).</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="layout">The order of the returned samples.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format, or the samples of the image do not fit in an array (read it by rows).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layout"/> is not a defined value.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<T[]> ReadPixelsAsync<T>(XisfPixelStorage layout = XisfPixelStorage.Planar, CancellationToken cancellationToken = default)
        where T : unmanaged
    {
        CheckType<T>();
        if (_stored is not null) await _stored.PreflightAsync(cancellationToken).ConfigureAwait(false);
        var result = new T[ArrayLength(SampleCount)];
        await FillAsync<T>(result, layout, -1, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Reads all the samples into a span of at least <see cref="SampleCount"/> items (see <see cref="ReadPixels{T}"/>).</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="destination">Receives the samples in its first <see cref="SampleCount"/> items.</param>
    /// <param name="layout">The order of the samples.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layout"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> holds fewer than <see cref="SampleCount"/> items.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public void CopyPixels<T>(Span<T> destination, XisfPixelStorage layout = XisfPixelStorage.Planar, CancellationToken cancellationToken = default)
        where T : unmanaged
    {
        CheckType<T>();
        if (destination.Length < SampleCount)
            throw new ArgumentException($"The destination holds {destination.Length} samples; the image has {SampleCount}.", nameof(destination));
        Fill(destination[..ArrayLength(SampleCount)], layout, -1, cancellationToken);
    }

    /// <summary>
    /// Reads the samples of one channel. In a planar image attached to a file, only the bytes of that channel are read, unless the block
    /// has a checksum to verify.
    /// </summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="channel">The zero-based index of the channel.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format, or the samples of a channel do not fit in an array (read it by rows).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a channel of the image.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public T[] ReadChannel<T>(int channel, CancellationToken cancellationToken = default) where T : unmanaged
    {
        CheckType<T>();
        CheckChannel(channel);
        _stored?.Preflight(cancellationToken);
        var result = new T[ArrayLength(PixelCount)];
        Fill(result.AsSpan(), XisfPixelStorage.Planar, channel, cancellationToken);
        return result;
    }

    /// <summary>Reads the samples of one channel, with asynchronous I/O (see <see cref="ReadChannel{T}"/>).</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="channel">The zero-based index of the channel.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format, or the samples of a channel do not fit in an array (read it by rows).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a channel of the image.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<T[]> ReadChannelAsync<T>(int channel, CancellationToken cancellationToken = default) where T : unmanaged
    {
        CheckType<T>();
        CheckChannel(channel);
        if (_stored is not null) await _stored.PreflightAsync(cancellationToken).ConfigureAwait(false);
        var result = new T[ArrayLength(PixelCount)];
        await FillAsync<T>(result, XisfPixelStorage.Planar, channel, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>Reads the samples of one channel into a span of at least <see cref="PixelCount"/> items (see <see cref="ReadChannel{T}"/>).</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="channel">The zero-based index of the channel.</param>
    /// <param name="destination">Receives the samples in its first <see cref="PixelCount"/> items.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a channel of the image.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> holds fewer than <see cref="PixelCount"/> items.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public void CopyChannel<T>(int channel, Span<T> destination, CancellationToken cancellationToken = default) where T : unmanaged
    {
        CheckType<T>();
        CheckChannel(channel);
        if (destination.Length < PixelCount)
            throw new ArgumentException($"The destination holds {destination.Length} samples; a channel has {PixelCount}.", nameof(destination));
        Fill(destination[..ArrayLength(PixelCount)], XisfPixelStorage.Planar, channel, cancellationToken);
    }

    /// <summary>The asynchronous version of <see cref="CopyPixels{T}"/>.</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="destination">Receives the samples in its first <see cref="SampleCount"/> items.</param>
    /// <param name="layout">The order of the samples.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="layout"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> holds fewer than <see cref="SampleCount"/> items.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task CopyPixelsAsync<T>(Memory<T> destination, XisfPixelStorage layout = XisfPixelStorage.Planar, CancellationToken cancellationToken = default)
        where T : unmanaged
    {
        CheckType<T>();
        if (destination.Length < SampleCount)
            throw new ArgumentException($"The destination holds {destination.Length} samples; the image has {SampleCount}.", nameof(destination));
        return FillAsync(destination[..ArrayLength(SampleCount)], layout, -1, cancellationToken);
    }

    /// <summary>The asynchronous version of <see cref="CopyChannel{T}"/>.</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="channel">The zero-based index of the channel.</param>
    /// <param name="destination">Receives the samples in its first <see cref="PixelCount"/> items.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a channel of the image.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> holds fewer than <see cref="PixelCount"/> items.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public Task CopyChannelAsync<T>(int channel, Memory<T> destination, CancellationToken cancellationToken = default) where T : unmanaged
    {
        CheckType<T>();
        CheckChannel(channel);
        if (destination.Length < PixelCount)
            throw new ArgumentException($"The destination holds {destination.Length} samples; a channel has {PixelCount}.", nameof(destination));
        return FillAsync(destination[..ArrayLength(PixelCount)], XisfPixelStorage.Planar, channel, cancellationToken);
    }

    // ---- Rows ----

    /// <summary>
    /// The number of rows of a channel: <see cref="PixelCount"/> divided by <see cref="Width"/>. A row is a run of <see cref="Width"/>
    /// samples; for an image of more than two dimensions, the rows of every plane follow each other.
    /// </summary>
    public long RowCount => PixelCount / Width;

    /// <summary>
    /// Reads rows of one channel: the way to read an image whose channel is too large for an array (more than 2 147 483 591 samples), or
    /// to read a large image band by band. From a file opened with <see cref="XisfFile.Open(string, XisfReadOptions?, CancellationToken)"/>, only the bytes
    /// of the rows are read when the block is attached and not compressed; a compressed block is decoded one unit at a time, within
    /// <see cref="XisfReadOptions.MaxBlockSize"/>: a sub-block when it has several and is not byte-shuffled, else the whole block. The file keeps
    /// the last decoded unit once it is asked for twice in a row, so that reading band by band decodes each unit a bounded number of times. A block that has a checksum is read through once, in chunks, the first time, so that the
    /// checksum is verified; the rows that follow are read directly.
    /// </summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="channel">The zero-based index of the channel.</param>
    /// <param name="firstRow">The zero-based index of the first row, from 0 to <see cref="RowCount"/>.</param>
    /// <param name="rowCount">The number of rows.</param>
    /// <param name="destination">Receives the samples, <paramref name="rowCount"/> times <see cref="Width"/> of them, in its first items.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a channel of the image, the rows are not in the
    /// image, or they hold more samples than an array.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> holds fewer than <paramref name="rowCount"/> times <see cref="Width"/> items.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public void CopyRows<T>(int channel, long firstRow, int rowCount, Span<T> destination, CancellationToken cancellationToken = default)
        where T : unmanaged
    {
        var range = CheckRows<T>(channel, firstRow, rowCount, destination.Length);
        if (range.Count == 0) return;
        var destinationRange = destination[..(int)range.Count];
        if (_memory is not null)
        {
            PlaceRange(MemoryMarshal.Cast<byte, T>(_memory.AsSpan((int)range.StartByte, (int)range.ByteCount)), range.StartSample, destinationRange, range);
            return;
        }
        Stored.Resolve(cancellationToken);
        Stored.VerifyWhole(cancellationToken);
        bool swap = Endian.MustSwap(DataByteOrder);
        int componentSize = SampleFormats.ComponentSize(SampleFormat);
        using var cursor = Stored.OpenCursor(range.StartByte, range.ByteCount, cancellationToken, keepUnits: true);
        if (range.Layout == XisfPixelStorage.Planar)
        {
            // The rows of a plane follow each other in the block: they are read straight into the destination.
            ReadInto(cursor, destinationRange, swap, componentSize);
            return;
        }
        byte[] buffer = ArrayPool<byte>.Shared.Rent(StoredBlock.ChunkSize);
        try
        {
            long sample = range.StartSample;
            int n;
            while ((n = cursor.Read(buffer.AsSpan(0, StoredBlock.ChunkSize))) > 0)
            {
                if (swap) Endian.SwapInPlace(buffer.AsSpan(0, n), componentSize);
                PlaceRange(MemoryMarshal.Cast<byte, T>(buffer.AsSpan(0, n)), sample, destinationRange, range);
                sample += n / range.ItemSize;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reads rows of one channel into a new array (see <see cref="CopyRows{T}"/>).</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="channel">The zero-based index of the channel.</param>
    /// <param name="firstRow">The zero-based index of the first row.</param>
    /// <param name="rowCount">The number of rows; <paramref name="rowCount"/> times <see cref="Width"/> samples must fit in an array.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a channel of the image, the rows are not in the
    /// image, or they hold more samples than an array.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public T[] ReadRows<T>(int channel, long firstRow, int rowCount, CancellationToken cancellationToken = default) where T : unmanaged
    {
        var range = CheckRows<T>(channel, firstRow, rowCount, null);
        _stored?.Preflight(cancellationToken);
        var result = new T[range.Count];
        CopyRows<T>(channel, firstRow, rowCount, result, cancellationToken);
        return result;
    }

    /// <summary>The asynchronous version of <see cref="CopyRows{T}"/>.</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="channel">The zero-based index of the channel.</param>
    /// <param name="firstRow">The zero-based index of the first row.</param>
    /// <param name="rowCount">The number of rows.</param>
    /// <param name="destination">Receives the samples in its first <paramref name="rowCount"/> times <see cref="Width"/> items.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a channel of the image, the rows are not in the
    /// image, or they hold more samples than an array.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> holds fewer than <paramref name="rowCount"/> times <see cref="Width"/> items.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task CopyRowsAsync<T>(int channel, long firstRow, int rowCount, Memory<T> destination, CancellationToken cancellationToken = default)
        where T : unmanaged
    {
        var range = CheckRows<T>(channel, firstRow, rowCount, destination.Length);
        if (range.Count == 0) return;
        if (_memory is not null)
        {
            CopyRows(channel, firstRow, rowCount, destination.Span, cancellationToken);
            return;
        }
        await Stored.ResolveAsync(cancellationToken).ConfigureAwait(false);
        await Stored.VerifyWholeAsync(cancellationToken).ConfigureAwait(false);
        bool swap = Endian.MustSwap(DataByteOrder);
        int componentSize = SampleFormats.ComponentSize(SampleFormat);
        using var cursor = Stored.OpenCursor(range.StartByte, range.ByteCount, cancellationToken, keepUnits: true);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(StoredBlock.ChunkSize);
        try
        {
            long sample = range.StartSample;
            int n;
            while ((n = await cursor.ReadAsync(buffer.AsMemory(0, StoredBlock.ChunkSize)).ConfigureAwait(false)) > 0)
            {
                if (swap) Endian.SwapInPlace(buffer.AsSpan(0, n), componentSize);
                PlaceRange(MemoryMarshal.Cast<byte, T>(buffer.AsSpan(0, n)), sample, destination.Span[..(int)range.Count], range);
                sample += n / range.ItemSize;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Reads rows of one channel into a new array, with asynchronous I/O (see <see cref="CopyRows{T}"/>).</summary>
    /// <typeparam name="T">The .NET type of the <see cref="SampleFormat"/>.</typeparam>
    /// <param name="channel">The zero-based index of the channel.</param>
    /// <param name="firstRow">The zero-based index of the first row.</param>
    /// <param name="rowCount">The number of rows.</param>
    /// <param name="cancellationToken">Stops the read between two chunks of data.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not the type of the sample format.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="channel"/> is not a channel of the image, the rows are not in the
    /// image, or they hold more samples than an array.</exception>
    /// <exception cref="XisfException">The stored data cannot be read: it is damaged (<see cref="XisfChecksumException"/>,
    /// <see cref="XisfCompressionException"/>, which also reports a codec that this version does not implement), exceeds a limit of the
    /// reading options (<see cref="XisfLimitExceededException"/>), or is in a resource of a distributed unit that cannot be reached
    /// (<see cref="XisfExternalBlockException"/>).</exception>
    /// <exception cref="ObjectDisposedException">The file the image was opened from is disposed.</exception>
    /// <exception cref="IOException">The file the image was opened from cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<T[]> ReadRowsAsync<T>(int channel, long firstRow, int rowCount, CancellationToken cancellationToken = default) where T : unmanaged
    {
        var range = CheckRows<T>(channel, firstRow, rowCount, null);
        if (_stored is not null) await _stored.PreflightAsync(cancellationToken).ConfigureAwait(false);
        var result = new T[range.Count];
        await CopyRowsAsync<T>(channel, firstRow, rowCount, result, cancellationToken).ConfigureAwait(false);
        return result;
    }

    /// <summary>The samples of a range of rows of a channel, and where they are in the stored data.</summary>
    private readonly record struct RowRange(long Count, long StartSample, long StartByte, long ByteCount, int ItemSize, XisfPixelStorage Layout,
        long Pixels, int Channels, int Channel, long FirstPixel);

    private RowRange CheckRows<T>(int channel, long firstRow, int rowCount, int? destinationLength) where T : unmanaged
    {
        CheckType<T>();
        CheckChannel(channel);
        long rows = RowCount;
        if (firstRow < 0 || firstRow > rows) throw new ArgumentOutOfRangeException(nameof(firstRow), $"The image has {rows} rows; {firstRow} is not one of them.");
        if (rowCount < 0 || rowCount > rows - firstRow)
            throw new ArgumentOutOfRangeException(nameof(rowCount), $"{rowCount} rows from row {firstRow} go beyond the {rows} rows of the image.");
        long count = rowCount * (long)Width;
        if (count > Array.MaxLength)
            throw new ArgumentOutOfRangeException(nameof(rowCount), $"{rowCount} rows of {Width} samples do not fit in an array: ask for fewer rows.");
        if (destinationLength is { } length && length < count)
            throw new ArgumentException($"The destination holds {length} samples; {rowCount} rows of {Width} samples need {count}.", "destination");
        long first = firstRow * Width;
        int size = SampleFormats.Size(SampleFormat);
        bool planar = _dataLayout == XisfPixelStorage.Planar || ChannelCount == 1;
        long startSample = planar ? channel * PixelCount + first : first * ChannelCount;
        long samples = planar ? count : count * ChannelCount;
        return new RowRange(count, startSample, startSample * size, samples * size, size, planar ? XisfPixelStorage.Planar : XisfPixelStorage.Normal,
            PixelCount, ChannelCount, channel, first);
    }

    /// <summary>Places a chunk of stored samples, the first being sample <paramref name="first"/> of the stored order, in the rows asked for.</summary>
    private static void PlaceRange<T>(ReadOnlySpan<T> chunk, long first, Span<T> destination, RowRange range) where T : unmanaged
    {
        if (range.Layout == XisfPixelStorage.Planar)
        {
            chunk.CopyTo(destination[(int)(first - range.StartSample)..]);
            return;
        }
        PickChannel(chunk, first, range.Channels, range.Channel, destination, range.FirstPixel);
    }

    /// <summary>A number of samples that an array or a span can hold.</summary>
    private static int ArrayLength(long count) =>
        count <= Array.MaxLength
            ? (int)count
            : throw new InvalidOperationException($"{count} samples do not fit in an array: read the image by rows (CopyRows, ReadRows) instead.");

    private void CheckType<T>() where T : unmanaged
    {
        if (typeof(T) != SampleFormats.ClrType(SampleFormat))
            throw new InvalidOperationException(
                $"The samples of the image are {SampleFormat}: read them as {SampleFormats.ClrType(SampleFormat).Name}, not {typeof(T).Name}.");
    }

    private void CheckChannel(int channel)
    {
        if ((uint)channel >= (uint)ChannelCount)
            throw new ArgumentOutOfRangeException(nameof(channel), $"The image has {ChannelCount} channel(s); {channel} is not one of them.");
    }

    /// <summary>The range of the stored data to read for a request, and the index of its first sample.</summary>
    private (long Start, long Count, long FirstSample) Range(int channel)
    {
        int size = SampleFormats.Size(SampleFormat);
        if (channel >= 0 && _dataLayout == XisfPixelStorage.Planar && _stored is not null && _stored.IsDirect && !_stored.MustReadWhole)
            return (channel * PixelCount * size, PixelCount * size, channel * PixelCount);
        return (0, SampleCount * size, 0);
    }

    private XisfByteOrder DataByteOrder => _stored?.Info.ByteOrder ?? (BitConverter.IsLittleEndian ? XisfByteOrder.LittleEndian : XisfByteOrder.BigEndian);

    /// <summary>Gives the destination of a fill as a span, again after each asynchronous read: a span cannot live across an await.</summary>
    private delegate Span<T> SpanSource<T>();

    /// <summary>
    /// The number of samples read from the file at once. <see cref="StoredBlock.ChunkSize"/> is a multiple of every sample size, so a chunk
    /// always holds whole samples.
    /// </summary>
    private static int SamplesPerChunk<T>() where T : unmanaged => StoredBlock.ChunkSize / Unsafe.SizeOf<T>();

    /// <summary>Fills a destination of the requested samples (all, or one channel), from memory or from the file.</summary>
    private void Fill<T>(Span<T> destination, XisfPixelStorage layout, int channel, CancellationToken cancellationToken) where T : unmanaged
    {
        if (!Enum.IsDefined(layout)) throw new ArgumentOutOfRangeException(nameof(layout));
        var map = new SampleMap(_dataLayout, layout, PixelCount, ChannelCount, channel);
        if (_memory is not null)
        {
            Place(MemoryMarshal.Cast<byte, T>(_memory), 0, destination, map);
            return;
        }
        Stored.Resolve(cancellationToken);
        var (start, count, first) = Range(channel);
        bool swap = Endian.MustSwap(DataByteOrder);
        int componentSize = SampleFormats.ComponentSize(SampleFormat);
        using var cursor = Stored.OpenCursor(start, count, cancellationToken);
        if (IsContiguous(map, count, destination.Length))
        {
            ReadInto(cursor, destination, swap, componentSize);
            return;
        }
        byte[] buffer = ArrayPool<byte>.Shared.Rent(StoredBlock.ChunkSize);
        try
        {
            long sample = first;
            int n;
            while ((n = cursor.Read(buffer.AsSpan(0, StoredBlock.ChunkSize))) > 0)
            {
                if (swap) Endian.SwapInPlace(buffer.AsSpan(0, n), componentSize);
                Place(MemoryMarshal.Cast<byte, T>(buffer.AsSpan(0, n)), sample, destination, map);
                sample += n / Unsafe.SizeOf<T>();
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Reads the rest of a cursor straight into the destination, without a copy through a buffer, when its bytes are the samples asked
    /// for in their order. Each chunk has its byte order fixed while it is still in the processor cache. The destination is sliced in
    /// samples, so that a channel of more than 2 GB of bytes is read too.
    /// </summary>
    private static void ReadInto<T>(StoredBlock.BlockCursor cursor, Span<T> destination, bool swap, int componentSize) where T : unmanaged
    {
        if ((long)destination.Length * Unsafe.SizeOf<T>() != cursor.Remaining)
            throw new InvalidOperationException("The destination does not hold exactly the samples of the range read.");
        // The index advances by what was read, so that it never goes past the length (a destination near 2^31 samples).
        for (int i = 0; i < destination.Length;)
        {
            int n = Math.Min(SamplesPerChunk<T>(), destination.Length - i);
            var bytes = MemoryMarshal.AsBytes(destination.Slice(i, n));
            cursor.ReadExactly(bytes);
            if (swap) Endian.SwapInPlace(bytes, componentSize);
            i += n;
        }
    }

    /// <summary>
    /// Whether the bytes of the range read are exactly the samples asked for, in the requested order: all the samples when the stored
    /// order is the one asked for (or there is one channel), or the plane of one channel.
    /// </summary>
    private bool IsContiguous(SampleMap map, long count, int destinationLength) =>
        count == (long)destinationLength * SampleFormats.Size(SampleFormat) && (map.Direct || (map.Channel >= 0 && count == PixelCount * SampleFormats.Size(SampleFormat)));

    private async Task FillAsync<T>(Memory<T> destination, XisfPixelStorage layout, int channel, CancellationToken cancellationToken) where T : unmanaged
    {
        if (!Enum.IsDefined(layout)) throw new ArgumentOutOfRangeException(nameof(layout));
        if (_memory is not null)
        {
            Fill(destination.Span, layout, channel, cancellationToken);
            return;
        }
        await FillFromFileAsync(() => destination.Span, layout, channel, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The asynchronous version of <see cref="Fill{T}"/>, for pixels in a file. The file is read in chunks into a buffer, then placed: an
    /// asynchronous read needs memory that it can pin, which a destination given as a span of another type cannot offer.
    /// </summary>
    private async Task FillFromFileAsync<T>(SpanSource<T> destination, XisfPixelStorage layout, int channel, CancellationToken cancellationToken) where T : unmanaged
    {
        var map = new SampleMap(_dataLayout, layout, PixelCount, ChannelCount, channel);
        await Stored.ResolveAsync(cancellationToken).ConfigureAwait(false);
        var (start, count, first) = Range(channel);
        bool swap = Endian.MustSwap(DataByteOrder);
        int componentSize = SampleFormats.ComponentSize(SampleFormat);
        using var cursor = Stored.OpenCursor(start, count, cancellationToken);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(StoredBlock.ChunkSize);
        try
        {
            long sample = first;
            int n;
            while ((n = await cursor.ReadAsync(buffer.AsMemory(0, StoredBlock.ChunkSize)).ConfigureAwait(false)) > 0)
            {
                if (swap) Endian.SwapInPlace(buffer.AsSpan(0, n), componentSize);
                Place(MemoryMarshal.Cast<byte, T>(buffer.AsSpan(0, n)), sample, destination(), map);
                sample += n / Unsafe.SizeOf<T>();
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private StoredBlock Stored => _stored ?? throw new InvalidOperationException("The image has no pixels.");

    /// <summary>Where the samples of the stored order go in the requested order.</summary>
    private readonly record struct SampleMap(XisfPixelStorage Stored, XisfPixelStorage Requested, long Pixels, int Channels, int Channel)
    {
        public bool Direct => Channel < 0 && (Stored == Requested || Channels == 1);
    }

    /// <summary>
    /// Places a chunk of stored samples, the first being sample <paramref name="first"/> of the stored order, in the requested order.
    /// The conversions between the planar and normal orders walk the chunk with running indices instead of dividing every index by the
    /// number of pixels or channels.
    /// </summary>
    private static void Place<T>(ReadOnlySpan<T> source, long first, Span<T> destination, SampleMap map) where T : unmanaged
    {
        if (map.Direct)
        {
            source.CopyTo(destination[(int)first..]);
            return;
        }
        long n = map.Pixels;
        int c = map.Channels;
        if (map.Channel >= 0)
        {
            if (map.Stored == XisfPixelStorage.Planar)
            {
                long planeStart = map.Channel * n, planeEnd = planeStart + n;
                long from = Math.Max(first, planeStart), to = Math.Min(first + source.Length, planeEnd);
                if (from < to) source[(int)(from - first)..(int)(to - first)].CopyTo(destination[(int)(from - planeStart)..]);
            }
            else
            {
                PickChannel(source, first, c, map.Channel, destination, 0);
            }
            return;
        }
        if (map.Stored == XisfPixelStorage.Planar)
        {
            // Planar to normal: sample p of plane k goes to p * c + k. The chunk is walked plane by plane, each run written every c samples.
            long plane = first / n, pixel = first % n;
            for (int k = 0; k < source.Length; plane++, pixel = 0)
            {
                int run = (int)Math.Min(source.Length - k, n - pixel);
                long d = pixel * c + plane;
                foreach (T sample in source.Slice(k, run))
                {
                    destination[(int)d] = sample;
                    d += c;
                }
                k += run;
            }
        }
        else
        {
            // Normal to planar: each channel is every c-th sample of the chunk, written in a row into its plane.
            for (int k = 0; k < c; k++)
                PickChannel(source, first, c, k, destination.Slice((int)(k * n), (int)n), 0);
        }
    }

    /// <summary>
    /// Copies the samples of one channel from a chunk of samples in the normal order (the first being sample <paramref name="first"/> of
    /// the block, <paramref name="c"/> channels per pixel) to <paramref name="destination"/>, where pixel <c>p</c> goes to
    /// <c>p - firstPixel</c>.
    /// </summary>
    private static void PickChannel<T>(ReadOnlySpan<T> source, long first, int c, int channel, Span<T> destination, long firstPixel) where T : unmanaged
    {
        // The first sample of the chunk that belongs to the channel, then every c-th one; their pixels follow each other.
        long k = ((channel - first % c) % c + c) % c;
        long pixel = (first + k) / c - firstPixel;
        for (; k < source.Length; k += c) destination[(int)pixel++] = source[(int)k];
    }

    // ---- Used by the file and the writer ----

    /// <summary>Whether the pixels are read from a file on demand.</summary>
    internal bool IsLazy => _stored is not null;

    /// <summary>The block of a file the pixels are read from, or null.</summary>
    internal StoredBlock? StoredData => _stored;

    /// <summary>The order of the samples in memory or in the block they are read from.</summary>
    internal XisfPixelStorage DataLayout => _dataLayout;

    /// <summary>The bytes of the samples held in memory, in the machine's byte order, or null.</summary>
    internal byte[]? MemoryData => _memory;

    /// <summary>All the samples as bytes in the machine's byte order, in a given order. Limited to the size of an array.</summary>
    internal byte[] GetBytes(XisfPixelStorage layout, CancellationToken cancellationToken)
    {
        if (IsCompressedIn(layout)) return Adopt(_stored!.ReadAll(cancellationToken));
        var result = AllocateBytes();
        switch (SampleFormats.Size(SampleFormat))
        {
            case 1: Fill(result.AsSpan(), layout, -1, cancellationToken); break;
            case 2: Fill(MemoryMarshal.Cast<byte, ushort>(result.AsSpan()), layout, -1, cancellationToken); break;
            case 4: Fill(MemoryMarshal.Cast<byte, uint>(result.AsSpan()), layout, -1, cancellationToken); break;
            case 8: Fill(MemoryMarshal.Cast<byte, ulong>(result.AsSpan()), layout, -1, cancellationToken); break;
            default: Fill(MemoryMarshal.Cast<byte, System.Numerics.Complex>(result.AsSpan()), layout, -1, cancellationToken); break;
        }
        return result;
    }

    /// <summary>The asynchronous version of <see cref="GetBytes"/>.</summary>
    internal async Task<byte[]> GetBytesAsync(XisfPixelStorage layout, CancellationToken cancellationToken)
    {
        if (!IsLazy) return GetBytes(layout, cancellationToken);
        if (!Enum.IsDefined(layout)) throw new ArgumentOutOfRangeException(nameof(layout));
        if (IsCompressedIn(layout)) return Adopt(await _stored!.ReadAllAsync(cancellationToken).ConfigureAwait(false));
        // The samples are placed as items of their size straight into the array of bytes, seen as a span of items after each read: no
        // typed copy of the image is made.
        var result = AllocateBytes();
        var task = SampleFormats.Size(SampleFormat) switch
        {
            1 => FillFromFileAsync<byte>(() => result, layout, -1, cancellationToken),
            2 => FillFromFileAsync<ushort>(() => MemoryMarshal.Cast<byte, ushort>(result.AsSpan()), layout, -1, cancellationToken),
            4 => FillFromFileAsync<uint>(() => MemoryMarshal.Cast<byte, uint>(result.AsSpan()), layout, -1, cancellationToken),
            8 => FillFromFileAsync<ulong>(() => MemoryMarshal.Cast<byte, ulong>(result.AsSpan()), layout, -1, cancellationToken),
            _ => FillFromFileAsync<System.Numerics.Complex>(() => MemoryMarshal.Cast<byte, System.Numerics.Complex>(result.AsSpan()), layout, -1, cancellationToken),
        };
        await task.ConfigureAwait(false);
        return result;
    }

    private byte[] AllocateBytes()
    {
        long size = SampleCount * SampleFormats.Size(SampleFormat);
        if (size > Array.MaxLength)
            throw new InvalidOperationException($"The image holds {size} bytes of samples, more than an array can hold: open the file with XisfFile.Open and read it by rows (CopyRows, ReadRows).");
        return new byte[size];
    }

    /// <summary>Takes from the budget of the file the samples held in memory once loaded, and what loading them holds on the way.</summary>
    private void ChargeForLoad()
    {
        _stored!.ChargeForLoad();
        if (_stored.IsAvailable && _stored.Compression is null) _stored.CheckSizeForMemory(_stored.DataSize);
    }

    /// <summary>Whether the pixels are in a compressed block of a file, stored in the order asked for: decompressing it gives them.</summary>
    private bool IsCompressedIn(XisfPixelStorage layout) => _stored is { Compression: not null } && layout == _dataLayout;

    /// <summary>
    /// Takes the decompressed bytes of the block as the pixels, in their stored order, instead of copying them into another
    /// array: a decompressed block is a new array that nothing else holds (see <see cref="StoredBlock.ReadAll"/>). Only their byte order
    /// is changed, in place, when the block is not in the order of the machine.
    /// </summary>
    private byte[] Adopt(byte[] decompressed)
    {
        if (Endian.MustSwap(DataByteOrder)) Endian.SwapInPlace(decompressed.AsSpan(), SampleFormats.ComponentSize(SampleFormat));
        return decompressed;
    }

    /// <summary>Moves the pixels of a file into memory, so that the image no longer needs the file.</summary>
    internal void Load(CancellationToken cancellationToken)
    {
        if (_stored is null) return;
        _stored.Resolve(cancellationToken);
        ChargeForLoad();
        if (!_stored.IsAvailable)
        {
            // Kept as stored, compressed with a codec not supported yet: reading it says so, and a save copies it as it is.
            _stored = _stored.InMemory(_stored.ReadStored(cancellationToken));
            return;
        }
        _stored.CheckSizeForMemory(_stored.DataSize);
        _memory = GetBytes(_dataLayout, cancellationToken);
        _stored = null;
    }

    /// <summary>The asynchronous version of <see cref="Load"/>.</summary>
    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (_stored is null) return;
        await _stored.ResolveAsync(cancellationToken).ConfigureAwait(false);
        ChargeForLoad();
        if (!_stored.IsAvailable)
        {
            // Kept as stored, compressed with a codec not supported yet: reading it says so, and a save copies it as it is.
            _stored = _stored.InMemory(await _stored.ReadStoredAsync(cancellationToken).ConfigureAwait(false));
            return;
        }
        _stored.CheckSizeForMemory(_stored.DataSize);
        _memory = await GetBytesAsync(_dataLayout, cancellationToken).ConfigureAwait(false);
        _stored = null;
    }

    /// <summary>A text for display: the geometry, the sample format, the color space and the identifier.</summary>
    public override string ToString() =>
        $"{string.Join(" x ", _dimensions)} x {ChannelCount} channel(s), {SampleFormat}, {SampleFormats.ColorSpaceName(_colorSpace)}" + (Id is null ? "" : $", '{Id}'");
}
