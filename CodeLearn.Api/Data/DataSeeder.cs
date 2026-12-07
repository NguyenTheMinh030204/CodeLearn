using CodeLearn.Identity.Entities;
using CodeLearn.Judge.Entities;
using CodeLearn.Learning.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CodeLearn.Api.Data;

// Seeder chạy idempotent khi khởi động: nạp 7 danh mục (BR-15), ngôn ngữ mặc định (BR-16) và tài khoản Admin mẫu.
public static class DataSeeder
{
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CodeLearnDbContext>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DataSeeder");

        try
        {
            if (!await db.Database.CanConnectAsync())
            {
                logger.LogWarning("Không kết nối được PostgreSQL nên bỏ qua bước seed dữ liệu.");
                return;
            }

            await SeedCategoriesAsync(db);
            await SeedProgrammingLanguagesAsync(db);
            await SeedCategoryLanguagesAsync(db);
            await SeedAdminUserAsync(db, passwordHasher);

            logger.LogInformation("Đã kiểm tra và seed dữ liệu khởi tạo Tuần 1 thành công.");
        }
        catch (PostgresException ex) when (ex.SqlState == "42P01")
        {
            // Trường hợp chưa chạy migration tạo bảng thì chỉ log nhắc chứ không làm sập API.
            logger.LogWarning("CSDL chưa có bảng (chưa chạy EF Core Migration). Hãy chạy 'dotnet ef database update' rồi khởi động lại để seed dữ liệu.");
        }
    }

    private static async Task SeedCategoriesAsync(CodeLearnDbContext db)
    {
        var defaultCategories = new List<Category>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Code = "PROGRAMMING",
                Name = "Lập trình cơ bản và nền tảng",
                Description = "Tư duy thuật toán, biến, vòng lặp, hàm và kỹ năng giải quyết vấn đề nền tảng.",
                DisplayOrder = 1
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "DSA",
                Name = "Cấu trúc dữ liệu và giải thuật",
                Description = "Mảng, danh sách liên kết, ngăn xếp, hàng đợi, cây, đồ thị và thuật toán sắp xếp/tìm kiếm.",
                DisplayOrder = 2
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "LANGUAGES",
                Name = "Ngôn ngữ lập trình",
                Description = "Làm chủ cú pháp và mô hình lập trình của C#, Java, Python, C++ và JavaScript.",
                DisplayOrder = 3
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "FRONTEND",
                Name = "Phát triển Frontend",
                Description = "HTML, CSS, JavaScript hiện đại, TypeScript và xây dựng giao diện với React.",
                DisplayOrder = 4
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "BACKEND",
                Name = "Phát triển Backend",
                Description = "Thiết kế Web API, kiến trúc dịch vụ, xác thực và xử lý dữ liệu phía máy chủ.",
                DisplayOrder = 5
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "DATABASE",
                Name = "Cơ sở dữ liệu",
                Description = "Thiết kế CSDL quan hệ chuẩn 3NF, truy vấn SQL, tối ưu chỉ mục và PostgreSQL.",
                DisplayOrder = 6
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "DEVTOOLS",
                Name = "Công cụ và môi trường phát triển",
                Description = "Git, GitHub, Docker, dòng lệnh Bash và quy trình làm việc kỹ sư phần mềm.",
                DisplayOrder = 7
            }
        };

        var existingCodes = await db.Categories.Select(c => c.Code).ToListAsync();
        var missing = defaultCategories.Where(c => !existingCodes.Contains(c.Code)).ToList();

        if (missing.Count > 0)
        {
            await db.Categories.AddRangeAsync(missing);
            await db.SaveChangesAsync();
        }
    }

    private static async Task SeedProgrammingLanguagesAsync(CodeLearnDbContext db)
    {
        var defaultLanguages = new List<ProgrammingLanguage>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Code = "c",
                Name = "C (GCC)",
                Judge0LanguageId = 50,
                MonacoLanguage = "c",
                DefaultTemplate = "#include <stdio.h>\n\nint main() {\n    // Viết mã giải của bạn tại đây\n    return 0;\n}\n",
                IsActive = true
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "cpp",
                Name = "C++ (G++ 17)",
                Judge0LanguageId = 54,
                MonacoLanguage = "cpp",
                DefaultTemplate = "#include <iostream>\nusing namespace std;\n\nint main() {\n    ios::sync_with_stdio(false);\n    cin.tie(nullptr);\n    // Viết mã giải của bạn tại đây\n    return 0;\n}\n",
                IsActive = true
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "python",
                Name = "Python 3",
                Judge0LanguageId = 71,
                MonacoLanguage = "python",
                DefaultTemplate = "import sys\n\ndef solve():\n    # Viết mã giải của bạn tại đây\n    pass\n\nif __name__ == \"__main__\":\n    solve()\n",
                IsActive = true
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "java",
                Name = "Java (OpenJDK 17)",
                Judge0LanguageId = 62,
                MonacoLanguage = "java",
                DefaultTemplate = "import java.util.*;\n\npublic class Main {\n    public static void main(String[] args) {\n        Scanner sc = new Scanner(System.in);\n        // Viết mã giải của bạn tại đây\n    }\n}\n",
                IsActive = true
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "csharp",
                Name = "C# (.NET)",
                Judge0LanguageId = 51,
                MonacoLanguage = "csharp",
                DefaultTemplate = "using System;\n\npublic class Program {\n    public static void Main() {\n        // Viết mã giải của bạn tại đây\n    }\n}\n",
                IsActive = true
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "javascript",
                Name = "JavaScript (Node.js)",
                Judge0LanguageId = 63,
                MonacoLanguage = "javascript",
                DefaultTemplate = "const fs = require('fs');\nconst input = fs.readFileSync(0, 'utf8').trim();\n\n// Viết mã giải của bạn tại đây\n",
                IsActive = true
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "typescript",
                Name = "TypeScript",
                Judge0LanguageId = 74,
                MonacoLanguage = "typescript",
                DefaultTemplate = "import * as fs from 'fs';\nconst input: string = fs.readFileSync(0, 'utf8').trim();\n\n// Viết mã giải của bạn tại đây\n",
                IsActive = true
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "sql_sqlite",
                Name = "SQL (SQLite)",
                Judge0LanguageId = 82,
                MonacoLanguage = "sql",
                DefaultTemplate = "-- Viết câu truy vấn SQL của bạn tại đây\nSELECT * FROM users;\n",
                IsActive = true
            },
            new()
            {
                Id = Guid.NewGuid(),
                Code = "bash",
                Name = "Bash Shell Script",
                Judge0LanguageId = 46,
                MonacoLanguage = "shell",
                DefaultTemplate = "#!/bin/bash\n# Viết lệnh xử lý tại đây\n",
                IsActive = true
            }
        };

        var existingCodes = await db.ProgrammingLanguages.Select(l => l.Code).ToListAsync();
        var missing = defaultLanguages.Where(l => !existingCodes.Contains(l.Code)).ToList();

        if (missing.Count > 0)
        {
            await db.ProgrammingLanguages.AddRangeAsync(missing);
            await db.SaveChangesAsync();
        }
    }

    private static async Task SeedCategoryLanguagesAsync(CodeLearnDbContext db)
    {
        // Ánh xạ ngôn ngữ mặc định theo từng danh mục đúng với BR-16.
        var mappingRules = new Dictionary<string, string[]>
        {
            ["PROGRAMMING"] = ["c", "cpp", "python"],
            ["DSA"] = ["cpp", "python", "java", "csharp"],
            ["LANGUAGES"] = ["c", "cpp", "python", "csharp", "java", "javascript", "typescript"],
            ["FRONTEND"] = ["javascript", "typescript"],
            ["BACKEND"] = ["csharp", "java", "python", "javascript", "typescript"],
            ["DATABASE"] = ["sql_sqlite"],
            ["DEVTOOLS"] = ["bash"]
        };

        var categories = await db.Categories.ToDictionaryAsync(c => c.Code, c => c.Id);
        var languages = await db.ProgrammingLanguages.ToDictionaryAsync(l => l.Code, l => l.Id);
        var existingPairs = await db.CategoryLanguages
            .Select(cl => new { cl.CategoryId, cl.LanguageId })
            .ToListAsync();

        var toAdd = new List<CategoryLanguage>();
        foreach (var (categoryCode, languageCodes) in mappingRules)
        {
            if (!categories.TryGetValue(categoryCode, out var categoryId)) continue;

            foreach (var langCode in languageCodes)
            {
                if (!languages.TryGetValue(langCode, out var languageId)) continue;

                var exists = existingPairs.Any(p => p.CategoryId == categoryId && p.LanguageId == languageId);
                if (!exists)
                {
                    toAdd.Add(new CategoryLanguage
                    {
                        CategoryId = categoryId,
                        LanguageId = languageId
                    });
                }
            }
        }

        if (toAdd.Count > 0)
        {
            await db.CategoryLanguages.AddRangeAsync(toAdd);
            await db.SaveChangesAsync();
        }
    }

    private static async Task SeedAdminUserAsync(CodeLearnDbContext db, IPasswordHasher<User> passwordHasher)
    {
        const string adminEmail = "admin@codelearn.local";
        var exists = await db.Users.AnyAsync(u => u.Email == adminEmail);
        if (exists) return;

        var admin = new User
        {
            Id = Guid.NewGuid(),
            Code = "ADM-000001",
            Role = "Admin",
            Email = adminEmail,
            FullName = "Quản trị viên CodeLearn",
            IsEmailVerified = true,
            IsLocked = false
        };
        admin.PasswordHash = passwordHasher.HashPassword(admin, "Admin@123456");

        await db.Users.AddAsync(admin);
        await db.SaveChangesAsync();
    }
}
