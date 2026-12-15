namespace WordPredictor.Core;

/// <summary>Small, allocation-free edit distances used to find words despite a typo.</summary>
internal static class EditDistance
{
    /// <summary>
    /// The fewest edits (insert, delete, substitute, swap two neighbours) that turn
    /// <paramref name="typed"/> into some beginning of <paramref name="word"/>, so "helo" is 0 from
    /// "hello"'s start and "thier" is 1 from "their". <paramref name="full"/> is the distance to the
    /// whole word (or <c>int.MaxValue</c> when it is much longer). Returns max + 1 as soon as the
    /// distance is known to exceed <paramref name="max"/>.
    /// </summary>
    public static int Prefix<T>(ReadOnlySpan<T> typed, ReadOnlySpan<T> word, int max, out int full)
        where T : IEquatable<T>
    {
        full = int.MaxValue;
        int m = typed.Length;
        int n = Math.Min(word.Length, m + max);
        if (m == 0) { if (word.Length <= max) full = word.Length; return 0; }
        if (n + 1 > 128) return max + 1;

        Span<int> buf = stackalloc int[3 * (n + 1)];
        var prev2 = buf[..(n + 1)];
        var prev = buf.Slice(n + 1, n + 1);
        var cur = buf.Slice(2 * (n + 1), n + 1);
        for (int j = 0; j <= n; j++) prev[j] = j;

        for (int i = 1; i <= m; i++)
        {
            cur[0] = i;
            int rowMin = i;
            for (int j = 1; j <= n; j++)
            {
                int cost = typed[i - 1].Equals(word[j - 1]) ? 0 : 1;
                int v = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + cost);
                if (i > 1 && j > 1 && typed[i - 1].Equals(word[j - 2]) && typed[i - 2].Equals(word[j - 1]))
                    v = Math.Min(v, prev2[j - 2] + 1);
                cur[j] = v;
                if (v < rowMin) rowMin = v;
            }
            if (rowMin > max) return max + 1;
            var t = prev2; prev2 = prev; prev = cur; cur = t;
        }

        int best = int.MaxValue;
        for (int j = 0; j <= n; j++) best = Math.Min(best, prev[j]);
        if (word.Length == n) full = prev[n];
        return best;
    }
}
