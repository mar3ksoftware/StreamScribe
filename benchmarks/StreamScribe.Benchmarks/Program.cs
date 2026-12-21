using BenchmarkDotNet.Running;

namespace StreamScribe.Benchmarks;

/// <summary>Entry point: runs the StreamScribe micro-benchmarks (see README.md).</summary>
internal static class Program
{
    private static void Main(string[] args) => BenchmarkRunner.Run<StreamScribeBenchmarks>();
}
