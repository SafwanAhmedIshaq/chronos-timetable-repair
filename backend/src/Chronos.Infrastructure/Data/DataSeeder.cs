using Chronos.Domain;
using Chronos.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Infrastructure.Data;

/// <summary>
/// Synthetic final-exam data for one Software Engineering department: 8 sections over four
/// semesters, 20 courses (one paper each per section = 40 exams), 14 faculty invigilators,
/// 11 exam rooms and a 6-day exam week with three sittings a day.
/// </summary>
public static class DataSeeder
{
    public const string DemoPassword = "Chronos@123";

    public static async Task SeedAsync(ChronosDbContext db)
    {
        if (await db.Rooms.AnyAsync()) return;

        // Exam sittings: Monday–Saturday, three 2-hour papers a day.
        var periods = new (TimeOnly Start, TimeOnly End)[]
        {
            (new(9, 0), new(11, 0)), (new(12, 0), new(14, 0)), (new(15, 0), new(17, 0))
        };
        var slots = new List<TimeSlot>();
        for (var day = 0; day < 6; day++)
            for (var p = 0; p < periods.Length; p++)
                slots.Add(new TimeSlot { Day = day, Period = p + 1, Start = periods[p].Start, End = periods[p].End });
        db.TimeSlots.AddRange(slots);

        var rooms = new List<Room>
        {
            new() { Code = "R-101", Name = "Lecture Room 101", Capacity = 55 },
            new() { Code = "R-102", Name = "Lecture Room 102", Capacity = 55 },
            new() { Code = "R-103", Name = "Lecture Room 103", Capacity = 50 },
            new() { Code = "R-201", Name = "Lecture Room 201", Capacity = 50 },
            new() { Code = "R-202", Name = "Lecture Room 202", Capacity = 45 },
            new() { Code = "R-203", Name = "Lecture Room 203", Capacity = 45 },
            new() { Code = "R-301", Name = "Seminar Hall", Capacity = 80 },
            new() { Code = "R-302", Name = "Lecture Room 302", Capacity = 40 },
            new() { Code = "LAB-1", Name = "Software Lab 1", Capacity = 50, Type = RoomType.Lab },
            new() { Code = "LAB-2", Name = "Software Lab 2", Capacity = 45, Type = RoomType.Lab },
            new() { Code = "LAB-3", Name = "Networks Lab", Capacity = 40, Type = RoomType.Lab },
        };
        db.Rooms.AddRange(rooms);

        var sections = new List<Section>
        {
            new() { Code = "BSE-1A", Program = "BS Software Engineering", Semester = 1, StudentCount = 50 },
            new() { Code = "BSE-1B", Program = "BS Software Engineering", Semester = 1, StudentCount = 48 },
            new() { Code = "BSE-3A", Program = "BS Software Engineering", Semester = 3, StudentCount = 45 },
            new() { Code = "BSE-3B", Program = "BS Software Engineering", Semester = 3, StudentCount = 44 },
            new() { Code = "BSE-5A", Program = "BS Software Engineering", Semester = 5, StudentCount = 42 },
            new() { Code = "BSE-5B", Program = "BS Software Engineering", Semester = 5, StudentCount = 40 },
            new() { Code = "BSE-7A", Program = "BS Software Engineering", Semester = 7, StudentCount = 38 },
            new() { Code = "BSE-7B", Program = "BS Software Engineering", Semester = 7, StudentCount = 36 },
        };
        db.Sections.AddRange(sections);

        Course C(string code, string title, int ch, RoomType t = RoomType.Lecture) => new() { Code = code, Title = title, CreditHours = ch, RequiredRoomType = t };
        var courses = new Dictionary<int, List<Course>>
        {
            [1] = [C("CSC-110", "Programming Fundamentals", 3), C("CSL-110", "Programming Fundamentals Lab", 1, RoomType.Lab),
                   C("MTH-104", "Calculus & Analytical Geometry", 3), C("ENG-101", "Functional English", 3), C("SEN-101", "Introduction to Software Engineering", 3)],
            [3] = [C("CSC-221", "Data Structures & Algorithms", 3), C("CSL-221", "Data Structures Lab", 1, RoomType.Lab),
                   C("SEN-220", "Software Requirements Engineering", 3), C("MTH-250", "Linear Algebra", 3), C("CSC-260", "Database Systems", 3)],
            [5] = [C("SEN-311", "Software Construction", 3), C("SEL-311", "Software Construction Lab", 1, RoomType.Lab),
                   C("SEN-320", "Software Design & Architecture", 3), C("CSC-320", "Operating Systems", 3), C("SEN-330", "Human Computer Interaction", 3)],
            [7] = [C("SEN-410", "Software Project Management", 3), C("SEN-420", "Software Quality Engineering", 3),
                   C("CSC-430", "Cloud Computing", 3), C("CSL-430", "Cloud Computing Lab", 1, RoomType.Lab), C("CSC-440", "Artificial Intelligence", 3)],
        };
        db.Courses.AddRange(courses.Values.SelectMany(c => c));

        Faculty F(string name, string email, int max = 2) => new() { Name = name, Email = email, MaxSessionsPerDay = max };
        var faculty = new List<Faculty>
        {
            F("Dr. Hina Kamal", "hina.kamal@chronos.edu"),               // 0
            F("Engr. Muhammad Nauman", "m.nauman@chronos.edu", 3),       // 1
            F("Dr. Ayesha Siddiqui", "ayesha.siddiqui@chronos.edu"),    // 2
            F("Dr. Kamran Ahmed", "kamran.ahmed@chronos.edu"),          // 3
            F("Ms. Sana Tariq", "sana.tariq@chronos.edu"),              // 4
            F("Mr. Bilal Hussain", "bilal.hussain@chronos.edu", 3),      // 5
            F("Dr. Farah Naz", "farah.naz@chronos.edu"),                // 6
            F("Mr. Imran Qureshi", "imran.qureshi@chronos.edu"),        // 7
            F("Ms. Hina Javed", "hina.javed@chronos.edu"),              // 8
            F("Dr. Asad Raza", "asad.raza@chronos.edu"),                // 9
            F("Mr. Zeeshan Ali", "zeeshan.ali@chronos.edu", 3),          // 10
            F("Ms. Mahnoor Khan", "mahnoor.khan@chronos.edu"),          // 11
            F("Dr. Tariq Mehmood", "tariq.mehmood@chronos.edu"),        // 12
            F("Ms. Rabia Shah", "rabia.shah@chronos.edu"),              // 13
        };
        db.Faculty.AddRange(faculty);

        // Exam papers: (semester, course index) -> invigilating teacher per section (A, B). One paper each; lab courses sit a practical in a lab.
        var plan = new (int Sem, int Course, int FacA, int FacB, int Sessions)[]
        {
            (1, 0, 5, 5, 2), (1, 1, 10, 10, 1), (1, 2, 6, 6, 2), (1, 3, 13, 13, 2), (1, 4, 4, 11, 2),
            (3, 0, 3, 3, 2), (3, 1, 10, 1, 1), (3, 2, 2, 2, 2), (3, 3, 6, 12, 2), (3, 4, 7, 7, 2),
            (5, 0, 0, 0, 2), (5, 1, 1, 1, 1), (5, 2, 2, 9, 2), (5, 3, 8, 8, 2), (5, 4, 11, 4, 2),
            (7, 0, 9, 9, 2), (7, 1, 4, 13, 2), (7, 2, 12, 12, 2), (7, 3, 5, 1, 1), (7, 4, 3, 7, 2),
        };
        foreach (var p in plan)
        {
            var secs = sections.Where(s => s.Semester == p.Sem).OrderBy(s => s.Code).ToList();
            db.Offerings.Add(new CourseOffering { Course = courses[p.Sem][p.Course], Section = secs[0], Faculty = faculty[p.FacA], SessionsPerWeek = 1 });
            db.Offerings.Add(new CourseOffering { Course = courses[p.Sem][p.Course], Section = secs[1], Faculty = faculty[p.FacB], SessionsPerWeek = 1 });
        }

        await db.SaveChangesAsync();

        TimeSlot S(int day, int period) => slots.Single(s => s.Day == day && s.Period == period);
        // Hard availability: Dr. Kamran Ahmed cannot invigilate on Friday; Dr. Asad Raza is away for Monday morning.
        foreach (var p in Enumerable.Range(1, 3))
            db.FacultyUnavailability.Add(new FacultyUnavailability { FacultyId = faculty[3].Id, TimeSlotId = S(4, p).Id });
        db.FacultyUnavailability.Add(new FacultyUnavailability { FacultyId = faculty[9].Id, TimeSlotId = S(0, 1).Id });
        // Soft preferences: avoid the afternoon sitting, prefer mornings.
        foreach (var d in Enumerable.Range(0, 6))
        {
            db.FacultyPreferences.Add(new FacultyPreference { FacultyId = faculty[0].Id, TimeSlotId = S(d, 3).Id, Weight = -3 });
            db.FacultyPreferences.Add(new FacultyPreference { FacultyId = faculty[2].Id, TimeSlotId = S(d, 1).Id, Weight = 2 });
            db.FacultyPreferences.Add(new FacultyPreference { FacultyId = faculty[6].Id, TimeSlotId = S(d, 3).Id, Weight = -2 });
        }

        var hash = PasswordHasher.Hash(DemoPassword);
        db.Users.AddRange(
            new User { Username = "admin", DisplayName = "System Administrator", Role = Roles.Admin, PasswordHash = hash },
            new User { Username = "coordinator", DisplayName = "Academic Coordinator", Role = Roles.Coordinator, PasswordHash = hash },
            new User { Username = "hina", DisplayName = faculty[0].Name, Role = Roles.Faculty, FacultyId = faculty[0].Id, PasswordHash = hash },
            new User { Username = "nauman", DisplayName = faculty[1].Name, Role = Roles.Faculty, FacultyId = faculty[1].Id, PasswordHash = hash },
            new User { Username = "student", DisplayName = "BSE-5B Student", Role = Roles.Student, SectionId = sections[5].Id, PasswordHash = hash });

        await db.SaveChangesAsync();
    }
}
