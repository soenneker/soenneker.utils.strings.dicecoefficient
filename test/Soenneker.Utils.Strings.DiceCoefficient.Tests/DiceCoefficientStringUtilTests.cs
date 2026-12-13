using AwesomeAssertions;
using Soenneker.Tests.HostedUnit;


namespace Soenneker.Utils.Strings.DiceCoefficient.Tests;

[ClassDataSource<Host>(Shared = SharedType.PerTestSession)]
public class DiceCoefficientStringUtilTests : HostedUnitTest
{
    public DiceCoefficientStringUtilTests(Host host) : base(host)
    {
    }

    [Test]
    [Arguments(33)]
    [Arguments(34)]
    [Arguments(385)]
    [Arguments(386)]
    public void Exhausted_and_zero_bigrams_are_distinct_from_unused_slots(int length)
    {
        string left = new string('\0', length);
        string right = new string('\0', length - 1) + "x";
        DiceCoefficientStringUtil.Calculate(left, right).Should().Be((double)(length - 2) / (length - 1));
    }

    [Test]
    public void Repeated_pairs_are_limited_by_the_shorter_input()
    {
        DiceCoefficientStringUtil.Calculate(new string('x', 5001), new string('x', 15001)).Should().Be(0.5);
    }

    [Test]
    [Arguments("", "", 1)] // Two empty strings are identical
    [Arguments("abc", "", 0)] // One empty string results in no similarity
    [Arguments("", "xyz", 0)] // One empty string results in no similarity
    [Arguments("kitten", "sitting", 0.3636)] // Calculated Dice Coefficient
    [Arguments("kitten", "kitten", 1)] // Identical strings have full similarity
    [Arguments("abc", "def", 0)] // Completely different strings, no shared bigrams
    [Arguments("abcdef", "abc", 0.5714)] // Calculated Dice Coefficient
    [Arguments("abc", "abcd", 0.8)] // Calculated Dice Coefficient
    [Arguments("this is sitting on a porch", "this is sitting", 0.717)] // Calculated similarity
    [Arguments("the cat sat on a hat", "sad on a hat", 0.6)] // Calculated similarity
    [Arguments("this is a test", "this is another test", 0.75)] // Calculated similarity

    public void Calculate_Returns_Correct_Similarity_Score(string str1, string str2, double expectedScore)
    {
        double similarityScore = DiceCoefficientStringUtil.Calculate(str1, str2);

        similarityScore.Should().BeApproximately(expectedScore, 0.001);
    }
}
