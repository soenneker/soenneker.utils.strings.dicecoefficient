using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System;
using System.Collections.Generic;
using Soenneker.Extensions.String;

namespace Soenneker.Utils.Strings.DiceCoefficient;

/// <summary>
/// A utility library for comparing strings via the Dice Coefficient algorithm.
/// </summary>
public static class DiceCoefficientStringUtil
{
    /// <summary>
    /// Calculates the similarity percentage between two strings via Dice Coefficient.
    /// </summary>
    /// <param name="s1">The first string.</param>
    /// <param name="s2">The second string.</param>
    /// <returns>The similarity percentage between the two strings.</returns>
    public static double CalculatePercentage(string s1, string s2)
    {
        double similarity = Calculate(s1, s2);
        return similarity * 100;
    }

    /// <summary>
    /// Calculates the Sørensen–Dice similarity coefficient for two strings.
    /// </summary>
    /// <param name="s1">The first string.</param>
    /// <param name="s2">The second string.</param>
    /// <returns>A coefficient from 0 to 1.</returns>
    public static double Calculate(string s1, string s2)
    {
        bool isS1Empty = s1.IsNullOrEmpty();
        bool isS2Empty = s2.IsNullOrEmpty();

        if (isS1Empty || isS2Empty)
            return isS1Empty && isS2Empty ? 1.0 : 0.0;

        if (s1 == s2)
            return 1.0;

        if (s1.Length < 2 || s2.Length < 2)
            return 0.0;

        string indexed = s1.Length <= s2.Length ? s1 : s2;
        string scanned = ReferenceEquals(indexed, s1) ? s2 : s1;
        Dictionary<uint, int> frequencies = GetBigramsWithFrequency(indexed);
        var intersectionSize = 0;

        for (var i = 0; i < scanned.Length - 1; i++)
        {
            uint bigram = ((uint)scanned[i] << 16) | scanned[i + 1];
            ref int frequency = ref CollectionsMarshal.GetValueRefOrNullRef(frequencies, bigram);
            if (Unsafe.IsNullRef(ref frequency) || frequency == 0)
                continue;

            intersectionSize++;
            frequency--;
            if (intersectionSize == indexed.Length - 1)
                break;
        }

        // Calculate the Dice Coefficient
        double diceCoefficient = (2.0 * intersectionSize) / (s1.Length + s2.Length - 2);

        return diceCoefficient;
    }

    private static Dictionary<uint, int> GetBigramsWithFrequency(string input)
    {
        // Repeated text can contain millions of pairs but only a few distinct keys.
        var bigrams = new Dictionary<uint, int>(System.Math.Min(input.Length - 1, 1024));

        for (var i = 0; i < input.Length - 1; i++)
        {
            uint bigram = ((uint)input[i] << 16) | input[i + 1];

            ref int count = ref CollectionsMarshal.GetValueRefOrAddDefault(bigrams, bigram, out _);
            count++;
        }

        return bigrams;
    }
}
