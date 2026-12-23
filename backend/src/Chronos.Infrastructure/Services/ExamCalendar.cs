using Microsoft.Extensions.Configuration;

namespace Chronos.Infrastructure.Services;

/// <summary>
/// Maps the exam week's day numbers (0 = Monday … 5 = Saturday) to real calendar dates.
/// The week start comes from "Exam:WeekStart" (yyyy-MM-dd); if it is not set, the exam week is
/// the next week starting on a Monday, so the demo always lies in the future.
/// </summary>
public sealed class ExamCalendar
{
    public const int ExamDays = 6;
    private readonly Func<DateOnly> today;

    public ExamCalendar(IConfiguration config) : this(config["Exam:WeekStart"], () => DateOnly.FromDateTime(DateTime.Now)) { }

    public ExamCalendar(string? configuredStart, Func<DateOnly> today)
    {
        this.today = today;
        if (DateOnly.TryParse(configuredStart, out var start)) WeekStart = start;
        else
        {
            var t = today();
            var untilMonday = ((int)DayOfWeek.Monday - (int)t.DayOfWeek + 7) % 7;
            WeekStart = t.AddDays(untilMonday == 0 ? 7 : untilMonday);
        }
    }

    public DateOnly WeekStart { get; }
    public DateOnly WeekEnd => WeekStart.AddDays(ExamDays - 1);
    public DateOnly Today => today();
    public DateOnly DateOf(int day) => WeekStart.AddDays(day);
    public string Label(int day) => DateOf(day).ToString("ddd d MMM yyyy");

    /// <summary>Checks a date entered by a user and returns its exam-day number, or an error message.</summary>
    public (int? Day, string? Error) Resolve(DateOnly date)
    {
        if (date < Today) return (null, $"The date cannot be in the past (today is {Today:d MMM yyyy}).");
        if (date.DayOfWeek == DayOfWeek.Sunday) return (null, "There are no exams on Sunday. Exams run Monday to Saturday.");
        var day = date.DayNumber - WeekStart.DayNumber;
        if (day < 0 || day >= ExamDays)
            return (null, $"The date must be inside the exam week ({WeekStart:ddd d MMM} – {WeekEnd:ddd d MMM yyyy}).");
        return (day, null);
    }
}
