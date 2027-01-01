using EnterpriseTask.Application.Common;
using EnterpriseTask.Domain.Common;

namespace EnterpriseTask.Infrastructure.Persistence;

internal static class ListQuerySql
{
    // The letters are listed so a C-locale test/DB behaves like UTF-8 hosted DBs. Both read TextFold's table.
    private static readonly string Upper = TextFold.Marked.ToUpperInvariant();
    private static string Lowered(string text) => $"translate(lower(normalize({text}, NFC)), '{Upper}', '{TextFold.Marked}')";
    private static string Folded(string text) => $"translate(lower(normalize({text}, NFC)), '{Upper}{TextFold.Marked}', '{TextFold.Plain}{TextFold.Plain}')";

    /// <summary>
    /// Every word of the search is somewhere in the columns, in any order. A word typed with marks must match them;
    /// one typed without matches any: "bao cao" finds "Báo cáo", while "bán" does not find "bàn". Needs SearchParameters.
    /// </summary>
    public static string Match(params string[] columns)
    {
        var text = columns.Length == 1 ? $"coalesce({columns[0]}, '')" : $"concat_ws(' ', {string.Join(", ", columns)})";
        return $"({Lowered(text)} LIKE ALL(@searchMarked::text[]) AND {Folded(text)} LIKE ALL(@searchPlain::text[]))";
    }

    public static (string Name, object? Value)[] SearchParameters(string? search)
    {
        var words = TextFold.Lower(search ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        static string Pattern(string word) => "%" + word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        return [("@searchMarked", words.Where(TextFold.HasMarks).Select(Pattern).ToArray()), ("@searchPlain", words.Where(word => !TextFold.HasMarks(word)).Select(Pattern).ToArray())];
    }
    public static string Order(ScopedListQuery q,string prefix,string title,string due)
    {
        var column=q.Sort switch { "title"=>title,"dueDate"=>due,"updatedAt"=>"updated_at",_=>"created_at" };
        var direction=q.Direction=="asc"?"ASC":"DESC";
        var nulls=q.Sort is "createdAt" or "title" ? "" : " NULLS LAST";
        return $"{prefix}.{column} {direction}{nulls}, {prefix}.id {direction}";
    }
    public static void Validate(ScopedListQuery q)
    {
        if(!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(q,new(q),[],true)) throw new ArgumentException("Invalid list query.");
    }
}
