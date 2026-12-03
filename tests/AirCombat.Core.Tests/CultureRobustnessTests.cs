using System.Globalization;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.4(f): the product's strings must not depend on the machine's culture. CI used to mask
/// this with <c>DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1</c>; the fix is to format in the
/// invariant culture, and these tests pin it by re-running every culture-sensitive string
/// under a comma-decimal culture (de-DE) and asserting the output is byte-identical to the
/// invariant-culture output. If a culture ever leaks back into a format, one of these fails
/// on any non-invariant machine — the mask stays removed for good.
/// </summary>
public class CultureRobustnessTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>
    /// A comma-decimal culture, or null when the runtime is in invariant mode (no cultures
    /// to test against — the suite then passes trivially).
    /// </summary>
    private static CultureInfo? TryCommaDecimal()
    {
        try { return new CultureInfo("de-DE"); }
        catch (CultureNotFoundException) { return null; }
    }

    /// <summary>Run <paramref name="produce"/> under both cultures and assert identical output.</summary>
    private static void AssertCultureIndependent(Func<string> produce, string what)
    {
        var de = TryCommaDecimal();
        if (de is null) return; // invariant mode: nothing to verify
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = Invariant;
            var invariantOutput = produce();
            CultureInfo.CurrentCulture = de;
            var deOutput = produce();
            Assert.True(deOutput == invariantOutput,
                $"{what} must be identical in the invariant and de-DE cultures (invariant: '{invariantOutput}', de-DE: '{deOutput}').");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Weather_Summary_Is_Culture_Independent() =>
        AssertCultureIndependent(() => Weather.Storm().Summary, "Weather.Summary");

    [Fact]
    public void Vec3_ToString_Is_Culture_Independent() =>
        AssertCultureIndependent(() => new Vec3(12_345.6, -987.65, 1_234.5).ToString(), "Vec3.ToString");
}
