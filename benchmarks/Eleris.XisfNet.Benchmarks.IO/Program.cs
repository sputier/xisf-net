using BenchmarkDotNet.Running;

// Run everything:              dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks.IO -- --filter "*"
// Pick a class:                dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks.IO -- --filter "*ReadBenchmarks*"
// Quick, less accurate run:    add  --job short
// Peak memory, one process per operation; only those whose name holds every word given:
//                              dotnet run -c Release --project benchmarks/Eleris.XisfNet.Benchmarks.IO -- --peak [read] [Rgb32]
if (args is ["--peak", .. var filters]) return PeakMemory.RunAll(filters);
if (args is ["--peak-one", var scenario]) return PeakMemory.RunOne(scenario);
BenchmarkSwitcher.FromAssembly(typeof(PeakMemory).Assembly).Run(args);
return 0;
