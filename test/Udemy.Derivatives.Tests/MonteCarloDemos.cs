using System.Buffers;
using System.Diagnostics;
using System.Numerics.Tensors;
using FluentAssertions;
using ILGPU;
using ILGPU.Runtime;
using MathNet.Numerics.Distributions;

namespace Udemy.Derivatives.Tests;

[Trait("Category", "Unit")]
public class MonteCarloDemos(ITestOutputHelper output)
{
    [Fact]
    public void Pi_DistanceFromCenter_Sequential()
    {
        const double side = 5;
        const double squaredRadius = side * side / 4;
        const double centerX = side / 2, centerY = side / 2;

        const int attempts = 10_000;
        var within = 0;

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var sampleX = ContinuousUniform.Sample(0, side);
            var sampleY = ContinuousUniform.Sample(0, side);

            var squaredDistance = (sampleX - centerX) * (sampleX - centerX) 
                                + (sampleY - centerY) * (sampleY - centerY);

            if (squaredDistance <= squaredRadius)
                within++;
        }

        var pi = within * 1.0 / attempts * 4;//pi * r^2 / side ^2 = pi/4 => *4 to get pi

        pi.Should().BeApproximately(3.14159265, 3/Math.Sqrt(attempts));
    }

    [Fact]
    public void Pi_DistanceFromCenter_Parallel()
    {
        const double side = 5;
        const double squaredRadius = side * side / 4;
        const double centerX = side / 2, centerY = side / 2;

        const long attempts = 1_000_000_000;
        long within = 0;

        Parallel.For(0, attempts, new ParallelOptions() { MaxDegreeOfParallelism = Environment.ProcessorCount - 1 },
            attempt =>
            {
                var centeredSampleX = ContinuousUniform.Sample(0, side) - centerX;
                var centeredSampleY = ContinuousUniform.Sample(0, side) - centerY;

                var squaredDistance = centeredSampleX * centeredSampleX 
                                    + centeredSampleY * centeredSampleY;

                if (squaredDistance <= squaredRadius)
                    Interlocked.Increment(ref within);
            });

        var pi = within * 1.0 / attempts * 4;//pi * r^2 / side ^2 = pi/4 => *4 to get pi

        pi.Should().BeApproximately(3.14159265, 2/Math.Sqrt(attempts));
    }

    [Fact]
    public void Pi_DistanceFromCenter_ParallelChunks()
    {
        const double side = 5;
        const double squaredRadius = side * side / 4;
        const double centerX = side / 2, centerY = side / 2;

        const long attempts = 10_000_000_000;
        long chunk = (long)Math.Sqrt(attempts);
        long within = 0;
        long total = 0;

        Parallel.For(0, chunk, new ParallelOptions() { MaxDegreeOfParallelism = Environment.ProcessorCount - 1 },
            attempt =>
            {
                var withinChunk = 0;
                for (int i = 0; i < chunk; i++)
                {
                    var centeredSampleX = ContinuousUniform.Sample(0, side) - centerX;
                    var centeredSampleY = ContinuousUniform.Sample(0, side) - centerY;

                    var squaredDistance = centeredSampleX * centeredSampleX
                                          + centeredSampleY * centeredSampleY;

                    if (squaredDistance <= squaredRadius)
                        withinChunk++;
                }
                
                Interlocked.Add(ref within, withinChunk);
                Interlocked.Add(ref total, chunk);
            });

        var pi = within * 1.0 / total * 4;//pi * r^2 / side ^2 = pi/4 => *4 to get pi
        pi.Should().BeApproximately(3.14159265, 5.0/chunk);
        output.WriteLine($"attempts {total} within {within} estimated {pi:N10} error {pi - Math.PI:N10}");
    }

    [Fact]
    public void Pi_DistanceFromCenter_Gpu()
    {
        const float side = 5f;
        const float squaredRadius = side * side / 4f;
        const float centerX = side / 2f, centerY = side / 2f;

        const int numThreads = 250_000;
        const int samplesPerThreadPerBatch = 10_000;
        const int batches = 4; // 10^10 total trials, split into batches below Windows 2s TDR timeout
        const long totalAttempts = (long)numThreads * samplesPerThreadPerBatch * batches;

        using var context = Context.CreateDefault();
        var device = context.Devices.FirstOrDefault(d => d.AcceleratorType == AcceleratorType.Cuda)
                     ?? context.GetPreferredDevice(preferCPU: false);
        using var accelerator = device.CreateAccelerator(context);

        var kernel = accelerator.LoadAutoGroupedStreamKernel<
            Index1D, ArrayView<long>, int, ulong, float, float, float, float>(PiDistanceKernel);

        using var gpuCounts = accelerator.Allocate1D<long>(numThreads);
        gpuCounts.MemSetToZero();

        var sw = Stopwatch.StartNew();
        for (var batch = 0; batch < batches; batch++)
        {
            var batchStartSample = (ulong)batch * (ulong)numThreads * (ulong)samplesPerThreadPerBatch;
            kernel(numThreads, gpuCounts.View, samplesPerThreadPerBatch, batchStartSample, side, centerX, centerY, squaredRadius);
            accelerator.Synchronize();
        }
        var hostCounts = gpuCounts.GetAsArray1D();
        sw.Stop();

        long within = 0;
        for (var i = 0; i < hostCounts.Length; i++)
            within += hostCounts[i];

        var pi = within * 4.0 / totalAttempts;
        var stdErr = Math.Sqrt(Math.PI * (4.0 - Math.PI) / totalAttempts);

        output.WriteLine(
            $"GPU: {accelerator.Name} ({accelerator.AcceleratorType}) | attempts {totalAttempts:N0} | " +
            $"elapsed {sw.Elapsed.TotalMilliseconds:F1} ms | estimated {pi:N10} | error {pi - Math.PI:N10}");

        pi.Should().BeApproximately(Math.PI, 5.0 * stdErr);
    }

    private static void PiDistanceKernel(
        Index1D index,
        ArrayView<long> counts,
        int iterations,
        ulong batchStartSample,
        float side,
        float centerX,
        float centerY,
        float squaredRadius)
    {
        const ulong gamma = 0x9E3779B97F4A7C15UL;
        const float inv24 = 1.0f / (1 << 24);

        ulong sampleIndex = batchStartSample + (ulong)index.X * (ulong)iterations;
        ulong state = 0x243F6A8885A308D3UL + sampleIndex * gamma;
        long localWithin = 0;

        for (int i = 0; i < iterations; i++)
        {
            state += gamma;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;

            uint rx = (uint)(z >> 40);
            uint ry = (uint)((z >> 16) & 0xFF_FFFFu);

            float dx = ((rx + 0.5f) * inv24) * side - centerX;
            float dy = ((ry + 0.5f) * inv24) * side - centerY;

            if (dx * dx + dy * dy <= squaredRadius)
                localWithin++;
        }

        counts[index] += localWithin;
    }

}