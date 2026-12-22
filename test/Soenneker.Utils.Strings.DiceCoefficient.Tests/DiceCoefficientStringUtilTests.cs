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
    [Arguments(128)]
    [Arguments(385)]
    [Arguments(1024)]
    [Arguments(8192)]
    public void Repeated_unicode_matches_include_cross_block_pairs(int length)
    {
        string repeated = new string('\u03bb', length);
        string split = "!" + new string('\u03bb', 65) + "." + new string('\u03bb', length - 68) + "?";
        double expected = (length - 5d) / (length - 1);
        DiceCoefficientStringUtil.Calculate(repeated, split).Should().Be(expected);
        DiceCoefficientStringUtil.Calculate(split, repeated).Should().Be(expected);
    }

    [Test]
    public void Wrapped_copy_matches_every_pair_once()
    {
        string value = string.Concat(System.Linq.Enumerable.Repeat("abcd", 1024));
        string wrapped = "start" + value + "end";
        double expected = 2d * (value.Length - 1) / (value.Length + wrapped.Length - 2);
        DiceCoefficientStringUtil.Calculate(value, wrapped).Should().Be(expected);
    }

    [Test]
    [Arguments(2048)]
    [Arguments(2049)]
    [Arguments(65536)]
    [Arguments(65537)]
    public void Repeated_ascii_pairs_keep_the_full_count(int length)
    {
        string text = new string('\0', length);
        string other = "\u007f" + text + "\u007f";
        double expected = (length - 1d) / length;

        DiceCoefficientStringUtil.Calculate(text, other).Should().Be(expected);
        DiceCoefficientStringUtil.Calculate(other, text).Should().Be(expected);
    }

    [Test]
    public void A_nonuniform_input_can_exceed_the_narrow_pair_count()
    {
        string text = "a" + new string('x', 65537);
        string other = "b" + new string('x', 65537) + "c";
        DiceCoefficientStringUtil.Calculate(text, other).Should().Be(2d * 65536 / 131075);
    }

    [Test]
    public void Non_ascii_pairs_in_the_longer_input_do_not_alias_ascii_pairs()
    {
        string text = new string('\0', 3000);
        string other = "\u0080" + new string('\0', 2999) + "\u0080";
        DiceCoefficientStringUtil.Calculate(text, other).Should().Be(2d * 2998 / 5999);
    }

    [Test]
    [Arguments(3)]
    [Arguments(9)]
    [Arguments(16)]
    [Arguments(17)]
    [Arguments(32)]
    [Arguments(33)]
    [Arguments(63)]
    [Arguments(64)]
    [Arguments(65)]
    [Arguments(386)]
    [Arguments(16384)]
    public void Pair_counts_match_a_multiset_after_trimming_or_growing(int length)
    {
        var random = new System.Random(length);
        string Make() => string.Create(length, random, (chars, rng) =>
        {
            for (int i = 0; i < chars.Length; i++)
                chars[i] = (char)rng.Next(length <= 33 ? 3 : 65536);
        });

        string left = "x" + Make()[1..];
        string right = "y" + Make()[1..] + "\0\0";
        Check(left, right);
        Check(left, right + "0123456789");
        Check("aaa", "baaaaaaaaaa");
        Check("aaa", "baabbbbbbb");
        Check("prefix" + left + "suffix", "prefix" + right + "suffix");
        Check(left, left.Insert(length / 2, "ab"));

        static void Check(string a, string b)
        {
            var counts = new System.Collections.Generic.Dictionary<(char, char), int>();
            for (int i = 1; i < a.Length; i++)
            {
                var key = (a[i - 1], a[i]);
                counts.TryGetValue(key, out int count);
                counts[key] = count + 1;
            }

            int matched = 0;
            for (int i = 1; i < b.Length; i++)
            {
                var key = (b[i - 1], b[i]);
                if (counts.TryGetValue(key, out int count) && count > 0)
                {
                    counts[key] = count - 1;
                    matched++;
                }
            }

            double expected = 2.0 * matched / (a.Length + b.Length - 2);
            DiceCoefficientStringUtil.Calculate(a, b).Should().Be(expected);
            DiceCoefficientStringUtil.Calculate(b, a).Should().Be(expected);
        }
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
