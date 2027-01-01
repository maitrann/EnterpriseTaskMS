using EnterpriseTask.Domain.Common;

namespace EnterpriseTask.Domain.Tasks;

/// <summary>Compares task titles by their words. No model and no index: small enough to explain and to test.</summary>
public static class TitleMatchPolicy
{
    public const double DuplicateFrom = 0.78;
    private const int MinWords = 3;
    private const int MaxQueryWords = 8;

    /// <summary>Words that say nothing about what the work is.</summary>
    private static readonly HashSet<string> Fillers = ["cho", "cua", "va", "cac", "nhung", "ve", "de", "theo", "tai", "voi", "trong", "o"];

    /// <summary>
    /// How alike two titles are, 0 to 1. Titles with different numbers are different work:
    /// "Báo cáo tháng 11" is not a copy of "Báo cáo tháng 12".
    /// </summary>
    public static double Likeness(string first, string second)
    {
        string[] one = TextFold.Words(first), two = TextFold.Words(second);
        if (one.Length == 0 || two.Length == 0) return 0;
        if (one.SequenceEqual(two)) return 1;
        static string[] Numbers(string[] words) => words.Where(word => word.Any(char.IsDigit)).Order(StringComparer.Ordinal).ToArray();
        if (!Numbers(one).SequenceEqual(Numbers(two))) return 0;

        static List<string> Content(string[] words) => words.Where(word => !Fillers.Contains(word)).ToList();
        List<string> a = Content(one), b = Content(two);
        if (Math.Min(a.Count, b.Count) < MinWords) return 0;
        var total = a.Count + b.Count;
        var shared = a.Count(word => b.Remove(word));
        return 2.0 * shared / total;
    }

    public static bool LooksDuplicate(string first, string second) => Likeness(first, second) >= DuplicateFrom;

    /// <summary>
    /// Letters to change so that every word of the query is in the text; null when it is something else.
    /// A word may also be the beginning of a longer one, as while typing.
    /// </summary>
    public static int? TypingCost(string query, string text)
    {
        var words = TextFold.Words(query);
        if (words.Length is 0 or > MaxQueryWords || words.Sum(word => word.Length) < 4) return null;
        var candidates = TextFold.Words(text);
        int cost = 0, wrong = 0;
        foreach (var word in words)
        {
            var allowed = word.Any(char.IsDigit) ? 0 : word.Length switch { < 3 => 0, < 7 => 1, _ => 2 };
            var best = candidates.Select(other => other.StartsWith(word, StringComparison.Ordinal) ? 0 : Distance(word, other)).DefaultIfEmpty(int.MaxValue).Min();
            if (best > allowed) return null;
            cost += best;
            if (best > 0) wrong++;
        }
        // Short syllables are one letter apart from many others, so at least half must be right.
        return wrong > (words.Length + 1) / 2 ? null : cost;
    }

    /// <summary>Letters added, left out, replaced, or swapped with their neighbour.</summary>
    public static int Distance(string first, string second)
    {
        var table = new int[first.Length + 1, second.Length + 1];
        for (var i = 0; i <= first.Length; i++) table[i, 0] = i;
        for (var j = 0; j <= second.Length; j++) table[0, j] = j;
        for (var i = 1; i <= first.Length; i++)
            for (var j = 1; j <= second.Length; j++)
            {
                var same = first[i - 1] == second[j - 1] ? 0 : 1;
                table[i, j] = Math.Min(Math.Min(table[i - 1, j], table[i, j - 1]) + 1, table[i - 1, j - 1] + same);
                if (i > 1 && j > 1 && first[i - 1] == second[j - 2] && first[i - 2] == second[j - 1])
                    table[i, j] = Math.Min(table[i, j], table[i - 2, j - 2] + 1);
            }
        return table[first.Length, second.Length];
    }
}
