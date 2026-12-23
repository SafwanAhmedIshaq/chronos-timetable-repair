using Chronos.Infrastructure.Services;
using Xunit;

namespace Chronos.Tests;

public class ExamCalendarTests
{
    // "Today" is fixed at Wednesday 23 Dec 2026, so the exam week is Mon 28 Dec – Sat 2 Jan.
    private static ExamCalendar Calendar() => new(null, () => new DateOnly(2026, 12, 23));

    [Fact]
    public void Exam_week_starts_on_the_next_Monday()
    {
        var c = Calendar();
        Assert.Equal(new DateOnly(2026, 12, 28), c.WeekStart);
        Assert.Equal(new DateOnly(2027, 1, 2), c.WeekEnd);
    }

    [Fact]
    public void Past_dates_Sundays_and_dates_outside_the_exam_week_are_rejected()
    {
        var c = Calendar();
        Assert.Contains("past", c.Resolve(new DateOnly(2026, 12, 22)).Error);
        Assert.Contains("Sunday", c.Resolve(new DateOnly(2027, 1, 3)).Error);
        Assert.Contains("exam week", c.Resolve(new DateOnly(2027, 1, 20)).Error);
        Assert.Equal(3, c.Resolve(new DateOnly(2026, 12, 31)).Day); // Thursday = exam day 3
    }
}
