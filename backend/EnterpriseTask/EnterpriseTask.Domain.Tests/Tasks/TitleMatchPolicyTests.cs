using EnterpriseTask.Domain.Common;
using EnterpriseTask.Domain.Tasks;
using Xunit;

namespace EnterpriseTask.Domain.Tests.Tasks;

/// <summary>P3-11: text without marks, typing mistakes and titles that look the same.</summary>
public sealed class TitleMatchPolicyTests
{
    [Fact]
    public void FoldTable_IsCompleteAndAligned()
    {
        Assert.Equal(TextFold.Marked.Length, TextFold.Plain.Length);
        Assert.Equal(67, TextFold.Marked.Distinct().Count());
        // The platform's own decomposition agrees with the table for every letter but đ.
        foreach (var (marked, plain) in TextFold.Marked.Zip(TextFold.Plain).Where(pair => pair.First != 'đ'))
            Assert.Equal(plain, marked.ToString().Normalize(System.Text.NormalizationForm.FormD)[0]);
    }

    [Theory]
    [InlineData("Báo cáo ĐỊNH KỲ", "bao cao dinh ky")]
    [InlineData("Ba\u0301o ca\u0301o", "bao cao")] // marks sent separately
    [InlineData("CV-000012 (100%)", "cv-000012 (100%)")]
    [InlineData("", "")]
    public void Fold_RemovesMarksOnly(string text, string expected) => Assert.Equal(expected, TextFold.Fold(text));

    [Theory]
    [InlineData("Đào tạo sử dụng CRM cho Marketing", "đào tạo sử dụng crm phòng marketing", true)]
    [InlineData("Lắp mạng tầng 4", "LAP MANG TANG 4", true)]
    [InlineData("Lắp mạng", "lắp  mạng!", true)]                                          // the same words, however short
    [InlineData("Báo cáo truyền thông tháng 11/2026", "Báo cáo truyền thông tháng 12/2026", false)]
    [InlineData("Báo cáo truyền thông", "Báo cáo truyền thông tháng 12", false)]
    [InlineData("Thiết kế banner Tết", "Thiết kế poster Tết", false)]                     // one word of four decides
    [InlineData("Tuyển kế toán", "Tuyển lễ tân", false)]
    [InlineData("Họp", "Họp giao ban", false)]
    [InlineData("", "Họp", false)]
    public void Duplicates_ShareWords_ButNotOtherNumbers(string first, string second, bool expected)
    {
        Assert.Equal(expected, TitleMatchPolicy.LooksDuplicate(first, second));
        Assert.Equal(expected, TitleMatchPolicy.LooksDuplicate(second, first));
    }

    [Theory]
    [InlineData("bao cso", "Báo cáo tuần", 1)]
    [InlineData("tuyen dujng", "Kế hoạch tuyển dụng", 1)]
    [InlineData("makreting", "Đào tạo cho Marketing", 1)]   // two letters swapped
    [InlineData("bao ca", "Báo cáo tuần", 0)]               // still typing
    [InlineData("tuan bao cao", "Báo cáo tuần", 0)]         // any order
    [InlineData("bso cso", "Báo cáo tuần", null)]           // nothing left that is right
    [InlineData("thang 12", "Báo cáo tháng 11", null)]      // numbers are never guessed
    [InlineData("hop", "Họp giao ban", null)]               // too short to guess
    [InlineData("ngan sach", "Báo cáo tuần", null)]
    [InlineData("", "Báo cáo", null)]
    public void TypingCost_ForgivesALittle(string query, string title, int? expected) => Assert.Equal(expected, TitleMatchPolicy.TypingCost(query, title));

    [Theory]
    [InlineData("abc", "abc", 0)]
    [InlineData("abc", "acb", 1)]
    [InlineData("", "abc", 3)]
    [InlineData("kitten", "sitting", 3)]
    public void Distance_CountsSingleSteps(string first, string second, int expected) => Assert.Equal(expected, TitleMatchPolicy.Distance(first, second));
}
