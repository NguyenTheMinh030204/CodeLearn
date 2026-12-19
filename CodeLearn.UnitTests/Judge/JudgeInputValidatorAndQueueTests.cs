using CodeLearn.Judge.Entities;
using CodeLearn.Judge.Services.Admin;
using CodeLearn.Judge.Services.Judge;
using CodeLearn.Shared.Exceptions;

namespace CodeLearn.UnitTests.Judge;

public sealed class JudgeInputValidatorAndQueueTests
{
    [Theory]
    [InlineData("easy", "Easy")]
    [InlineData("MEDIUM", "Medium")]
    [InlineData(" Hard ", "Hard")]
    public void NormalizeDifficulty_ValidValues_ReturnsCanonicalName(string input, string expected)
    {
        Assert.Equal(expected, JudgeInputValidator.NormalizeDifficulty(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Extreme")]
    public void NormalizeDifficulty_InvalidValues_ThrowsValidationError(string? input)
    {
        var ex = Assert.Throws<AppException>(() => JudgeInputValidator.NormalizeDifficulty(input));
        Assert.Equal(400, ex.StatusCode);
    }

    [Theory]
    [InlineData(null, "Algorithm")]
    [InlineData("", "Algorithm")]
    [InlineData("databasesql", "DatabaseSQL")]
    public void NormalizeProblemType_ValidOrDefault_ReturnsCanonicalType(string? input, string expected)
    {
        Assert.Equal(expected, JudgeInputValidator.NormalizeProblemType(input));
    }

    [Fact]
    public void GenerateSlug_VietnameseTitleWithSpecialChars_ReturnsCleanAsciiSlug()
    {
        var slug = JudgeInputValidator.GenerateSlug("  Đảo ngược chuỗi ký tự (Palindrome)! ");
        Assert.Equal("dao-nguoc-chuoi-ky-tu-palindrome", slug);
    }

    [Fact]
    public void PrepareSourceAndStdin_AlgorithmProblem_PreservesSourceAndStdin()
    {
        var problem = new Problem { ProblemType = "Algorithm" };
        var (source, stdin) = JudgeQueueService.PrepareSourceAndStdin(problem, "print(input())", "42");

        Assert.Equal("print(input())", source);
        Assert.Equal("42", stdin);
    }

    [Fact]
    public void PrepareSourceAndStdin_DatabaseSqlProblem_CombinesInitTestAndQueryWithEmptyStdin()
    {
        var problem = new Problem
        {
            ProblemType = "DatabaseSQL",
            SqlInitScript = "CREATE TABLE t(id INT);"
        };

        var (source, stdin) = JudgeQueueService.PrepareSourceAndStdin(
            problem,
            "SELECT * FROM t;",
            "INSERT INTO t VALUES (1);");

        Assert.Equal("CREATE TABLE t(id INT);\nINSERT INTO t VALUES (1);\nSELECT * FROM t;", source);
        Assert.Equal(string.Empty, stdin);
    }
}
