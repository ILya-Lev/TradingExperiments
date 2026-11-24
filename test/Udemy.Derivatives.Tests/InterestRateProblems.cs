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


}