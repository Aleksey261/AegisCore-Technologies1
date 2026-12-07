namespace AegisCore.Models;

public static class RoleNames
{
    public const string Administrator = "Administrator";
    public const string Auditor = "Auditor";
    public const string Analyst = "Analyst";
    public const string User = "User";

    public static readonly string[] All = { Administrator, Auditor, Analyst, User };

    public static string DisplayName(string role) => role switch
    {
        Administrator => "Администратор",
        Auditor => "Аудитор",
        Analyst => "Аналитик",
        User => "Пользователь",
        _ => role
    };
}

public class AppUser
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string UserName { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Role { get; set; } = RoleNames.User;
    public string? Department { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastLoginAt { get; set; }
    public DateTime? PasswordChangedAt { get; set; }
}

public class ActivityLogEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string? UserId { get; set; }
    public string? UserName { get; set; }
    public string Action { get; set; } = "";
    public string Module { get; set; } = "";
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
}