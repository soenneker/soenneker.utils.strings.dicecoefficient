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

        // A single bigram can contribute at most one match, even if repeated.
        if (indexed.Length == 2)
            return scanned.Contains(indexed, StringComparison.Ordinal) ? 2.0 / scanned.Length : 0.0;

        if (indexed.Length <= 33 && scanned.Length <= 128)
            return CalculateShort(indexed, scanned);

        if (indexed.Length <= 385 && scanned.Length <= 4096)
            return CalculateMedium(indexed, scanned);

        Dictionary<uint, int> frequencies = _spare ?? new Dictionary<uint, int>(System.Math.Min(indexed.Length - 1, 1024));
        _spare = null;
        try
        {
            return CalculateLarge(indexed, scanned, frequencies);
        }
        finally
        {
            if (frequencies.Capacity <= 4096)
            {
                frequencies.Clear();
                _spare = frequencies;
            }
        }
    }

    [ThreadStatic]
    private static Dictionary<uint, int>? _spare;

    private static double CalculateLarge(string indexed, string scanned, Dictionary<uint, int> frequencies)
    {
        for (var i = 0; i < indexed.Length - 1; i++)
        {
            uint bigram = ((uint)indexed[i] << 16) | indexed[i + 1];
            CollectionsMarshal.GetValueRefOrAddDefault(frequencies, bigram, out _)++;
        }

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

        double diceCoefficient = (2.0 * intersectionSize) / (indexed.Length + scanned.Length - 2);

        return diceCoefficient;
    }

    private static double CalculateMedium(string indexed, string scanned)
    {
        // Keep at least one quarter of the 4 KiB table empty for terminating probes.
        // Count one denotes an exhausted entry so collisions remain searchable.
        Span<(uint Key, int Count)> table = stackalloc (uint, int)[512];
        table.Clear();

        for (var i = 0; i < indexed.Length - 1; i++)
        {
            uint key = ((uint)indexed[i] << 16) | indexed[i + 1];
            ref var entry = ref table[FindSlot(table, key)];
            if (entry.Count == 0)
                entry = (key, 2);
            else
                entry.Count++;
        }

        var intersection = 0;
        for (var i = 0; i < scanned.Length - 1; i++)
        {
            uint key = ((uint)scanned[i] << 16) | scanned[i + 1];
            ref int count = ref table[FindSlot(table, key)].Count;
            if (count <= 1)
                continue;

            count--;
            if (++intersection == indexed.Length - 1)
                break;
        }

        return 2.0 * intersection / (indexed.Length + scanned.Length - 2);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindSlot(ReadOnlySpan<(uint Key, int Count)> table, uint key)
    {
        int slot = (int)(unchecked(key * 2654435769u) >> 23);
        while (table[slot].Count != 0 && table[slot].Key != key)
            slot = (slot + 1) & 511;
        return slot;
    }

    private static double CalculateShort(string indexed, string scanned)
    {
        Span<uint> remaining = stackalloc uint[indexed.Length - 1];
        for (int i = 0; i < remaining.Length; i++)
            remaining[i] = ((uint)indexed[i] << 16) | indexed[i + 1];

        for (int i = 0; i < scanned.Length - 1 && !remaining.IsEmpty; i++)
        {
            uint bigram = ((uint)scanned[i] << 16) | scanned[i + 1];
            int match = remaining.IndexOf(bigram);
            if (match < 0)
                continue;

            // Consume exactly one occurrence. The order of unmatched bigrams is immaterial.
            remaining[match] = remaining[^1];
            remaining = remaining[..^1];
        }

        int intersection = indexed.Length - 1 - remaining.Length;
        return 2.0 * intersection / (indexed.Length + scanned.Length - 2);
    }
}
