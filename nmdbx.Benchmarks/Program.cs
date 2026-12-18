using BenchmarkDotNet.Running;

// Pick benchmarks with --filter, e.g. "dotnet run -c Release -- --filter *PointRead*", or choose from the menu.
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
