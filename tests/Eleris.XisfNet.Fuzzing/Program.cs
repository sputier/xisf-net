using System.Diagnostics;
using System.Globalization;
using Eleris.XisfNet;
using Eleris.XisfNet.Fuzzing;

// The fuzzer of the reader (issue #29). Commands:
//   campaign --out DIR [--workers N] [--minutes M] [--seed S] [--corpus DIR]   several worker processes, restarted after a hang or a crash
//   run --out DIR [--seed S] [--count N] [--minutes M] [--start I] [--corpus DIR]  one process (what a worker runs)
//   repro PATH [--variant V]          runs a recorded input (a file or a folder) and prints the findings
//   minimize FINDING-FOLDER [--minutes M]   shrinks the input of a finding, written to FINDING-FOLDER/minimized
//   seeds --out DIR                   writes the seed corpus
// Exit status: 0 when nothing was found, 1 when something was, 3 after a hang (the worker cannot stop the hung thread).

PowerThrottling.Disable();
var arguments = new Arguments(args);
string corpus = arguments.Get("corpus") ?? Path.Combine(AppContext.BaseDirectory, "Corpus");
switch (arguments.Command)
{
    case "campaign": return Campaign.Run(arguments, corpus);
    case "run": return Worker(arguments, corpus);
    case "repro": return Repro(arguments, corpus);
    case "minimize": return Minimize(arguments, corpus);
    case "selftest":
    {
        // Every seed, read every way: none may show a finding, or the oracle (or the seed) is wrong.
        using var engine = new Engine(Path.Combine(Path.GetTempPath(), "xisfnet-fuzz-selftest-" + Environment.ProcessId), corpus);
        int found = 0;
        foreach (var (name, input) in engine.SeedList)
        {
            // A seed must be a valid file: one the library refuses tests only the first check of the reader.
            string folder = Path.Combine(engine.Harness.SaveDirectory, "seed");
            input.Save(folder);
            try
            {
                using var file = XisfFile.Read(Path.Combine(folder, input.MainName));
                foreach (var image in file.Images) _ = image.ToString();
            }
            catch (XisfException e) when (!name.StartsWith("regressions/", StringComparison.Ordinal))
            {
                // The inputs of past findings may be invalid on purpose; the other seeds may not.
                found++;
                Console.WriteLine($"--- {name} is refused: {e.Message}");
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        foreach (var (name, input) in engine.SeedList)
            foreach (var variant in AllVariants(input).Where((_, i) => i % 9 == 0))
                foreach (var finding in engine.Run(input, variant, out _))
                {
                    found++;
                    Console.WriteLine($"--- {name} {Engine.Format(variant)}\n{finding}\n");
                }
        Console.WriteLine($"{engine.SeedList.Count} seeds, {found} finding(s).");
        return found > 0 ? 1 : 0;
    }
    case "signed-seeds":
    {
        // The signed seeds of Corpus/signed: written once with fresh keys (the keys change at each run, so the files are committed).
        string output = arguments.Require("out");
        Directory.CreateDirectory(output);
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        using var ecdsa = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        foreach (var (name, key) in new (string, System.Security.Cryptography.AsymmetricAlgorithm)[] { ("signed-rsa.xisf", rsa), ("signed-ecdsa.xisf", ecdsa) })
        {
            var file = new XisfFile();
            var image = XisfImage.Create<ushort>(Enumerable.Range(0, 6 * 4).Select(i => (ushort)(i * 100)).ToArray(), 6, 4);
            image.Properties.Set("Observation:Object:Name", "M 42");
            file.Images.Add(image);
            file.Properties.Set("Fuzz:Note", "signed seed");
            file.Save(Path.Combine(output, name), new XisfWriteOptions { MaxInlineBlockSize = 0, Signing = new XisfSigningOptions(key) });
        }
        return 0;
    }
    case "compact":
    {
        // Removes the zeros that pad the header of a file (the minimiser keeps the length of the header while it works).
        string path = arguments.Positional ?? throw new ArgumentException("compact needs a file.");
        if (XisfLayout.Compact(File.ReadAllBytes(path)) is { } compact) File.WriteAllBytes(path, compact);
        return 0;
    }
    case "seeds":
    {
        string output = arguments.Require("out");
        foreach (var (name, input) in Seeds.All(corpus)) input.Save(Path.Combine(output, name.Replace('/', '_')));
        return 0;
    }
    default:
        Console.Error.WriteLine("Commands: campaign, run, repro, minimize, seeds (see Program.cs).");
        return 2;
}

static int Worker(Arguments arguments, string corpus)
{
    string output = Path.GetFullPath(arguments.Require("out"));
    int seed = arguments.Int("seed", 1);
    long start = arguments.Long("start", 0);
    long count = arguments.Long("count", long.MaxValue);
    var deadline = arguments.Get("minutes") is null ? DateTime.MaxValue : DateTime.UtcNow + TimeSpan.FromMinutes(arguments.Double("minutes", 0));
    string work = Path.Combine(output, "work", seed.ToString(CultureInfo.InvariantCulture));
    // The harness watches its own directory for changes: the logs of the worker are written beside it, not in it.
    Directory.CreateDirectory(work);
    using var engine = new Engine(Path.Combine(work, "harness"), corpus);
    var store = new FindingStore(Path.Combine(output, "findings"));
    // The supervisor reads the iteration in progress from this file when the process dies.
    using var progress = new FileStream(Path.Combine(work, "progress"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
    var buffer = new byte[64];
    int found = 0;
    long done = 0;
    var clock = Stopwatch.StartNew();
    // A worker of a campaign stops with its supervisor.
    Process? parent = arguments.Get("parent") is { } pid ? Process.GetProcessById(int.Parse(pid, CultureInfo.InvariantCulture)) : null;
    for (long i = start; i - start < count && DateTime.UtcNow < deadline; i++)
    {
        if (parent is not null && i % 256 == 0 && parent.HasExited) break;
        int length = System.Text.Encoding.ASCII.GetBytes(FormattableString.Invariant($"{i} {done}\n"), buffer);
        progress.Position = 0;
        progress.Write(buffer, 0, length);
        progress.Flush();

        var (input, variant, _) = engine.Generate(seed, i);
        var findings = engine.Run(input, variant, out bool hung);
        done++;
        foreach (var finding in findings)
        {
            found++;
            if (store.Record(finding, input, variant, seed, i)) Console.WriteLine($"[seed {seed} #{i}] new {finding.Kind}: {finding.Signature}");
        }
        if (hung)
        {
            Console.Out.Flush();
            Environment.Exit(3);
        }
    }
    Console.WriteLine(FormattableString.Invariant($"seed {seed}: {done} inputs in {clock.Elapsed.TotalSeconds:F0} s, {found} findings"));
    foreach (string line in Statistics.Maxima()) Console.WriteLine(line);
    if (arguments.Get("stats") is not null)
        foreach (var (what, n) in Statistics.Snapshot().Take(int.Parse(arguments.Get("stats")!, CultureInfo.InvariantCulture)))
            Console.WriteLine(FormattableString.Invariant($"{n,8} {what}"));
    return found > 0 ? 1 : 0;
}

static int Repro(Arguments arguments, string corpus)
{
    string path = arguments.Positional ?? throw new ArgumentException("repro needs a path.");
    string folder = Directory.Exists(path) && File.Exists(Path.Combine(path, "finding.txt")) ? path : "";
    var input = FuzzInput.Load(folder.Length > 0 ? Path.Combine(folder, "input") : path);
    var variants = arguments.Get("variant") is { } v ? [Engine.ParseVariant(v)]
        : folder.Length > 0 ? [FindingStore.Describe(Path.Combine(folder, "finding.txt")).Variant]
        : AllVariants(input);
    using var engine = new Engine(Path.Combine(Path.GetTempPath(), "xisfnet-fuzz-repro-" + Environment.ProcessId), corpus);
    int found = 0;
    foreach (var variant in variants)
    {
        foreach (var finding in engine.Run(input, variant, out _))
        {
            found++;
            Console.WriteLine($"--- {Engine.Format(variant)}\n{finding}\n");
        }
    }
    Console.WriteLine($"{found} finding(s).");
    return found > 0 ? 1 : 0;
}

static IEnumerable<Variant> AllVariants(FuzzInput input)
{
    for (int bits = 0; bits < 512; bits++)
    {
        if ((bits & 8) != 0) continue; // Cancelled: only on demand
        var v = new Variant((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, false, (bits & 16) != 0, (bits & 32) != 0, (bits & 64) != 0, (bits & 128) != 0,
            (bits & 256) != 0);
        if (input.IsDistributed && !v.FromPath) continue;
        yield return v;
    }
}

static int Minimize(Arguments arguments, string corpus)
{
    string folder = arguments.Positional ?? throw new ArgumentException("minimize needs the folder of a finding.");
    var (kind, signature, variant) = FindingStore.Describe(Path.Combine(folder, "finding.txt"));
    var input = FuzzInput.Load(Path.Combine(folder, "input"));
    using var engine = new Engine(Path.Combine(Path.GetTempPath(), "xisfnet-fuzz-min-" + Environment.ProcessId), corpus);
    if (kind == FindingKind.Hang) Engine.Timeout = TimeSpan.FromSeconds(arguments.Double("timeout", 10));
    // The frames of a signature move with inlining from one build to the next: the kind and the rest of the signature identify the bug.
    static string Stem(string s) => s.Contains('|') ? s[..s.LastIndexOf('|')] : s;
    bool Fails(FuzzInput candidate) =>
        engine.Run(candidate, variant, out _).Any(f => f.Kind == kind && (kind == FindingKind.Hang || Stem(f.Signature) == Stem(signature)));
    var minimizer = new Minimizer(Fails, TimeSpan.FromMinutes(arguments.Double("minutes", 5)));
    var result = minimizer.Minimize(input);
    string output = Path.Combine(folder, "minimized");
    if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
    result.Save(output);
    Console.WriteLine($"{input} -> {result}, in {output}");
    return 0;
}

/// <summary>The command line: a command, an optional path, and <c>--name value</c> options.</summary>
internal sealed class Arguments
{
    private readonly Dictionary<string, string> _options = new(StringComparer.Ordinal);

    public Arguments(string[] args)
    {
        Command = args.Length > 0 ? args[0] : "";
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length) _options[args[i][2..]] = args[++i];
            else Positional ??= args[i];
        }
    }

    public string Command { get; }

    public string? Positional { get; }

    public string? Get(string name) => _options.GetValueOrDefault(name);

    public string Require(string name) => Get(name) ?? throw new ArgumentException($"--{name} is required.");

    public int Int(string name, int fallback) => Get(name) is { } v ? int.Parse(v, CultureInfo.InvariantCulture) : fallback;

    public long Long(string name, long fallback) => Get(name) is { } v ? long.Parse(v, CultureInfo.InvariantCulture) : fallback;

    public double Double(string name, double fallback) => Get(name) is { } v ? double.Parse(v, CultureInfo.InvariantCulture) : fallback;
}

/// <summary>
/// Runs worker processes, each on its own seed, until the time is up. A worker that dies (a hang it reported, a crash) is restarted
/// after the input that killed it; a crash is recorded as a finding, its input generated again from the seed and the iteration.
/// </summary>
internal static class Campaign
{
    public static int Run(Arguments arguments, string corpus)
    {
        string output = Path.GetFullPath(arguments.Require("out"));
        int workers = arguments.Int("workers", Math.Max(1, Environment.ProcessorCount - 1));
        int firstSeed = arguments.Int("seed", 1);
        var end = DateTime.UtcNow + TimeSpan.FromMinutes(arguments.Double("minutes", 60));
        Directory.CreateDirectory(output);
        string log = Path.Combine(output, "campaign.log");
        var store = new FindingStore(Path.Combine(output, "findings"));

        var processes = new Process?[workers];
        var starts = new long[workers];
        var executed = new long[workers];
        var started = DateTime.UtcNow;
        int restarts = 0;
        var killed = new HashSet<int>();
        var lastStatus = DateTime.UtcNow;
        while (true)
        {
            bool timeUp = DateTime.UtcNow >= end;
            for (int w = 0; w < workers; w++)
            {
                int seed = firstSeed + w;
                var process = processes[w];
                if (process is { HasExited: false })
                {
                    // A bug that holds gigabytes must stop its worker, not exhaust the machine (a GC heap limit would slow the workers
                    // tenfold): the worker is killed, and the input recorded as a finding of memory, to triage (the default limits
                    // allow arrays of 2 GB).
                    try
                    {
                        process.Refresh();
                        if (process.WorkingSet64 > MaxWorkingSet)
                        {
                            killed.Add(process.Id);
                            process.Kill();
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        // It exited in the meantime: the next round handles it.
                    }
                    continue;
                }
                if (process is not null)
                {
                    Finish(process);
                    var (iteration, done) = Progress(output, seed);
                    executed[w] += done;
                    if (process.ExitCode is not (0 or 1))
                    {
                        restarts++;
                        if (process.ExitCode != 3)
                        {
                            try
                            {
                                RecordCrash(output, corpus, store, seed, iteration, process.ExitCode, killed.Remove(process.Id));
                            }
                            catch (Exception e)
                            {
                                File.AppendAllText(log, $"Crash of seed {seed} at {iteration} not recorded: {e}{Environment.NewLine}");
                            }
                        }
                        else executed[w]++;
                        starts[w] = iteration + 1;
                    }
                    else
                    {
                        // Finished in time: nothing more for this worker.
                        process.Dispose();
                        processes[w] = null;
                        starts[w] = -1;
                        continue;
                    }
                    process.Dispose();
                    processes[w] = null;
                }
                if (timeUp || starts[w] < 0) continue;
                double minutes = Math.Max(0.05, (end - DateTime.UtcNow).TotalMinutes);
                processes[w] = Start(output, corpus, seed, starts[w], minutes);
            }
            if (processes.All(p => p is null) && (timeUp || starts.All(s => s < 0))) break;
            Thread.Sleep(500);
            if (DateTime.UtcNow - lastStatus > TimeSpan.FromMinutes(1))
            {
                lastStatus = DateTime.UtcNow;
                WriteStatus(log, output, firstSeed, processes, executed, started, restarts);
            }
        }
        WriteStatus(log, output, firstSeed, processes, executed, started, restarts);
        return Directory.Exists(store.Directory) && Directory.GetDirectories(store.Directory).Length > 0 ? 1 : 0;
    }

    private static Process Start(string output, string corpus, int seed, long start, double minutes)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (string a in new[] { "run", "--out", output, "--corpus", corpus, "--seed", seed.ToString(CultureInfo.InvariantCulture),
                     "--start", start.ToString(CultureInfo.InvariantCulture), "--minutes", minutes.ToString("R", CultureInfo.InvariantCulture),
                     "--parent", Environment.ProcessId.ToString(CultureInfo.InvariantCulture) })
            info.ArgumentList.Add(a);
        var process = Process.Start(info)!;
        string stdout = Path.Combine(output, "work", seed.ToString(CultureInfo.InvariantCulture), "stdout.txt");
        string stderr = Path.Combine(output, "work", seed.ToString(CultureInfo.InvariantCulture), "stderr.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(stdout)!);
        var outWriter = new StreamWriter(new FileStream(stdout, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
        var errWriter = new StreamWriter(new FileStream(stderr, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (outWriter) outWriter.WriteLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (errWriter) errWriter.WriteLine(e.Data); };
        Writers[process] = (outWriter, errWriter);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    private const long MaxWorkingSet = 4L << 30;

    /// <summary>The log files of each worker, closed once it has exited and its output is read through.</summary>
    private static readonly Dictionary<Process, (StreamWriter Out, StreamWriter Error)> Writers = [];

    private static void Finish(Process process)
    {
        // Without an argument, waits for the redirected output to be read to its end too.
        process.WaitForExit();
        if (!Writers.Remove(process, out var writers)) return;
        lock (writers.Out) writers.Out.Dispose();
        lock (writers.Error) writers.Error.Dispose();
    }

    private static (long Iteration, long Done) Progress(string output, int seed)
    {
        string file = Path.Combine(output, "work", seed.ToString(CultureInfo.InvariantCulture), "progress");
        if (!File.Exists(file)) return (0, 0);
        // The worker keeps the file open for writing.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        string[] parts = new StreamReader(stream).ReadToEnd().Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? (long.Parse(parts[0], CultureInfo.InvariantCulture), long.Parse(parts[1], CultureInfo.InvariantCulture)) : (0, 0);
    }

    private static void RecordCrash(string output, string corpus, FindingStore store, int seed, long iteration, int exitCode, bool killedForMemory)
    {
        string stderr = Path.Combine(output, "work", seed.ToString(CultureInfo.InvariantCulture), "stderr.txt");
        string tail = "";
        try
        {
            string text = File.ReadAllText(stderr);
            tail = text.Length > 4000 ? text[..4000] : text;
        }
        catch (IOException)
        {
        }
        using var engine = new Engine(Path.Combine(output, "work", "crash-" + seed.ToString(CultureInfo.InvariantCulture)), corpus);
        var (input, variant, _) = engine.Generate(seed, iteration);
        string first = tail.Split('\n').FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
        var finding = killedForMemory
            ? new Finding(FindingKind.Memory, "working set > 4 GiB", $"The worker held more than {MaxWorkingSet >> 30} GiB and was stopped.")
            : new Finding(FindingKind.Crash, $"exit {exitCode}|{first}", tail);
        store.Record(finding, input, variant, seed, iteration);
    }

    private static void WriteStatus(string log, string output, int firstSeed, Process?[] processes, long[] executed, DateTime started, int restarts)
    {
        long running = 0;
        // The inputs of the workers still running; those of the ended ones are already in executed.
        for (int w = 0; w < processes.Length; w++)
            if (processes[w] is not null) running += Progress(output, firstSeed + w).Done;
        long total = executed.Sum() + running;
        string findings = Path.Combine(output, "findings");
        int distinct = Directory.Exists(findings) ? Directory.GetDirectories(findings).Length : 0;
        double hours = (DateTime.UtcNow - started).TotalHours;
        string line = FormattableString.Invariant(
            $"{DateTime.UtcNow:O} {hours:F2} h, {total} inputs ({total / Math.Max(1, (DateTime.UtcNow - started).TotalSeconds):F0}/s), {distinct} distinct findings, {restarts} restarts");
        File.AppendAllText(log, line + Environment.NewLine);
        Console.WriteLine(line);
    }
}

/// <summary>
/// Windows slows down the processes it takes for background work (EcoQoS): a campaign started from a service or a detached shell would
/// run several times slower. Its processes ask not to be throttled.
/// </summary>
internal static partial class PowerThrottling
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct State
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    private const int ProcessPowerThrottlingClass = 4;
    private const uint ExecutionSpeed = 1;

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(IntPtr process, int informationClass, ref State information, uint size);

    public static void Disable()
    {
        if (!OperatingSystem.IsWindows()) return;
        var state = new State { Version = 1, ControlMask = ExecutionSpeed, StateMask = 0 };
        SetProcessInformation(Process.GetCurrentProcess().Handle, ProcessPowerThrottlingClass, ref state,
            (uint)System.Runtime.InteropServices.Marshal.SizeOf<State>());
    }
}
