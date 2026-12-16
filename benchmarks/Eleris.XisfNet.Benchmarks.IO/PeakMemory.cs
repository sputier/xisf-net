using System.Diagnostics;
using Eleris.XisfNet;

/// <summary>
/// Measures the memory an operation needs at its peak, which BenchmarkDotNet does not report: each operation runs once in a fresh
/// process, after its inputs are ready, while a thread samples the working set every millisecond. The figure is the highest working set
/// seen during the operation minus the working set just before it; the time and the managed bytes allocated are those of that one run.
/// </summary>
public static class PeakMemory
{
    /// <summary>The operations, by name: <c>name:set:codec:checksum</c> for the synthetic files, <c>name</c> for the real one.</summary>
    public static readonly string[] Operations =
    [
        "open-pixels", "read", "read-async", "open-channel", "open-rows", "open-bands", "open-bands-async", "save", "save-async", "save-distributed", "copy",
    ];

    public static readonly string[] RealOperations = ["real-open", "real-open-pixels", "real-read", "real-copy"];

    /// <summary>Runs every operation on every file, each in its own process, and prints a Markdown table.</summary>
    public static int RunAll(string[] filters)
    {
        var scenarios = new List<string>();
        foreach (string op in Operations)
            foreach (var set in Enum.GetValues<DataSet>())
                foreach (var codec in Enum.GetValues<Codec>())
                    foreach (bool sum in new[] { false, true })
                        scenarios.Add($"{op}:{set}:{codec}:{(sum ? "sha1" : "nosum")}");
        if (BenchmarkData.Sample is not null) scenarios.AddRange(RealOperations);
        scenarios = scenarios.Where(s => filters.All(f => s.Contains(f, StringComparison.OrdinalIgnoreCase))).ToList();

        // The files are written once, before anything is measured.
        foreach (string s in scenarios)
            if (s.Split(':') is [_, var set, var codec, var sum])
                BenchmarkData.SyntheticFile(Enum.Parse<DataSet>(set), Enum.Parse<Codec>(codec), sum == "sha1");

        Console.WriteLine("| Operation | Time (ms) | Allocated (MB) | Peak working set added (MB) |");
        Console.WriteLine("|---|---:|---:|---:|");
        foreach (string s in scenarios)
        {
            var info = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardOutput = true, UseShellExecute = false };
            if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!) == "dotnet") info.ArgumentList.Add(typeof(PeakMemory).Assembly.Location);
            info.ArgumentList.Add("--peak-one");
            info.ArgumentList.Add(s);
            using var process = Process.Start(info)!;
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            Console.WriteLine(process.ExitCode == 0 ? output : $"| {s} | failed ({process.ExitCode}) | | |");
        }
        return 0;
    }

    /// <summary>Runs one operation in this process and prints its row of the table.</summary>
    public static int RunOne(string scenario)
    {
        string[] parts = scenario.Split(':');
        Func<object?> operation = Prepare(parts);

        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        long before = process.WorkingSet64, peak = before;
        bool done = false;
        var sampler = new Thread(() =>
        {
            using var self = Process.GetCurrentProcess();
            while (!Volatile.Read(ref done))
            {
                self.Refresh();
                peak = Math.Max(peak, self.WorkingSet64);
                Thread.Sleep(1);
            }
        }) { IsBackground = true, Priority = ThreadPriority.Highest };
        sampler.Start();

        long allocated = GC.GetTotalAllocatedBytes(precise: true);
        var watch = Stopwatch.StartNew();
        object? result = operation();
        watch.Stop();
        allocated = GC.GetTotalAllocatedBytes(precise: true) - allocated;
        process.Refresh();
        peak = Math.Max(peak, process.WorkingSet64);
        Volatile.Write(ref done, true);
        sampler.Join();
        GC.KeepAlive(result);

        Console.WriteLine($"| {scenario} | {watch.Elapsed.TotalMilliseconds:F0} | {allocated / 1e6:F0} | {(peak - before) / 1e6:F0} |");
        return 0;
    }

    private static Func<object?> Prepare(string[] parts)
    {
        string op = parts[0];
        if (parts.Length == 1)
        {
            string sample = BenchmarkData.Sample ?? throw new InvalidOperationException("XISFNET_BENCH_SAMPLE is not set.");
            string target = BenchmarkData.TempFile();
            return op switch
            {
                "real-open" => () => { using var f = XisfFile.Open(sample); return f.HeaderSize; },
                "real-open-pixels" => () =>
                {
                    using var f = XisfFile.Open(sample);
                    return f.Images.Select(i => i.ReadPixels<float>()).ToList();
                },
                "real-read" => () => XisfFile.Read(sample),
                "real-copy" => () =>
                {
                    using (var f = XisfFile.Open(sample)) f.Save(target);
                    BenchmarkData.Delete(target);
                    return null;
                },
                _ => throw new ArgumentException(op),
            };
        }

        var set = Enum.Parse<DataSet>(parts[1]);
        var codec = Enum.Parse<Codec>(parts[2]);
        bool sum = parts[3] == "sha1";
        string path = BenchmarkData.SyntheticFile(set, codec, sum);
        int channel = BenchmarkData.Geometry(set).Channels - 1;
        bool u16 = set == DataSet.Mono16;
        string output = BenchmarkData.TempFile();
        var options = BenchmarkData.WriteOptions(codec, sum);
        switch (op)
        {
            case "open-pixels":
                return () => { using var f = XisfFile.Open(path); return u16 ? f.Images[0].ReadPixels<ushort>() : f.Images[0].ReadPixels<float>(); };
            case "read":
                return () => XisfFile.Read(path);
            case "read-async":
                return () => XisfFile.ReadAsync(path).GetAwaiter().GetResult();
            case "open-channel":
                return () => { using var f = XisfFile.Open(path); return u16 ? f.Images[0].ReadChannel<ushort>(channel) : f.Images[0].ReadChannel<float>(channel); };
            case "open-rows":
                return () =>
                {
                    using var f = XisfFile.Open(path);
                    return u16 ? f.Images[0].ReadRows<ushort>(channel, 1000, 256) : f.Images[0].ReadRows<float>(channel, 1000, 256);
                };
            case "open-bands":
                // The whole channel, band by band: 256 rows at a time, the way a viewer or a stacker reads a large image.
                return () =>
                {
                    using var f = XisfFile.Open(path);
                    var image = f.Images[0];
                    long total = 0;
                    for (long row = 0; row < image.RowCount; row += 256)
                    {
                        int rows = (int)Math.Min(256, image.RowCount - row);
                        total += u16 ? image.ReadRows<ushort>(channel, row, rows).Length : image.ReadRows<float>(channel, row, rows).Length;
                    }
                    return total;
                };
            case "open-bands-async":
                return () =>
                {
                    using var f = XisfFile.Open(path);
                    var image = f.Images[0];
                    long total = 0;
                    for (long row = 0; row < image.RowCount; row += 256)
                    {
                        int rows = (int)Math.Min(256, image.RowCount - row);
                        total += u16
                            ? image.ReadRowsAsync<ushort>(channel, row, rows).GetAwaiter().GetResult().Length
                            : image.ReadRowsAsync<float>(channel, row, rows).GetAwaiter().GetResult().Length;
                    }
                    return total;
                };
            case "copy":
                return () =>
                {
                    using (var f = XisfFile.Open(path)) f.Save(output, options);
                    BenchmarkData.Delete(output);
                    return null;
                };
        }

        // The saves start from the image in memory, read from the uncompressed file: what is measured is the save alone.
        var file = XisfFile.Read(BenchmarkData.SyntheticFile(set, Codec.None, false));
        return op switch
        {
            "save" => () => { file.Save(output, options); BenchmarkData.Delete(output); return file; },
            "save-async" => () => { file.SaveAsync(output, options).GetAwaiter().GetResult(); BenchmarkData.Delete(output); return file; },
            "save-distributed" => () =>
            {
                file.SaveDistributed(Path.ChangeExtension(output, ".xish"), options);
                BenchmarkData.Delete(Path.ChangeExtension(output, ".xish"));
                return file;
            },
            _ => throw new ArgumentException(op),
        };
    }
}
