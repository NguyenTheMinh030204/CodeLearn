namespace CodeLearn.Judge.Entities;

// Bảng ánh xạ ngôn ngữ mặc định theo danh mục môn học (BR-16).
public sealed class CategoryLanguage
{
    public Guid CategoryId { get; set; }
    public Guid LanguageId { get; set; }

    public ProgrammingLanguage Language { get; set; } = null!;
}
