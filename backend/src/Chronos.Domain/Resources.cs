namespace Chronos.Domain;

/// <summary>Kind of teaching space. A course that needs a lab must be placed in a lab.</summary>
public enum RoomType
{
    Lecture = 0,
    Lab = 1
}

public class Room
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Capacity { get; set; }
    public RoomType Type { get; set; } = RoomType.Lecture;
}

/// <summary>A weekly teaching period, e.g. Monday period 1 (08:30–09:50).</summary>
public class TimeSlot
{
    public int Id { get; set; }
    /// <summary>0 = Monday … 4 = Friday.</summary>
    public int Day { get; set; }
    /// <summary>1-based period within the day.</summary>
    public int Period { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }

    public static readonly string[] DayNames = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
    public string Label => $"{DayNames[Day][..3]} P{Period} ({Start:HH\\:mm}-{End:HH\\:mm})";
}

public class Faculty
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    /// <summary>Soft limit on teaching sessions in one day.</summary>
    public int MaxSessionsPerDay { get; set; } = 3;
    public List<FacultyUnavailability> Unavailability { get; set; } = [];
    public List<FacultyPreference> Preferences { get; set; } = [];
}

/// <summary>Hard constraint: the faculty member can never teach in this slot.</summary>
public class FacultyUnavailability
{
    public int Id { get; set; }
    public int FacultyId { get; set; }
    public int TimeSlotId { get; set; }
}

/// <summary>Soft constraint: positive weight = prefers the slot, negative = would rather avoid it.</summary>
public class FacultyPreference
{
    public int Id { get; set; }
    public int FacultyId { get; set; }
    public int TimeSlotId { get; set; }
    public int Weight { get; set; }
}

/// <summary>A student cohort that attends classes together, e.g. BSE-5B.</summary>
public class Section
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Program { get; set; } = string.Empty;
    public int Semester { get; set; }
    public int StudentCount { get; set; }
}

public class Course
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int CreditHours { get; set; } = 3;
    public RoomType RequiredRoomType { get; set; } = RoomType.Lecture;
}

/// <summary>A course taught to one section by one faculty member, a number of times per week.</summary>
public class CourseOffering
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public Course? Course { get; set; }
    public int SectionId { get; set; }
    public Section? Section { get; set; }
    public int FacultyId { get; set; }
    public Faculty? Faculty { get; set; }
    public int SessionsPerWeek { get; set; } = 2;
}
