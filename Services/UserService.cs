using AegisCore.Models;
using static BCrypt.Net.BCrypt;

namespace AegisCore.Services;

public class UserService
{
    private readonly JsonDataStore _store;
    private readonly ILogger<UserService> _logger;

    public UserService(JsonDataStore store, ILogger<UserService> logger, IConfiguration config)
    {
        _store = store;
        _logger = logger;
        SeedAdmin(config);
    }

    private void SeedAdmin(IConfiguration config)
    {
        var users = _store.Users;
        if (users.Any(u => u.Role == RoleNames.Administrator)) return;

        var password = config["Security:DefaultAdminPassword"] ?? "admin123";
        users.Add(new AppUser
        {
            UserName = "admin",
            Email = "admin@local",
            FullName = "Администратор системы",
            Role = RoleNames.Administrator,
            PasswordHash = HashPassword(password, 11),
            IsActive = true
        });
        _store.SaveUsers(users);
        _logger.LogWarning("Создан сид-администратор admin. Смените пароль после первого входа!");
    }

    public List<AppUser> GetAll(string? search = null, string? role = null, string? department = null, bool? active = null)
    {
        var q = _store.Users.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(u => u.UserName.Contains(search, StringComparison.OrdinalIgnoreCase)
                          || u.FullName.Contains(search, StringComparison.OrdinalIgnoreCase)
                          || u.Email.Contains(search, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(role)) q = q.Where(u => u.Role == role);
        if (!string.IsNullOrWhiteSpace(department)) q = q.Where(u => u.Department == department);
        if (active.HasValue) q = q.Where(u => u.IsActive == active.Value);
        return q.OrderByDescending(u => u.CreatedAt).ToList();
    }

    public AppUser? GetById(string id) => _store.Users.FirstOrDefault(u => u.Id == id);

    public AppUser? Validate(string usernameOrEmail, string password)
    {
        var user = _store.Users.FirstOrDefault(u =>
            u.UserName.Equals(usernameOrEmail, StringComparison.OrdinalIgnoreCase) ||
            u.Email.Equals(usernameOrEmail, StringComparison.OrdinalIgnoreCase));
        if (user == null || !user.IsActive) return null;
        try { return Verify(password, user.PasswordHash) ? user : null; }
        catch { return null; }
    }

    public void TouchLogin(string id)
    {
        var users = _store.Users;
        var u = users.FirstOrDefault(x => x.Id == id);
        if (u == null) return;
        u.LastLoginAt = DateTime.Now;
        _store.SaveUsers(users);
    }

    public (bool ok, string? error) Create(string userName, string email, string password,
        string fullName, string role, string? department, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
            return (false, "Логин и пароль обязательны");
        if (password.Length < 8) return (false, "Пароль должен быть не короче 8 символов");
        if (!RoleNames.All.Contains(role)) return (false, "Недопустимая роль");

        var users = _store.Users;
        if (users.Any(u => u.UserName.Equals(userName, StringComparison.OrdinalIgnoreCase)))
            return (false, "Логин уже занят");
        if (!string.IsNullOrWhiteSpace(email) && users.Any(u => u.Email.Equals(email, StringComparison.OrdinalIgnoreCase)))
            return (false, "Email уже занят");

        users.Add(new AppUser
        {
            UserName = userName.Trim(),
            Email = email?.Trim() ?? "",
            FullName = fullName?.Trim() ?? "",
            Role = role,
            Department = department,
            IsActive = isActive,
            PasswordHash = HashPassword(password, 11)
        });
        _store.SaveUsers(users);
        return (true, null);
    }

    public (bool ok, string? error) Update(string id, string? fullName, string? email,
        string? role, string? department, bool? isActive, string currentUserId)
    {
        var users = _store.Users;
        var u = users.FirstOrDefault(x => x.Id == id);
        if (u == null) return (false, "Пользователь не найден");
        if (role != null && !RoleNames.All.Contains(role)) return (false, "Недопустимая роль");

        if (isActive == false && u.Id == currentUserId)
            return (false, "Нельзя деактивировать самого себя");
        if ((isActive == false || (role != null && role != RoleNames.Administrator)) && u.Role == RoleNames.Administrator)
        {
            var otherAdmins = users.Count(x => x.Role == RoleNames.Administrator && x.IsActive && x.Id != id);
            if (otherAdmins == 0) return (false, "Нельзя удалить/понизить последнего активного администратора");
        }

        if (fullName != null) u.FullName = fullName;
        if (email != null) u.Email = email;
        if (role != null) u.Role = role;
        if (department != null) u.Department = department;
        if (isActive.HasValue) u.IsActive = isActive.Value;
        _store.SaveUsers(users);
        return (true, null);
    }

    public (bool ok, string? error) Delete(string id, string currentUserId)
    {
        if (id == currentUserId) return (false, "Нельзя удалить самого себя");
        var users = _store.Users;
        var u = users.FirstOrDefault(x => x.Id == id);
        if (u == null) return (false, "Пользователь не найден");
        if (u.Role == RoleNames.Administrator &&
            users.Count(x => x.Role == RoleNames.Administrator && x.IsActive && x.Id != id) == 0)
            return (false, "Нельзя удалить последнего активного администратора");

        u.IsActive = false; // мягкое удаление
        _store.SaveUsers(users);
        return (true, null);
    }

    public (bool ok, string? error) ChangePassword(string id, string current, string newPassword)
    {
        if (newPassword.Length < 8) return (false, "Пароль должен быть не короче 8 символов");
        var users = _store.Users;
        var u = users.FirstOrDefault(x => x.Id == id);
        if (u == null) return (false, "Пользователь не найден");
        if (!Verify(current, u.PasswordHash)) return (false, "Текущий пароль неверен");
        u.PasswordHash = HashPassword(newPassword, 11);
        u.PasswordChangedAt = DateTime.Now;
        _store.SaveUsers(users);
        return (true, null);
    }

    public (bool ok, string? error) ResetPassword(string id, string newPassword)
    {
        if (newPassword.Length < 8) return (false, "Пароль должен быть не короче 8 символов");
        var users = _store.Users;
        var u = users.FirstOrDefault(x => x.Id == id);
        if (u == null) return (false, "Пользователь не найден");
        u.PasswordHash = HashPassword(newPassword, 11);
        u.PasswordChangedAt = DateTime.Now;
        _store.SaveUsers(users);
        return (true, null);
    }

    public object Stats()
    {
        var users = _store.Users;
        return new
        {
            total = users.Count,
            active = users.Count(u => u.IsActive),
            byRole = RoleNames.All.Select(r => new { role = r, count = users.Count(u => u.Role == r) })
        };
    }
}