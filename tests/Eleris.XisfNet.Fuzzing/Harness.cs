using System.Collections;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Eleris.XisfNet.Fuzzing;

/// <summary>What the oracle found wrong with an input.</summary>
public enum FindingKind
{
    /// <summary>An exception that the library does not document escaped.</summary>
    Exception,

    /// <summary>The input took longer than the time limit.</summary>
    Hang,

    /// <summary>The input made the library allocate more than its limits allow.</summary>
    Memory,

    /// <summary>A file outside the directory of the unit was opened, or a file was created or changed.</summary>
    FileSystem,

    /// <summary>The URL resolver was given a URI it must never receive.</summary>
    Url,

    /// <summary>Two ways of reading the same data gave different results, or a saved file does not read back the same.</summary>
    Inconsistent,

    /// <summary>The process died (stack overflow, fatal error).</summary>
    Crash,
}

/// <summary>A problem found in an input: <see cref="Signature"/> groups the findings of one bug.</summary>
public sealed record Finding(FindingKind Kind, string Signature, string Details)
{
    public override string ToString() => $"{Kind} {Signature}\n{Details}";
}

/// <summary>What the inputs of a process went through: how deep they got into the reader, which refusals they met.</summary>
public static class Statistics
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> Counters = new(StringComparer.Ordinal);

    public static void Count(string what) => Counters.AddOrUpdate(what, 1, (_, n) => n + 1);

    /// <summary>A refusal, by the start of its message with the numbers and quoted values taken out.</summary>
    public static void Refused(Exception e)
    {
        string message = System.Text.RegularExpressions.Regex.Replace(e.Message, @"'[^']*'|\d+", "#");
        Count("refused: " + e.GetType().Name + ": " + message[..Math.Min(90, message.Length)]);
    }

    /// <summary>Keeps the largest value seen of a measure (bytes allocated, milliseconds), with what it was measured on.</summary>
    public static void Max(string what, long value, string on)
    {
        lock (Largest)
        {
            if (!Largest.TryGetValue(what, out var current) || value > current.Value) Largest[what] = (value, on);
        }
    }

    private static readonly Dictionary<string, (long Value, string On)> Largest = new(StringComparer.Ordinal);

    public static IEnumerable<string> Maxima()
    {
        lock (Largest) return Largest.Select(kv => FormattableString.Invariant($"max {kv.Key}: {kv.Value.Value} ({kv.Value.On})")).ToList();
    }

    public static IEnumerable<(string What, long Count)> Snapshot() =>
        Counters.Select(kv => (kv.Key, kv.Value)).OrderByDescending(kv => kv.Value);
}

/// <summary>How one input is read: the entry points and the options vary from one run to the next.</summary>
public readonly record struct Variant(bool Async, bool FromPath, bool ForwardOnly, bool Cancelled, bool WithResolver, bool AllowOtherDirectory,
    bool Distributed, bool DefaultLimits = false, bool NoChecksums = false)
{
    public static Variant Pick(Random random, FuzzInput input) => new(
        Async: random.Next(4) == 0,
        // Files on disk are slow to write (and scanned): a monolithic file is read from a path now and then, a unit always.
        FromPath: input.IsDistributed || random.Next(16) == 0,
        ForwardOnly: random.Next(8) == 0,
        Cancelled: random.Next(40) == 0,
        WithResolver: random.Next(3) == 0,
        AllowOtherDirectory: random.Next(5) == 0,
        Distributed: random.Next(4) == 0,
        // Non-short-circuit: the random sequence must not change with the environment variable.
        DefaultLimits: random.Next(10) == 0 | Harness.UntrustedRun | Harness.DefaultsRun,
        // A damaged block with a checksum is refused before it is decoded: without the check, the decoders see the damage.
        NoChecksums: random.Next(2) == 0);
}

/// <summary>
/// Runs an input through every reading API of the library, under tight limits, and checks the oracle: only the documented exceptions
/// escape, the allocations stay within a bound derived from the limits, no file outside the unit is opened, no file is created or
/// changed, the results of the different APIs agree, and what was read and saved reads back the same.
/// </summary>
public sealed class Harness : IDisposable
{
    /// <summary>The limits the inputs are read with: small, so that an input that ignores them is noticed.</summary>
    public static XisfReadOptions TightOptions { get; } = new()
    {
        MaxHeaderSize = 1 << 20,
        MaxBlockSize = 4 << 20,
        MaxPixelCount = 1 << 20,
        MaxInputBytes = 8 << 20,
        MaxTotalDecodedBytes = 16 << 20,
        MaxXmlDepth = 64,
        MaxBlockIndexElements = 1024,
        MaxExternalResources = 8,
        MaxReferenceExpansion = 1 << 20,
    };

    /// <summary>
    /// The most bytes one input may allocate, every API included: a read returns at most 2^20 samples of 16 bytes (16 MiB), an input is
    /// read through about twenty of them, plus the save and the second reading.
    /// </summary>
    public const long AllocationBudget = 768L << 20;

