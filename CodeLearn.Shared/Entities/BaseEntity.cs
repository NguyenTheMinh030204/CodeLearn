namespace CodeLearn.Shared.Entities;

public abstract class BaseEntity
{
    public Guid Id { get; set; }
}

// Giao diện đánh dấu các bảng cần lưu thời gian tạo và cập nhật tự động.
public interface IAuditableEntity
{
    DateTimeOffset CreatedAt { get; set; }
    DateTimeOffset UpdatedAt { get; set; }
}
