using System.Runtime.Intrinsics;
using System.Runtime.InteropServices;
using System.Buffers;
using System.Runtime.CompilerServices;
using System;
using System.Numerics;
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

        if (scanned.Length <= 8)
            return 2.0 * CountTiny(indexed, scanned) / (indexed.Length + scanned.Length - 2);

        if (indexed.Length == 3)
        {
            ReadOnlySpan<char> text = scanned;
            int first = text.IndexOf(indexed.AsSpan(0, 2));
            int count = first < 0 ? 0 : 1;
            if (first >= 0 && indexed[0] == indexed[1] && indexed[1] == indexed[2])
                text = text[(first + 1)..];

            if (text.Contains(indexed.AsSpan(1), StringComparison.Ordinal))
                count++;

            return 2.0 * count / ((double)scanned.Length + 1);
        }

        int common = CountCommon(indexed, scanned);
        return 2.0 * common / ((double)indexed.Length + scanned.Length - 2);
    }

    private static int CountCommon(ReadOnlySpan<char> indexed, ReadOnlySpan<char> scanned)
    {
        // Remove matched pairs, leaving one character at each boundary for crossing pairs.
        int matched = 0;
        if (indexed[0] == scanned[0])
        {
            matched = indexed.CommonPrefixLength(scanned) - 1;
            indexed = indexed[matched..];
            scanned = scanned[matched..];
        }

        if (indexed[^1] == scanned[^1])
        {
            int suffix = 0;
            while (indexed.Length - suffix > 32 &&
                   indexed.Slice(indexed.Length - suffix - 33, 32).SequenceEqual(scanned.Slice(scanned.Length - suffix - 33, 32)))
                suffix += 32;

            while (suffix < indexed.Length - 1 && indexed[^(suffix + 2)] == scanned[^(suffix + 2)])
                suffix++;

            matched += suffix;
            indexed = indexed[..^suffix];
            scanned = scanned[..^suffix];
        }

        if (indexed.Length <= 1)
            return matched;
        if (indexed.Length == 2)
            return matched + (scanned.Contains(indexed, StringComparison.Ordinal) ? 1 : 0);
        if ((indexed.Length <= 64 && scanned.Length <= 4096 && Vector512.IsHardwareAccelerated) ||
            (indexed.Length <= 33 && scanned.Length <= 128))
            return matched + CalculateShort(indexed, scanned);
        if (indexed.Length >= 128)
        {
            // A contiguous copy contributes every pair. Bound the number of candidate start positions.
            int extra = scanned.Length - indexed.Length;
            if (extra is >= 2 and <= 64 && scanned[1..^1].Contains(indexed, StringComparison.Ordinal))
                return matched + indexed.Length - 1;

            if (indexed[0] == indexed[^1] && !indexed.ContainsAnyExcept(indexed[0]))
                return matched + CountRepeated(indexed[0], indexed.Length - 1, scanned);

            if (scanned[0] == scanned[^1] && !scanned.ContainsAnyExcept(scanned[0]))
                return matched + CountRepeated(scanned[0], indexed.Length - 1, indexed);
        }

        if (indexed.Length <= 385)
            return matched + CalculateMedium(indexed, scanned);

        if (indexed.Length > 2048 && System.Text.Ascii.IsValid(indexed))
        {
            int matches = TryCountAscii(indexed, scanned);
            if (matches >= 0)
                return matched + matches;
        }

        return matched + CalculateLarge(indexed, scanned);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int CountRepeated(char value, int target, ReadOnlySpan<char> scanned)
    {
        int matches = 0;
        uint previous = 0;
        int i = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ReadOnlySpan<ushort> units = MemoryMarshal.Cast<char, ushort>(scanned);
            int width = Vector256.IsHardwareAccelerated ? Vector256<ushort>.Count : Vector128<ushort>.Count;
            for (; i <= units.Length - width; i += width)
            {
                uint mask = Vector256.IsHardwareAccelerated
                    ? Vector256.Equals(Vector256.Create(units[i..]), Vector256.Create((ushort)value)).ExtractMostSignificantBits()
                    : Vector128.Equals(Vector128.Create(units[i..]), Vector128.Create((ushort)value)).ExtractMostSignificantBits();
                // Carry the previous block's final bit to include pairs crossing the boundary.
                matches += BitOperations.PopCount(mask & ((mask << 1) | previous));
                if (matches >= target)
                    return target;

                previous = mask >> (width - 1);
            }
        }

        for (; i < scanned.Length; i++)
        {
            uint current = scanned[i] == value ? 1u : 0u;
            matches += (int)(previous & current);
            if (matches == target)
                break;

            previous = current;
        }

        return matches;
    }

    // Two ASCII characters form a 14-bit index. Fall back to full-width counts
    // only if a single pair actually overflows its slot.
    private static int TryCountAscii(ReadOnlySpan<char> indexed, ReadOnlySpan<char> scanned)
    {
        const int capacity = 128 * 128;
        // Use the same 32 KiB pool bucket as CalculateLarge so overflow can reuse the buffer.
        (uint, int)[] rented = ArrayPool<(uint, int)>.Shared.Rent(capacity / 4);
        try
        {
            Span<ushort> counts = MemoryMarshal.Cast<(uint, int), ushort>(rented.AsSpan(0, capacity / 4));
            counts.Clear();
            for (int i = 1; i < indexed.Length; i++)
            {
                ref ushort count = ref counts[(indexed[i - 1] << 7) | indexed[i]];
                if (count == ushort.MaxValue)
                    return -1;

                count++;
            }

            int matches = 0;
            for (int i = 1; i < scanned.Length; i++)
            {
                int left = scanned[i - 1];
                int right = scanned[i];
                if ((left | right) >= 128)
                    continue;

                ref ushort count = ref counts[(left << 7) | right];
                if (count == 0)
                    continue;

                count--;
                if (++matches == indexed.Length - 1)
                    break;
            }

            return matches;
        }
        finally
        {
            ArrayPool<(uint, int)>.Shared.Return(rented, clearArray: true);
        }
    }

    private static int CalculateLarge(ReadOnlySpan<char> indexed, ReadOnlySpan<char> scanned)
    {
        // Cap the first rental for repetitive text. A wider alphabet can have many more distinct pairs.
        int limit = indexed.Length > 2048 && !System.Text.Ascii.IsValid(indexed) ? 8192 : 2048;
        int capacity = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Min(indexed.Length - 1, limit) * 2);
        (uint Key, int Count)[] rented = ArrayPool<(uint, int)>.Shared.Rent(capacity);
        try
        {
            Span<(uint Key, int Count)> table = rented.AsSpan(0, capacity);
            table.Clear();
            int shift = 32 - BitOperations.Log2((uint)capacity);
            int used = 0;
            for (int i = 0; i < indexed.Length - 1; i++)
            {
                uint key = ((uint)indexed[i] << 16) | indexed[i + 1];
                int slot = FindSlot(table, key, shift);
                if (table[slot].Count != 0)
                {
                    table[slot].Count++;
                    continue;
                }

                if (used >= capacity - (capacity >> 2))
                {
                    capacity = checked(capacity * 2);
                    shift--;
                    var next = ArrayPool<(uint, int)>.Shared.Rent(capacity);
                    Span<(uint Key, int Count)> larger = next.AsSpan(0, capacity);
                    larger.Clear();
                    foreach (ref readonly var entry in table)
                    {
                        if (entry.Count != 0)
                            larger[FindSlot(larger, entry.Key, shift)] = entry;
                    }

                    ArrayPool<(uint, int)>.Shared.Return(rented, clearArray: true);
                    rented = next;
                    table = larger;
                    slot = FindSlot(table, key, shift);
                }

                table[slot] = (key, 2);
                used++;
            }

            return Scan(table, indexed.Length - 1, scanned, shift);
        }
        finally
        {
            ArrayPool<(uint, int)>.Shared.Return(rented, clearArray: true);
        }
    }

    private static int CalculateMedium(ReadOnlySpan<char> indexed, ReadOnlySpan<char> scanned)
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

        return Scan(table, indexed.Length - 1, scanned, 23);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Scan(Span<(uint Key, int Count)> table, int target, ReadOnlySpan<char> scanned, int shift)
    {
        var intersection = 0;
        for (var i = 0; i < scanned.Length - 1; i++)
        {
            uint key = ((uint)scanned[i] << 16) | scanned[i + 1];
            ref int count = ref table[FindSlot(table, key, shift)].Count;
            if (count <= 1)
                continue;

            count--;
            if (++intersection == target)
                break;
        }

        return intersection;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FindSlot(ReadOnlySpan<(uint Key, int Count)> table, uint key, int shift = 23)
    {
        int slot = (int)(unchecked(key * 2654435769u) >> shift);
        while (table[slot].Count != 0 && table[slot].Key != key)
            slot = (slot + 1) & (table.Length - 1);
        return slot;
    }

    private static int CountOneVector(ReadOnlySpan<char> indexed, ReadOnlySpan<char> scanned)
    {
        Span<char> padded = stackalloc char[32];
        padded.Clear();
        indexed.CopyTo(padded);
        var units = Vector512.Create(MemoryMarshal.Cast<char, ushort>(padded));
        uint remaining = (1u << (indexed.Length - 1)) - 1;
        uint first = (uint)Vector512.Equals(units, Vector512.Create((ushort)scanned[0])).ExtractMostSignificantBits();

        for (int i = 1; i < scanned.Length && remaining != 0; i++)
        {
            uint second = (uint)Vector512.Equals(units, Vector512.Create((ushort)scanned[i])).ExtractMostSignificantBits();
            // Align adjacent character matches and consume only the lowest available pair.
            uint matches = first & (second >> 1) & remaining;
            remaining ^= matches & unchecked(0u - matches);
            first = second;
        }

        return indexed.Length - 1 - BitOperations.PopCount(remaining);
    }

    private static int CountTwoVectors(ReadOnlySpan<char> indexed, ReadOnlySpan<char> scanned)
    {
        Span<char> padded = stackalloc char[64];
        padded.Clear();
        indexed.CopyTo(padded);
        var lower = Vector512.Create(MemoryMarshal.Cast<char, ushort>(padded));
        var upper = Vector512.Create(MemoryMarshal.Cast<char, ushort>(padded[32..]));

        ulong Matches(char c)
        {
            Vector512<ushort> target = Vector512.Create((ushort)c);
            return Vector512.Equals(lower, target).ExtractMostSignificantBits() |
                   (Vector512.Equals(upper, target).ExtractMostSignificantBits() << 32);
        }

        ulong remaining = (1UL << (indexed.Length - 1)) - 1;
        ulong first = Matches(scanned[0]);
        for (int i = 1; i < scanned.Length && remaining != 0; i++)
        {
            ulong second = Matches(scanned[i]);
            ulong matches = first & (second >> 1) & remaining;
            remaining ^= matches & unchecked(0UL - matches);
            first = second;
        }

        return indexed.Length - 1 - BitOperations.PopCount(remaining);
    }

    private static int CalculateShort(ReadOnlySpan<char> indexed, ReadOnlySpan<char> scanned)
    {
        if (indexed.Length > 32 && Vector512.IsHardwareAccelerated)
            return CountTwoVectors(indexed, scanned);

        if (indexed.Length <= 32 && scanned.Length > 8 && Vector256.IsHardwareAccelerated)
            return CountOneVector(indexed, scanned);

        return CountTiny(indexed, scanned);
    }

    private static int CountTiny(ReadOnlySpan<char> indexed, ReadOnlySpan<char> scanned)
    {
        Span<uint> remaining = stackalloc uint[32];
        remaining = remaining[..(indexed.Length - 1)];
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

        return indexed.Length - 1 - remaining.Length;
    }
}