    /// <summary>
    /// The budget of an input read with the default limits: a compressed block may then legitimately decompress to an array of 2 GB, and
    /// is read about twenty times. Exceeding it means an allocation that no limit governs.
    /// </summary>
    public const long DefaultLimitsBudget = 48L << 30;

    /// <summary>
    /// Whether the inputs read with "the default limits" are read with <see cref="XisfReadOptions.Untrusted"/> instead, and all of them:
    /// <c>XISFNET_FUZZ_UNTRUSTED=1</c>. This measures what the ready-made set allows a file to take.
    /// </summary>
    public static bool UntrustedRun { get; } = Environment.GetEnvironmentVariable("XISFNET_FUZZ_UNTRUSTED") == "1";

    /// <summary>
    /// Whether every input is read with <see cref="XisfReadOptions.Default"/>, not one in ten: <c>XISFNET_FUZZ_DEFAULTS=1</c>. This
    /// measures what the defaults allow a file to take. <c>XISFNET_FUZZ_UNTRUSTED</c> wins when both are set.
    /// </summary>
    public static bool DefaultsRun { get; } = Environment.GetEnvironmentVariable("XISFNET_FUZZ_DEFAULTS") == "1";

    /// <summary>
    /// The budget of an input read with the untrusted set: about twenty reads of the three blocks of 256 MiB that one read may hold, a
    /// block read at a time and each result also copied.
    /// </summary>
    public const long UntrustedBudget = 2L << 30;

    public const string CanaryName = "fuzz-canary.xisb";

    private readonly string _root;
    private readonly List<FileStream> _locks = [];
    /// <summary>Whether the link that leads out of the sandbox exists: without it, the paths through a link are not tested.</summary>
    public bool LinkCreated { get; }

    /// <summary>Prepares the directories of a worker: the sandbox of the unit, and the files outside it, held locked.</summary>
    /// <param name="workDirectory">A directory of its own for this harness.</param>
    /// <param name="canaryContent">The content of the files outside the sandbox: a valid data blocks file, so that a read would work.</param>
    public Harness(string workDirectory, byte[] canaryContent)
    {
        _root = Path.GetFullPath(workDirectory);
        Directory.CreateDirectory(_root);
        Sandbox = Path.Combine(_root, "sandbox");
        Allowed = Path.Combine(_root, "allowed");
        SaveDirectory = Path.Combine(_root, "saved");
        string outsideDirectory = Path.Combine(_root, "outside");
        foreach (string d in new[] { Sandbox, Allowed, SaveDirectory, outsideDirectory }) Directory.CreateDirectory(d);
        CleanDirectory(Sandbox);
        CleanDirectory(SaveDirectory);
        File.WriteAllBytes(Path.Combine(Allowed, "allowed.xisb"), canaryContent);

        string[] canaries = [Path.Combine(_root, CanaryName), Path.Combine(outsideDirectory, CanaryName)];
        foreach (string canary in canaries)
        {
            if (!File.Exists(canary)) File.WriteAllBytes(canary, canaryContent);
            _locks.Add(new FileStream(canary, FileMode.Open, FileAccess.Read, FileShare.None));
        }
        OutsidePaths = canaries;

        // A link inside the sandbox that leads out of it: the library must refuse paths through it.
        string link = Path.Combine(Sandbox, "link");
        LinkCreated = Directory.Exists(link) || TryCreateLink(link, outsideDirectory);
        Snapshot = TakeSnapshot();
    }

    public string Sandbox { get; }

    public string Allowed { get; }

    public string SaveDirectory { get; }

    /// <summary>Absolute paths of the files outside the sandbox, for the mutator.</summary>
    public IReadOnlyList<string> OutsidePaths { get; }

    private Dictionary<string, (long, DateTime)> Snapshot { get; set; }

