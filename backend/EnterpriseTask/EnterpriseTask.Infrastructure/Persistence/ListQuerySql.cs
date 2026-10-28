using EnterpriseTask.Application.Common;

namespace EnterpriseTask.Infrastructure.Persistence;

internal static class ListQuerySql
{
    // Vietnamese case folding is explicit so a C-locale test/DB behaves like UTF-8 hosted DBs.
    public static string Fold(string column) => $"translate(lower({column}), 'ÁÀẢÃẠĂẮẰẲẴẶÂẤẦẨẪẬĐÉÈẺẼẸÊẾỀỂỄỆÍÌỈĨỊÓÒỎÕỌÔỐỒỔỖỘƠỚỜỞỠỢÚÙỦŨỤƯỨỪỬỮỰÝỲỶỸỴ', 'áàảãạăắằẳẵặâấầẩẫậđéèẻẽẹêếềểễệíìỉĩịóòỏõọôốồổỗộơớờởỡợúùủũụưứừửữựýỳỷỹỵ')";
    public static string? Search(string? search) => string.IsNullOrWhiteSpace(search)?null:"%"+search.Trim().ToLowerInvariant().Replace("\\","\\\\").Replace("%","\\%").Replace("_","\\_")+"%";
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
