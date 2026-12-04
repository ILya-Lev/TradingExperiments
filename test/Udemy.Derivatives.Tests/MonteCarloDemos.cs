using System.Buffers;
using System.Numerics.Tensors;
using FluentAssertions;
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

}