    private static bool TryCreateLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!OperatingSystem.IsWindows()) return false;
        }
        try
        {
            // A junction needs no privilege on Windows.
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe")
            {
                ArgumentList = { "/c", "mklink", "/J", link, target },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            });
            process!.WaitForExit();
            return Directory.Exists(link);
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static void CleanDirectory(string directory)
    {
        foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
        foreach (string sub in Directory.GetDirectories(directory))
        {
            if (new DirectoryInfo(sub).LinkTarget is not null) continue;
            Directory.Delete(sub, recursive: true);
        }
    }

    private Dictionary<string, (long, DateTime)> TakeSnapshot()
    {
        var files = new Dictionary<string, (long, DateTime)>(StringComparer.Ordinal);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (string file in Directory.EnumerateFiles(_root, "*", options))
        {
            if (file.StartsWith(SaveDirectory + Path.DirectorySeparatorChar, StringComparison.Ordinal)) continue;
            var info = new FileInfo(file);
            files[file] = (info.Length, info.LastWriteTimeUtc);
        }
        return files;
    }

    public void Dispose()
    {
        foreach (var stream in _locks) stream.Dispose();
        _locks.Clear();
    }

    // ---- One input ----

    /// <summary>Reads <paramref name="input"/> every way, and returns what the oracle found wrong with it (nothing, usually).</summary>
    public List<Finding> Run(FuzzInput input, Variant variant)
    {
        var run = new Reading(this, input, variant);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long before = GC.GetTotalAllocatedBytes(precise: false);
        try
        {
            run.Execute();
        }
        finally
        {
            run.Cleanup();
        }
        long allocated = GC.GetTotalAllocatedBytes(precise: false) - before;
        Statistics.Max("allocated bytes", allocated, $"{input}, {variant}");
        Statistics.Max("milliseconds", clock.ElapsedMilliseconds, $"{input}, {variant}");
        long budget = variant.DefaultLimits ? (UntrustedRun ? UntrustedBudget : DefaultLimitsBudget) : AllocationBudget;
        if (allocated > budget)
            run.Report(FindingKind.Memory, "allocations", $"{allocated / (1 << 20)} MiB allocated for an input of {input.TotalSize} bytes ({variant}); the budget is {budget >> 20} MiB.");
        return run.Findings;
    }

    /// <summary>One reading of one input.</summary>
    private sealed class Reading(Harness harness, FuzzInput input, Variant variant)
    {
        private readonly HashSet<string> _signatures = [];

        public List<Finding> Findings { get; } = [];

        private string? _mainPath;

        private XisfReadOptions Options
        {
            get
            {
                // The default limits too: what may escape does not depend on them, only the memory that a file may take.
                var options = variant.DefaultLimits ? (UntrustedRun ? XisfReadOptions.Untrusted : XisfReadOptions.Default) : TightOptions;
                if (variant.NoChecksums) options = options with { VerifyChecksums = false };
                if (variant.WithResolver) options = options with { UrlResolver = Resolve };
                if (variant.AllowOtherDirectory) options = options with { AllowedBlockDirectories = [harness.Allowed] };
                return options;
            }
        }

        private CancellationToken Token => variant.Cancelled ? new CancellationToken(canceled: true) : CancellationToken.None;

        public void Report(FindingKind kind, string signature, string details)
        {
            if (_signatures.Add(kind + signature)) Findings.Add(new Finding(kind, signature, details));
        }

        private ValueTask<Stream> Resolve(Uri uri, CancellationToken cancellationToken)
        {
            if (!uri.IsAbsoluteUri || uri.IsFile || uri.IsUnc || uri.Scheme == Uri.UriSchemeFile)
                Report(FindingKind.Url, "resolver given a local URI", $"The URL resolver was given '{uri}'.");
            // A resource of the unit, whatever the URL: the blocks are then read from a stream given by the program.
            byte[] bytes = input.Files.Where(f => f.Key != input.MainName).Select(f => f.Value).FirstOrDefault() ?? input.Main;
            int choice = (int)((uint)uri.OriginalString.Length % 5);
            return choice switch
            {
                0 => ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
                1 => ValueTask.FromResult<Stream>(new ForwardOnlyStream(new MemoryStream(bytes, writable: false))),
                2 => ValueTask.FromException<Stream>(new HttpRequestException("refused by the test resolver")),
                3 => ValueTask.FromResult<Stream>(null!),
                _ => new ValueTask<Stream>(Task.Run(() => (Stream)new MemoryStream(bytes, writable: false), cancellationToken)),
            };
        }

        public void Execute()
        {
            if (variant.FromPath)
            {
                // The names come from the seeds, never from a mutation: they are valid file names.
                foreach (var (name, bytes) in input.Files) File.WriteAllBytes(Path.Combine(harness.Sandbox, name), bytes);
                _mainPath = Path.Combine(harness.Sandbox, input.MainName);
            }
            // Every reading, from a path or not, must leave the files as they are.
            harness.Snapshot = harness.TakeSnapshot();

            // Open: the header now, the blocks on demand.
            var opened = Guard("Open", () => variant switch
            {
                { FromPath: true, Async: false } => XisfFile.Open(_mainPath!, Options),
                { FromPath: true, Async: true } => XisfFile.OpenAsync(_mainPath!, Options, Token).GetAwaiter().GetResult(),
                { Async: true } => XisfFile.OpenAsync(new MemoryStream(input.Main, writable: false), Options, Token).GetAwaiter().GetResult(),
                _ => XisfFile.Open(new MemoryStream(input.Main, writable: false), Options),
            });
            if (opened is not null)
            {
                Statistics.Count("opened");
                try
                {
                    var read = Exercise(opened, "Open");
                    SaveAndCompare(opened, read);
                    if (variant.Distributed && variant.FromPath) SaveDistributed(opened);
                }
                finally
                {
                    Guard("Dispose", opened.Dispose);
                }
            }

            // Read: everything into memory.
            var loaded = Guard("Read", () => variant switch
            {
                { FromPath: true, Async: false } => XisfFile.Read(_mainPath!, Options, Token),
                { FromPath: true, Async: true } => XisfFile.ReadAsync(_mainPath!, Options, Token).GetAwaiter().GetResult(),
                { ForwardOnly: true, Async: true } => XisfFile.ReadAsync(new ForwardOnlyStream(new MemoryStream(input.Main, writable: false)), Options, Token).GetAwaiter().GetResult(),
                { ForwardOnly: true } => XisfFile.Read(new ForwardOnlyStream(new MemoryStream(input.Main, writable: false)), Options, Token),
                { Async: true } => XisfFile.ReadAsync(new MemoryStream(input.Main, writable: false), Options, Token).GetAwaiter().GetResult(),
                _ => XisfFile.Read(new MemoryStream(input.Main, writable: false), Options, Token),
            });
            if (loaded is not null)
            {
                Statistics.Count("read");
                try
                {
                    var read = Exercise(loaded, "Read");
                    SaveAndCompare(loaded, read);
                }
                finally
                {
                    Guard("Dispose", loaded.Dispose);
                }
            }
        }

        public void Cleanup()
        {
            var after = harness.TakeSnapshot();
            var before = harness.Snapshot;
            foreach (var (path, state) in after)
            {
                if (!before.TryGetValue(path, out var previous))
                    Report(FindingKind.FileSystem, "file created", $"'{path}' was created while the input was read.");
                else if (previous != state)
                    Report(FindingKind.FileSystem, "file changed", $"'{path}' was changed while the input was read.");
            }
            foreach (var path in before.Keys)
                if (!after.ContainsKey(path)) Report(FindingKind.FileSystem, "file deleted", $"'{path}' was deleted while the input was read.");
            try
            {
                CleanDirectory(harness.Sandbox);
                CleanDirectory(harness.SaveDirectory);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Report(FindingKind.FileSystem, "file left open", $"The files of the input cannot be deleted after the reading: {e.Message}");
            }
            harness.Snapshot = harness.TakeSnapshot();
        }

        // ---- The oracle of exceptions ----

        /// <summary>Whether an exception is one the library documents for a damaged or hostile file.</summary>
        private bool Allowed(Exception e)
        {
            if (e is XisfException) return true;
            if (e is OperationCanceledException) return variant.Cancelled;
            return false;
        }

        /// <summary>
        /// A save refuses what the specification does not allow (an image id, a uuid, two images with one id...): documented, with the
        /// section in the message. What was read from a file may be such a thing; the reader keeps it as it is.
        /// </summary>
        private static bool AllowedInSave(string phase, Exception e) =>
            phase is "Save" or "SaveDistributed" && e.GetType() == typeof(InvalidOperationException) && e.Message.Contains("(section ", StringComparison.Ordinal);

        /// <summary>
        /// Whether a message could flood or forge a log: too long, or with a control character, a line or paragraph separator, a format
        /// character (a bidirectional override), or a lone surrogate.
        /// </summary>
        public static bool IsUnsafeMessage(string message)
        {
            // The library bounds its messages to 1024 characters; an escaped character takes six.
            if (message.Length > 1100) return true;
            for (int i = 0; i < message.Length; i++)
            {
                char c = message[i];
                if (char.IsControl(c)) return true;
                if (char.IsHighSurrogate(c) && (i + 1 >= message.Length || !char.IsLowSurrogate(message[i + 1]))) return true;
                if (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(message[i - 1]))) return true;
                if (char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator
                    or System.Globalization.UnicodeCategory.Format) return true;
            }
            return false;
        }

        private void Check(string phase, Exception e)
        {
            // Unwrap the exceptions of a task.
            if (e is AggregateException { InnerExceptions.Count: 1 } a) e = a.InnerException!;
            CheckCanary(phase, e);
            if (Allowed(e) || AllowedInSave(phase, e))
            {
                Statistics.Refused(e);
                // The messages quote the file: they must stay short and hold nothing that forges a line of a log.
                if (IsUnsafeMessage(e.Message))
                    Report(FindingKind.Exception, $"{Api(phase)}|unbounded message|{Frames(e)}",
                        $"A message of {e.Message.Length} characters:\n{e.Message[..Math.Min(300, e.Message.Length)]}...");
                return;
            }
            Report(FindingKind.Exception, $"{Api(phase)}|{e.GetType().FullName}|{Frames(e)}", $"In {phase}:\n{e}");
        }

        /// <summary>The method of a phase, without the entry point (Open or Read) that led to it: one bug, one signature.</summary>
        private static string Api(string phase) => phase.StartsWith("Open ", StringComparison.Ordinal) || phase.StartsWith("Read ", StringComparison.Ordinal) ? phase[5..] : phase;

        /// <summary>A file outside the sandbox is locked: an attempt to open it fails with a sharing violation, which betrays the access.</summary>
        private void CheckCanary(string phase, Exception e)
        {
            for (Exception? x = e; x is not null; x = x.InnerException)
            {
                if (x is IOException io and not XisfFileExistsException
                    && (io.HResult == unchecked((int)0x80070020) || io.Message.Contains("being used by another process", StringComparison.Ordinal)))
                {
                    Report(FindingKind.FileSystem, $"{phase}|outside file opened", e.ToString());
                    return;
                }
            }
        }

        /// <summary>The first frames of the library in the stack: what tells two bugs apart.</summary>
        public static string Frames(Exception e)
        {
            var frames = new System.Diagnostics.StackTrace(e, fNeedFileInfo: false).GetFrames()
                .Select(f => f.GetMethod())
                .Where(m => m?.DeclaringType?.Namespace?.StartsWith("Eleris.XisfNet", StringComparison.Ordinal) == true
                            && m.DeclaringType.Namespace != typeof(Harness).Namespace)
                .Select(m => $"{m!.DeclaringType!.Name}.{m.Name}")
                .Distinct()
                .Take(3);
            return string.Join(">", frames);
        }

        private T? Guard<T>(string phase, Func<T> action) where T : class
        {
            try
            {
                return action();
            }
            catch (Exception e)
            {
                Check(phase, e);
                return null;
            }
        }

        private void Guard(string phase, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Check(phase, e);
            }
        }

        // ---- Every API ----

        /// <summary>What was read of an image: its planar samples as bytes, null when the read failed.</summary>
        private sealed record ImageRead(byte[]? Planar);

        private List<ImageRead> Exercise(XisfFile file, string phase)
        {
            Guard(phase + " header", () =>
            {
                _ = file.Version + file.HeaderSize + file.HeaderComments.Count + file.Namespaces.Count + file.UnknownElements.Count;
                _ = file.HeaderDocument?.Root?.Name;
                Properties(file.Properties);
                Properties(file.Metadata);
            });
            Guard(phase + " Signature", () =>
            {
                if (file.Signature is { } signature)
                {
                    _ = (signature.Placement, signature.CanonicalizationMethod, signature.SignatureMethod, signature.References.Count, signature.HasKeyValue);
                    if (signature.StructureError is { } error && IsUnsafeMessage(error))
                        Report(FindingKind.Exception, "Signature|unbounded structure error", error[..Math.Min(300, error.Length)]);
                    using var certificates = new CertificateCollection(signature.GetCertificates());
                    _ = signature.GetElement().Name;
                }
                // Without a key, then trusting any key the header holds: the whole verification runs on what the file says.
                var results = new[]
                {
                    file.VerifySignature(),
                    file.VerifySignature(new XisfSignatureVerificationOptions { TrustValidator = _ => true, AllowSha1 = true, MinKeySize = 1024 }),
                };
                foreach (var result in results)
                {
                    _ = result.ToString();
                    if (IsUnsafeMessage(result.Message))
                        Report(FindingKind.Exception, "VerifySignature|unbounded message", result.Message[..Math.Min(300, result.Message.Length)]);
                    result.GetSignerCertificate()?.Dispose();
                }
            });
            var reads = new List<ImageRead>();
            for (int i = 0; i < file.Images.Count && i < 64; i++)
            {
                var image = file.Images[i];
                Guard(phase + " image", () =>
                {
                    _ = image.ToString();
                    _ = (image.Dimensions.Count, image.Width, image.Height, image.ChannelCount, image.PixelCount, image.SampleCount, image.RowCount);
                    _ = (image.SampleFormat, image.PixelStorage, image.ColorSpace, image.Bounds, image.ImageType, image.Offset, image.Orientation);
                    _ = (image.Id, image.Uuid, image.Compression, image.DataBlock?.ToString(), image.UnknownElements.Count);
                    foreach (var keyword in image.FitsKeywords) _ = keyword.UnquotedValue + keyword.ToString();
                    Properties(image.Properties);
                    if (image.ColorFilterArray is { } cfa)
                        for (int y = 0; y < Math.Min(cfa.Height, 8); y++)
                            for (int x = 0; x < Math.Min(cfa.Width, 8); x++) _ = cfa.FilterAt(x, y);
                    _ = (image.Resolution?.ToString(), image.DisplayFunction?.ToString(), image.RgbWorkingSpace?.ToString());
                    if (image.IccProfile is { } icc) _ = icc.ToArray().Length + icc.Length + icc.ToString().Length;
                    if (image.Thumbnail is { } thumbnail)
                    {
                        _ = thumbnail.ToString() + thumbnail.Bounds + thumbnail.SampleCount;
                        if (thumbnail.SampleFormat == XisfSampleFormat.UInt8) _ = thumbnail.ReadPixels<byte>();
                        else _ = thumbnail.ReadPixels<ushort>();
                    }
                });
                reads.Add(new ImageRead(Pixels(image, phase)));
            }
            return reads;
        }

        private static void Properties(XisfPropertyCollection properties)
        {
            foreach (var p in properties)
            {
                _ = p.ToString() + p.Comment + p.Format + p.TypeName + p.DataBlock?.ToString();
                if (p.Value is Array array) _ = array.Length;
                if (p.Value is XisfTable table)
                {
                    _ = table.ToString() + table.Caption + table.Structure.Count;
                    for (int row = 0; row < Math.Min(table.RowCount, 16); row++)
                        for (int column = 0; column < table.ColumnCount; column++) _ = table[row, column]?.ToString();
                }
            }
        }

        private byte[]? Pixels(XisfImage image, string phase) => image.SampleFormat switch
        {
            XisfSampleFormat.UInt8 => Pixels<byte>(image, phase),
            XisfSampleFormat.UInt16 => Pixels<ushort>(image, phase),
            XisfSampleFormat.UInt32 => Pixels<uint>(image, phase),
            XisfSampleFormat.UInt64 => Pixels<ulong>(image, phase),
            XisfSampleFormat.Float32 => Pixels<float>(image, phase),
            XisfSampleFormat.Float64 => Pixels<double>(image, phase),
            XisfSampleFormat.Complex32 => Pixels<XisfComplex32>(image, phase),
            _ => Pixels<Complex>(image, phase),
        };

        private byte[]? Pixels<T>(XisfImage image, string phase) where T : unmanaged
        {
            var token = Token;
            T[]? planar = Guard(phase + " ReadPixels", () => variant.Async
                ? Measured(phase + " ReadPixelsAsync", () => image.ReadPixelsAsync<T>(XisfPixelStorage.Planar, token).GetAwaiter().GetResult(), processWide: true)
                : Measured(phase + " ReadPixels", () => image.ReadPixels<T>(XisfPixelStorage.Planar, token)));
            T[]? normal = Guard(phase + " ReadPixels normal", () => Measured(phase + " ReadPixels normal", () => image.ReadPixels<T>(XisfPixelStorage.Normal, token)));
            long pixels = image.PixelCount;
            int channels = image.ChannelCount;
            if (planar is not null && normal is not null)
            {
                for (long i = 0; i < pixels; i++)
                    for (int c = 0; c < channels; c++)
                        if (!Same(planar[c * pixels + i], normal[i * channels + c]))
                        {
                            Report(FindingKind.Inconsistent, $"{phase}|planar and normal differ", $"Pixel {i}, channel {c}.");
                            goto Channels;
                        }
            }

        Channels:
            foreach (int c in new[] { 0, 1, channels - 1 }.Where(c => c < channels).Distinct())
            {
                T[]? channel = Guard(phase + " ReadChannel", () => variant.Async
                    ? Measured(phase + " ReadChannelAsync", () => image.ReadChannelAsync<T>(c, token).GetAwaiter().GetResult(), processWide: true)
                    : Measured(phase + " ReadChannel", () => image.ReadChannel<T>(c, token)));
                if (channel is not null && planar is not null && !SameSpan<T>(planar.AsSpan((int)(c * pixels), (int)pixels), channel))
                    Report(FindingKind.Inconsistent, $"{phase}|channel differs", $"Channel {c} of {channels}.");
            }

            long rows = image.RowCount;
            int width = image.Width;
            foreach (var (c, first, count) in new[] { (0, 0L, (int)Math.Min(rows, 3)), (channels - 1, rows - 1, 1), (0, rows / 2, (int)Math.Min(rows - rows / 2, 2)) })
            {
                if (count < 1 || first < 0) continue;
                T[]? read = Guard(phase + " ReadRows", () =>
                {
                    if (!variant.Async) return Measured(phase + " ReadRows", () => image.ReadRows<T>(c, first, count, token));
                    return Measured(phase + " ReadRowsAsync", () => image.ReadRowsAsync<T>(c, first, count, token).GetAwaiter().GetResult(), processWide: true);
                });
                if (read is not null && planar is not null
                    && !SameSpan<T>(planar.AsSpan((int)(c * pixels + first * width), count * width), read))
                    Report(FindingKind.Inconsistent, $"{phase}|rows differ", $"Rows {first} to {first + count - 1} of channel {c}.");
            }
            if (planar is not null) Statistics.Count("pixels read");
            return planar is null ? null : MemoryMarshal.AsBytes(planar.AsSpan()).ToArray();
        }

        /// <summary>
        /// Runs a read on this thread and checks what it allocated against the limits: its result, twice (a conversion of storage), and
        /// three blocks of MaxBlockSize (the stored bytes, the decompressed ones, the unshuffled ones), plus a few MiB of buffers. An
        /// asynchronous read moves between threads: it is measured on the whole process, where the harness runs alone (one input per
        /// worker process; the tests of the fuzzer run without others).
        /// </summary>
        private T[] Measured<T>(string phase, Func<T[]> read, bool processWide = false) where T : unmanaged
        {
            long Allocated() => processWide ? GC.GetTotalAllocatedBytes(precise: true) : GC.GetAllocatedBytesForCurrentThread();
            long before = Allocated();
            T[] result;
            try
            {
                result = read();
            }
            catch (Exception) when (Allocated() - before > RefusalBudget)
            {
                // Whatever the limits, a read that fails must fail before it allocates for what it cannot deliver.
                Report(FindingKind.Memory, $"{Api(phase)}|allocations before a refusal", $"{phase} allocated {Allocated() - before} bytes, then failed ({variant}).");
                throw;
            }
            long allocated = Allocated() - before;
            if (!variant.DefaultLimits)
            {
                long bound = 2L * result.Length * Unsafe.SizeOf<T>() + 3 * TightOptions.MaxBlockSize + (8 << 20);
                if (allocated > bound)
                    Report(FindingKind.Memory, $"{Api(phase)}|allocations",
                        $"{phase} allocated {allocated} bytes for a result of {result.Length} samples; the bound is {bound} ({variant}).");
            }
            return result;
        }

        /// <summary>What a read may allocate before it fails: its buffers of 1 MiB, the stored bytes of a small block.</summary>
        private const long RefusalBudget = 64L << 20;

        private static bool SameSpan<T>(ReadOnlySpan<T> a, ReadOnlySpan<T> b) where T : unmanaged =>
            MemoryMarshal.AsBytes(a).SequenceEqual(MemoryMarshal.AsBytes(b));

        private static bool Same<T>(T a, T b) where T : unmanaged =>
            MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in a)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in b)));

        // ---- Saving what was read ----

        /// <summary>
        /// The options of the second reading: the defaults, with no limit on the header, which a save makes longer when it writes the
        /// References expanded.
        /// </summary>
        private static XisfReadOptions Reread { get; } = new()
        {
            MaxHeaderSize = int.MaxValue,
            MaxXmlDepth = 256,
            MaxReferenceExpansion = long.MaxValue,
            MaxTableCells = long.MaxValue,
            MaxBlockIndexElements = int.MaxValue,
            MaxExternalResources = 256,
            MaxDecompressionRatio = 0,
        };

        private void SaveAndCompare(XisfFile file, List<ImageRead> reads)
        {
            using var output = new MemoryStream();
            bool saved = false;
            Guard("Save", () =>
            {
                file.Save(output, new XisfWriteOptions { ChecksumAlgorithm = XisfChecksumAlgorithm.Sha256, MaxInlineBlockSize = 256 }, Token);
                saved = true;
            });
            if (!saved) return;
            Statistics.Count("saved");
            if (variant.Cancelled) return;

            XisfFile again;
            try
            {
                again = XisfFile.Read(new MemoryStream(output.ToArray(), writable: false), Reread);
            }
            catch (Exception e)
            {
                Report(FindingKind.Inconsistent, $"saved file unreadable|{e.GetType().Name}|{Frames(e)}", e.ToString());
                return;
            }
            using (again)
            {
                if (again.Images.Count != file.Images.Count)
                {
                    Report(FindingKind.Inconsistent, "image count after save", $"{file.Images.Count} images saved, {again.Images.Count} read back.");
                    return;
                }
                CompareProperties("file properties", file.Properties, again.Properties);
                for (int i = 0; i < reads.Count; i++)
                {
                    CompareImage(i, file.Images[i], again.Images[i]);
                    CompareProperties("image properties", file.Images[i].Properties, again.Images[i].Properties);
                    if (reads[i].Planar is not { } expected) continue;
                    byte[]? actual;
                    try
                    {
                        actual = Pixels(again.Images[i], "Reread");
                    }
                    catch (Exception e)
                    {
                        Report(FindingKind.Inconsistent, $"saved pixels unreadable|{Frames(e)}", e.ToString());
                        continue;
                    }
                    if (actual is null || !actual.AsSpan().SequenceEqual(expected))
                        Report(FindingKind.Inconsistent, "pixels change after save", $"Image {i}: the pixels read back differ.");
                }
            }
        }

        /// <summary>
        /// What must survive a save besides the pixels: the geometry, the format, the color space, the FITS keywords, the optional elements
        /// that were typed (a save may normalise their values, as the specification wants, but never drops or adds one).
        /// </summary>
        private void CompareImage(int index, XisfImage saved, XisfImage read)
        {
            var differences = new List<string>();
            if (!saved.Dimensions.SequenceEqual(read.Dimensions) || saved.ChannelCount != read.ChannelCount) differences.Add("geometry");
            if (saved.SampleFormat != read.SampleFormat) differences.Add("sample format");
            if (saved.ColorSpace != read.ColorSpace) differences.Add("color space");
            if (saved.FitsKeywords.Count != read.FitsKeywords.Count) differences.Add("FITS keywords");
            if ((saved.ColorFilterArray is null) != (read.ColorFilterArray is null)) differences.Add("ColorFilterArray");
            if ((saved.Resolution is null) != (read.Resolution is null)) differences.Add("Resolution");
            if ((saved.DisplayFunction is null) != (read.DisplayFunction is null)) differences.Add("DisplayFunction");
            if ((saved.RgbWorkingSpace is null) != (read.RgbWorkingSpace is null)) differences.Add("RGBWorkingSpace");
            if ((saved.IccProfile is null) != (read.IccProfile is null) || saved.IccProfile?.Length != read.IccProfile?.Length) differences.Add("ICCProfile");
            if ((saved.Thumbnail is null) != (read.Thumbnail is null)
                || (saved.Thumbnail is { } a && read.Thumbnail is { } b && (a.Width, a.Height, a.ChannelCount, a.SampleFormat) != (b.Width, b.Height, b.ChannelCount, b.SampleFormat)))
                differences.Add("Thumbnail");
            if (saved.ColorFilterArray != read.ColorFilterArray || saved.Resolution != read.Resolution) differences.Add("CFA or resolution values");
            // The bounds are not compared: a save gives a floating point image without bounds the default ones, 0:1.
            if (saved.Id != read.Id || saved.Orientation != read.Orientation || saved.ImageType != read.ImageType)
                differences.Add("attributes");
            // An unknown element is written back, or left out with the elements of its kind that follow it: never added.
            if (read.UnknownElements.Count > saved.UnknownElements.Count) differences.Add("unknown elements added");
            if (differences.Count > 0)
                Report(FindingKind.Inconsistent, $"image changes after save|{string.Join(",", differences)}", $"Image {index}: {string.Join(", ", differences)} differ.");
        }

        private void CompareProperties(string what, XisfPropertyCollection saved, XisfPropertyCollection read)
        {
            if (saved.Count != read.Count)
            {
                Report(FindingKind.Inconsistent, $"{what} count after save", $"{saved.Count} saved, {read.Count} read back.");
                return;
            }
            for (int i = 0; i < saved.Count; i++)
            {
                var (a, b) = (saved[i], read[i]);
                if (a.Id != b.Id || a.Type != b.Type || !SameValue(a.Value, b.Value))
                    Report(FindingKind.Inconsistent, $"{what} change after save", $"'{a.Id}' ({a.TypeName}) = {a.Value}, read back '{b.Id}' ({b.TypeName}) = {b.Value}.");
            }
        }

        private static bool SameValue(object a, object b)
        {
            if (a is XisfTable t && b is XisfTable u)
            {
                if (t.RowCount != u.RowCount || t.ColumnCount != u.ColumnCount || t.Caption != u.Caption) return false;
                for (int row = 0; row < t.RowCount; row++)
                    for (int column = 0; column < t.ColumnCount; column++)
                        if (!SameValue(t[row, column], u[row, column])) return false;
                return true;
            }
            // A NaN is a NaN: its sign and payload need not survive a save (a value attribute writes it "NaN").
            if (a is XisfFloat128 p && b is XisfFloat128 q) return p.IsNaN && q.IsNaN || p == q;
            if (a is XisfComplex128 c && b is XisfComplex128 d) return SameValue(c.Real, d.Real) && SameValue(c.Imaginary, d.Imaginary);
            if (a is Array x && b is Array y)
                return x.Rank == y.Rank && x.Length == y.Length && StructuralComparisons.StructuralEqualityComparer.Equals(Flatten(x), Flatten(y));
            return Equals(a, b);
        }

        private static object[] Flatten(Array array)
        {
            var items = new object[array.Length];
            int i = 0;
            foreach (object? item in array) items[i++] = item!;
            return items;
        }

        private void SaveDistributed(XisfFile file)
        {
            string header = Path.Combine(harness.SaveDirectory, "copy.xish");
            bool saved = false;
            Guard("SaveDistributed", () =>
            {
                file.SaveDistributed(header, new XisfWriteOptions { MaxInlineBlockSize = 0 }, XisfSaveMode.Overwrite, Token);
                saved = true;
            });
            string[] names = Directory.GetFiles(harness.SaveDirectory).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;
            if (saved ? !names.SequenceEqual(["copy.xisb", "copy.xish"]) : names.Length > 0)
                Report(FindingKind.FileSystem, "SaveDistributed leaves other files", string.Join(", ", names));
            if (!saved) return;
            try
            {
                using var again = XisfFile.Read(header, Reread);
                if (again.Images.Count != file.Images.Count) Report(FindingKind.Inconsistent, "distributed image count", "");
            }
            catch (Exception e)
            {
                Report(FindingKind.Inconsistent, $"saved unit unreadable|{e.GetType().Name}|{Frames(e)}", e.ToString());
            }
        }
    }
}

/// <summary>A stream that can only be read forward, as a network stream.</summary>
public sealed class ForwardOnlyStream(Stream inner) : Stream
{
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, Math.Min(count, 1000));
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Disposes the certificates of a collection.</summary>
internal sealed class CertificateCollection(System.Security.Cryptography.X509Certificates.X509Certificate2Collection certificates) : IDisposable
{
    public void Dispose()
    {
        foreach (var certificate in certificates) certificate.Dispose();
    }
}
