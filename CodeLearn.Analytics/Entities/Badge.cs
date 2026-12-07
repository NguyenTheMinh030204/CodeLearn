using CodeLearn.Shared.Entities;

namespace CodeLearn.Analytics.Entities;

public sealed class Badge : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? IconUrl { get; set; }
    public string CriteriaType { get; set; } = string.Empty;
    public int CriteriaThreshold { get; set; }

    public ICollection<UserBadge> UserBadges { get; set; } = [];
}
