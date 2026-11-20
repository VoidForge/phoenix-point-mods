using System;
using System.Collections.Generic;
using BetterMissionaryCenter;

internal static class Program
{
    private static int _failures;

    private static int Main()
    {
        FoodDeficitBoundary();
        CombineFactors();
        AdjustedAmounts();
        Sanitize();

        Console.WriteLine(_failures == 0
            ? "All immigration formula checks passed."
            : _failures + " check(s) failed.");
        return _failures == 0 ? 0 : 1;
    }

    private static void FoodDeficitBoundary()
    {
        Check("food equal to population is not a deficit", !ImmigrationMath.HasFoodDeficit(100, 100));
        Check("food below population is a deficit", ImmigrationMath.HasFoodDeficit(99, 100));
        Check("food above population is a surplus", !ImmigrationMath.HasFoodDeficit(101, 100));
        Check("zero food is a deficit", ImmigrationMath.HasFoodDeficit(0, 500));
    }

    private static void CombineFactors()
    {
        ImmigrationMultipliers neutral = ImmigrationMath.Sanitize(1f, 1f, 1f);
        ImmigrationMultipliers shipped = ImmigrationMath.Sanitize(0f, 2f, 1f);

        Check("neutral settings leave a fed source alone", Near(ImmigrationMath.Combine(false, true, neutral), 1f));
        Check("neutral settings leave a starving source alone", Near(ImmigrationMath.Combine(true, true, neutral), 1f));
        Check("neutral settings leave a hungry target alone", Near(ImmigrationMath.Combine(false, false, neutral), 1f));

        Check("a starving source doubles with the shipped default", Near(ImmigrationMath.Combine(true, true, shipped), 2f));
        Check("a fed source is unchanged with the shipped default", Near(ImmigrationMath.Combine(false, true, shipped), 1f));
        Check("a target without a surplus gets nothing with the shipped default", Near(ImmigrationMath.Combine(false, false, shipped), 0f));
        Check("a starving source into a hungry target cancels out", Near(ImmigrationMath.Combine(true, false, shipped), 0f));

        ImmigrationMultipliers mixed = ImmigrationMath.Sanitize(0.5f, 3f, 0.5f);
        Check("factors multiply", Near(ImmigrationMath.Combine(true, false, mixed), 0.75f));
        Check("overall multiplier applies on its own", Near(ImmigrationMath.Combine(false, true, mixed), 0.5f));
    }

    private static void AdjustedAmounts()
    {
        Check("a factor of 1 keeps the vanilla amount", ImmigrationMath.AdjustedAmount(10, 1f, 100) == 10);
        Check("a factor of 2 doubles the vanilla amount", ImmigrationMath.AdjustedAmount(10, 2f, 100) == 20);
        Check("a factor of 0 takes nobody", ImmigrationMath.AdjustedAmount(10, 0f, 100) == 0);
        Check("no vanilla amount means no immigrants", ImmigrationMath.AdjustedAmount(0, 5f, 100) == 0);
        Check("rounds half to even", ImmigrationMath.AdjustedAmount(3, 0.5f, 100) == 2);
        Check("rounds half down to zero", ImmigrationMath.AdjustedAmount(1, 0.5f, 100) == 0);
        Check("never takes more people than the source has", ImmigrationMath.AdjustedAmount(10, 5f, 12) == 12);
        Check("a negative factor takes nobody", ImmigrationMath.AdjustedAmount(10, -3f, 100) == 0);
        Check("NaN takes nobody", ImmigrationMath.AdjustedAmount(10, float.NaN, 100) == 0);
        Check("a negative population takes nobody", ImmigrationMath.AdjustedAmount(10, 2f, -5) == 0);
    }

    private static void Sanitize()
    {
        Check("negative becomes zero", Near(ImmigrationMath.SanitizeOne(-2f), 0f));
        Check("NaN becomes zero", Near(ImmigrationMath.SanitizeOne(float.NaN), 0f));
        Check("positive infinity is capped", Near(ImmigrationMath.SanitizeOne(float.PositiveInfinity), ImmigrationMath.MaxMultiplier));
        Check("values above the cap are capped", Near(ImmigrationMath.SanitizeOne(5000f), ImmigrationMath.MaxMultiplier));
        Check("normal values pass through", Near(ImmigrationMath.SanitizeOne(2.5f), 2.5f));
    }

    private static bool Near(float actual, float expected)
    {
        return Math.Abs(actual - expected) < 0.0001f;
    }

    private static void Check(string name, bool condition)
    {
        if (condition)
        {
            Console.WriteLine("ok   " + name);
            return;
        }

        _failures++;
        Console.WriteLine("FAIL " + name);
    }
}
