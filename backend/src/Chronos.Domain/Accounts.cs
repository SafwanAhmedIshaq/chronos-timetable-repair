namespace Chronos.Domain;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Coordinator = "Coordinator";
    public const string Faculty = "Faculty";
    public const string Student = "Student";

    /// <summary>Roles allowed to change resources and timetables.</summary>
    public const string Staff = Admin + "," + Coordinator;
    public static readonly string[] All = [Admin, Coordinator, Faculty, Student];
}

public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = Roles.Student;
    /// <summary>Set for faculty accounts: links the login to the teaching record.</summary>
    public int? FacultyId { get; set; }
    /// <summary>Set for student accounts: the section whose timetable they follow.</summary>
    public int? SectionId { get; set; }
}

public class Notification
{
    public int Id { get; set; }
    /// <summary>Recipient; null means broadcast to everyone.</summary>
    public int? UserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditEntry
{
    public int Id { get; set; }
    public string User { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Entity { get; set; } = string.Empty;
    public int? EntityId { get; set; }
    public string Details { get; set; } = string.Empty;
    public DateTime At { get; set; } = DateTime.UtcNow;
}
