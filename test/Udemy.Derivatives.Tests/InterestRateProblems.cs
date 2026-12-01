using FluentAssertions;
using MathNet.Numerics.RootFinding;

namespace Udemy.Derivatives.Tests;

[Trait("Category", "Unit")]
public class InterestRateProblems(ITestOutputHelper output)
{
    [Theory]
    [InlineData(3, .08, 1.04)]
    [InlineData(5, .05, 1.04)]
    [InlineData(2, .02, 1.0153175291620213)]
    public void Solve_SemiannualCouponBond_Yield(int years, double coupon, double price)
    {
        var b = (double y, int t, double c) =>
            Enumerable.Range(1, 2 * t).Select(i => Math.Exp(-y * i / 2)).Sum() * c / 2
            + Math.Exp(-y * 2 * t / 2);

        var equationLhs = (double y) => b(y, years, coupon) - price;

        var yield = Secant.FindRoot(equationLhs, 0.01, 0.02, 0.001, .99);

        output.WriteLine($"yield is {yield:P4}");
    }

    [Fact]
    public void Solve_LinearInterpolation_OIS_ZeroCurve()
    {
        var rates = new Dictionary<double, double>()
        {
            [1.0 / 12] = 1.8,
            [3.0 / 12] = 2.0,
            [6.0 / 12] = 2.2,
            [1] = 2.5,
            [2] = 3.0,
            [5] = 4.0,
        };

        var convertToContinuous = (double t, double r) => Math.Log(1 + r * t / 100) / t;

        var zeroRates = rates.Where(p => p.Key <= 1).Select(p =>
            {
                var cont = convertToContinuous(p.Key, p.Value);
                return (p.Key, cont);
            })
            .ToDictionary(e => e.Key, e => e.cont);


        zeroRates[9.0 / 12] = LinearInterpol(9.0 / 12, 6.0 / 12, zeroRates[6.0 / 12], 1, zeroRates[1]);

        var r2 = SolveForFutureWithLinearGaps(rates[2] / 4, 1, 2, zeroRates);
        r2.Should().BeApproximately(0.029994, 1e-6);

        var r5 = SolveForFutureWithLinearGaps(rates[5] / 4, 2, 5, zeroRates);
        r5.Should().BeApproximately(0.040401, 1e-6);

        zeroRates = zeroRates.OrderBy(p => p.Key).ToDictionary();
        output.WriteLine(string.Join(Environment.NewLine, zeroRates.Select(p => $"{p.Key} => {p.Value:P4}")));
        output.WriteLine($"r2 = {r2:P4}");
        output.WriteLine($"r5 = {r5:P4}");

    }

    private static double LinearInterpol(double t, double ts, double rs, double te, double re) 
        => rs + (t - ts) * (re - rs) / (te - ts);


    private static double SolveForFutureWithLinearGaps(
        double coupon,
        double start,
        double end,
        Dictionary<double, double> zeroRates)
    {
        var paymentTimes = Enumerable.Range(1, (int)end * 4 - 1).Select(i => 0.25 * i).ToArray();
        var rEq = (double r) =>
        {
            var total = 0.0;
            foreach (var t in paymentTimes)
            {
                if (zeroRates.TryGetValue(t, out var rt))
                {
                    total += coupon * Math.Exp(-rt * t);
                }
                else
                {
                    var ri = LinearInterpol(t, start, zeroRates[start], end, r);
                    total += coupon * Math.Exp(-ri * t);
                }
            }

            total += (100 + coupon) * Math.Exp(-end * r) - 100;//100 is the RHS, but we need f(r) = 0
            return total;
        };
        
        var result = Secant.FindRoot(rEq, 0.001, 0.005);

        foreach (var t in paymentTimes)
        {
            zeroRates[t] = LinearInterpol(t, start, zeroRates[start], end, result);
        }

        zeroRates[end] = result;
        return result;
    }
}