using System.Text;

namespace EnterpriseTask.Domain.Common;

/// <summary>Vietnamese text without marks, so "bao cao" and "Báo cáo" can meet. ListQuerySql does the same in SQL from the same table.</summary>
public static class TextFold
{
    /// <summary>Every marked lowercase letter, and the plain one at the same position.</summary>
    public const string Marked = "áàảãạăắằẳẵặâấầẩẫậđéèẻẽẹêếềểễệíìỉĩịóòỏõọôốồổỗộơớờởỡợúùủũụưứừửữựýỳỷỹỵ";
    public const string Plain = "aaaaaaaaaaaaaaaaadeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyy";

    /// <summary>Lower case, composed letters. Some keyboards send a letter and its mark separately.</summary>
    public static string Lower(string text) => text.Normalize(NormalizationForm.FormC).ToLowerInvariant();

    public static string Fold(string text) => string.Create(Lower(text).Length, Lower(text), static (target, lower) =>
    {
        for (var i = 0; i < lower.Length; i++)
        {
            var at = lower[i] < 128 ? -1 : Marked.IndexOf(lower[i]);
            target[i] = at < 0 ? lower[i] : Plain[at];
        }
    });

    public static bool HasMarks(string text) => Lower(text).AsSpan().IndexOfAny(Marked) >= 0;

    /// <summary>Folded words, without punctuation.</summary>
    public static string[] Words(string text)
    {
        var folded = Fold(text);
        var clean = new StringBuilder(folded.Length);
        foreach (var letter in folded) clean.Append(char.IsLetterOrDigit(letter) ? letter : ' ');
        return clean.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
