using Chronos.Domain;
using Chronos.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Infrastructure.Services;

/// <summary>An error the user can fix. The API turns it into a 400/404/409 with this message.</summary>
public class AppException(string message, int statusCode = 400, object? details = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public object? Details { get; } = details;

    public static AppException NotFound(string what) => new($"{what} was not found.", 404);
    public static AppException Conflict(string message, object? details = null) => new(message, 409, details);
}

/// <summary>The person performing the current request, used for audit and notifications.</summary>
public interface ICurrentUser
{
    string Username { get; }
    string Role { get; }
    int? FacultyId { get; }
    int? SectionId { get; }
}

public class AuditService(ChronosDbContext db, ICurrentUser user)
{
    /// <summary>Adds an audit entry; it is saved with the caller's next SaveChanges.</summary>
    public void Record(string action, string entity, int? entityId, string details) =>
        db.AuditEntries.Add(new AuditEntry { User = user.Username, Action = action, Entity = entity, EntityId = entityId, Details = details, At = DateTime.UtcNow });
}

public class NotificationService(ChronosDbContext db)
{
    public void Broadcast(string title, string message) =>
        db.Notifications.Add(new Notification { Title = title, Message = message });

    /// <summary>Notifies faculty and students whose classes moved between two versions.</summary>
    public async Task NotifyAffectedAsync(Timetable before, Timetable after, string title)
    {
        var old = before.Sessions.ToDictionary(s => (s.OfferingId, s.SessionIndex));
        var moved = after.Sessions.Where(s => !old.TryGetValue((s.OfferingId, s.SessionIndex), out var o)
                                               || o.TimeSlotId != s.TimeSlotId || o.RoomId != s.RoomId)
                                  .Select(s => s.OfferingId).ToHashSet();
        if (moved.Count == 0) return;

        var offerings = await db.Offerings.Include(o => o.Course).Where(o => moved.Contains(o.Id)).ToListAsync();
        var users = await db.Users.Where(u => u.FacultyId != null || u.SectionId != null).ToListAsync();
        foreach (var u in users)
        {
            var mine = offerings.Where(o => o.FacultyId == u.FacultyId || o.SectionId == u.SectionId).Select(o => o.Course!.Code).Distinct().ToList();
            if (mine.Count > 0)
                db.Notifications.Add(new Notification
                {
                    UserId = u.Id,
                    Title = title,
                    Message = $"Your exam schedule changed for {string.Join(", ", mine)}. Open My Exams to see the new date, sitting and room."
                });
        }
    }
}
