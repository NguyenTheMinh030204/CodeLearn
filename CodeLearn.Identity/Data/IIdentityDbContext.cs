using CodeLearn.Identity.Entities;
using Microsoft.EntityFrameworkCore;

namespace CodeLearn.Identity.Data;

public interface IIdentityDbContext
{
    DbSet<User> Users { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
