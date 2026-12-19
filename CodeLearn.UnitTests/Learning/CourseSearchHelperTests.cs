using CodeLearn.Learning.Services;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.UnitTests.Learning;

public sealed class CourseSearchHelperTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public void Parse_EmptyOrWhitespace_ReturnsNull(string? raw)
    {
        Assert.Null(CourseSearchHelper.Parse(raw));
    }

    [Fact]
    public void Parse_VietnamesePhrase_StripsDiacriticsAndDeduplicatesTokens()
    {
        var parsed = CourseSearchHelper.Parse("  Cấu trúc dữ liệu &   Đồ thị đồ  ");

        Assert.NotNull(parsed);
        Assert.Equal("cau truc du lieu & do thi do", parsed.NormalizedPhrase);
        Assert.Contains("do", parsed.Tokens);
        Assert.Equal(parsed.Tokens.Distinct().Count(), parsed.Tokens.Count);
    }

    [Fact]
    public void Parse_ExceedsMaxLength_ThrowsValidationError()
    {
        var tooLong = new string('a', CourseSearchHelper.MaxSearchLength + 1);
        var ex = Assert.Throws<AppException>(() => CourseSearchHelper.Parse(tooLong));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("VALIDATION_ERROR", ex.ErrorCode);
    }

    [Fact]
    public void TryComputeRelevanceRank_ExactCodeBeatsTitleContainsBeatsDescription()
    {
        var codeSearch = CourseSearchHelper.Parse("DSA101")!;
        var matchedExact = CourseSearchHelper.TryComputeRelevanceRank(
            codeSearch, "DSA101", "Cấu trúc dữ liệu", "cau-truc-du-lieu", "DSA", null, out var exactRank);

        var titleSearch = CourseSearchHelper.Parse("du lieu")!;
        var matchedTitle = CourseSearchHelper.TryComputeRelevanceRank(
            titleSearch, "DSA101", "Cấu trúc dữ liệu", "cau-truc-du-lieu", "DSA", null, out var titleRank);

        var descSearch = CourseSearchHelper.Parse("chuyen sau")!;
        var matchedDesc = CourseSearchHelper.TryComputeRelevanceRank(
            descSearch, "DSA101", "Cấu trúc dữ liệu", "cau-truc-du-lieu", "DSA", "Khóa học chuyên sâu", out var descRank);

        Assert.True(matchedExact);
        Assert.True(matchedTitle);
        Assert.True(matchedDesc);
        Assert.Equal(0, exactRank);
        Assert.True(exactRank < titleRank);
        Assert.True(titleRank < descRank);
    }

    [Fact]
    public void TryComputeRelevanceRank_UnmatchedToken_ReturnsFalse()
    {
        var search = CourseSearchHelper.Parse("kubernetes")!;
        var matched = CourseSearchHelper.TryComputeRelevanceRank(
            search, "DSA101", "Cấu trúc dữ liệu", "cau-truc-du-lieu", "DSA", "Thuật toán", out var rank);

        Assert.False(matched);
        Assert.Equal(int.MaxValue, rank);
    }
}
