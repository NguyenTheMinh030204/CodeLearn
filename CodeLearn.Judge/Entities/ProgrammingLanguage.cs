using CodeLearn.Shared.Entities;

namespace CodeLearn.Judge.Entities;

// Danh mục ngôn ngữ lập trình ánh xạ giữa Monaco Editor và Judge0 (BR-16).
public sealed class ProgrammingLanguage : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Judge0LanguageId { get; set; }
    public string MonacoLanguage { get; set; } = string.Empty;
    public string DefaultTemplate { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public ICollection<CategoryLanguage> CategoryLanguages { get; set; } = [];
    public ICollection<ProblemLanguage> ProblemLanguages { get; set; } = [];
}
