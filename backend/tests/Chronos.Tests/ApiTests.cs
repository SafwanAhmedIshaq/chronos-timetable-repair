using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Chronos.Tests;

/// <summary>Hosts the real API in memory on a fresh SQLite file, with the seeded department.</summary>
public class ChronosApiFactory : WebApplicationFactory<Program>
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), $"chronos-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Chronos", $"Data Source={_db}");
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("Solver:TimeLimitSeconds", "20");
    }
}

public class ApiTests(ChronosApiFactory factory) : IClassFixture<ChronosApiFactory>
{
    private async Task<HttpClient> LoginAsync(string user)
    {
        var client = factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { username = user, password = "Chronos@123" });
        res.EnsureSuccessStatusCode();
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task Wrong_password_is_rejected()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "nope" });
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Students_cannot_change_resources_or_see_drafts()
    {
        var student = await LoginAsync("student");
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync("/api/rooms", new { code = "X-1", capacity = 10 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/timetables")).StatusCode);
    }

    [Fact]
    public async Task Initial_timetable_is_published_and_conflict_free()
    {
        var admin = await LoginAsync("admin");
        var dash = await admin.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(JsonValueKind.Object, dash.GetProperty("published").ValueKind);
        Assert.Equal(0, dash.GetProperty("hardConflicts").GetInt32());
        Assert.Equal(40, dash.GetProperty("counts").GetProperty("sessions").GetInt32());
    }

    [Fact]
    public async Task Disruption_repair_and_approval_publishes_a_new_version()
    {
        var admin = await LoginAsync("admin");
        var published = await admin.GetFromJsonAsync<JsonElement>("/api/timetables/published");
        var first = published.GetProperty("sessions")[0];

        // Close the room of the first session for that whole day.
        var created = await admin.PostAsJsonAsync("/api/disruptions", new
        {
            type = "RoomClosure", roomId = first.GetProperty("roomId").GetInt32(), day = first.GetProperty("day").GetInt32(), reason = "Test closure"
        });
        created.EnsureSuccessStatusCode();

        var batchRes = await admin.PostAsJsonAsync("/api/repairs", new { timeLimitSeconds = 20, strategies = new[] { "MinimalPerturbation", "Greedy" } });
        batchRes.EnsureSuccessStatusCode();
        var batch = await batchRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(batch.GetProperty("baseHardConflicts").GetInt32() > 0);

        var mpp = batch.GetProperty("proposals").EnumerateArray().First(p => p.GetProperty("strategy").GetString() == "MinimalPerturbation");
        Assert.True(mpp.GetProperty("feasible").GetBoolean());

        var approve = await admin.PostAsync($"/api/repairs/{mpp.GetProperty("id").GetInt32()}/approve", null);
        approve.EnsureSuccessStatusCode();

        var dash = await admin.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(0, dash.GetProperty("hardConflicts").GetInt32());
        Assert.NotEqual(published.GetProperty("summary").GetProperty("id").GetInt32(), dash.GetProperty("published").GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Disruption_with_a_past_date_is_rejected_and_a_valid_date_is_accepted()
    {
        var admin = await LoginAsync("admin");
        var cal = await admin.GetFromJsonAsync<JsonElement>("/api/calendar");
        var today = DateOnly.Parse(cal.GetProperty("today").GetString()!);
        var weekStart = DateOnly.Parse(cal.GetProperty("weekStart").GetString()!);
        var faculty = (await admin.GetFromJsonAsync<JsonElement>("/api/faculty"))[0].GetProperty("id").GetInt32();

        var past = await admin.PostAsJsonAsync("/api/disruptions", new { type = "FacultyAbsence", facultyId = faculty, date = today.AddDays(-1).ToString("yyyy-MM-dd"), reason = "Past date" });
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);
        Assert.Contains("past", await past.Content.ReadAsStringAsync());

        var ok = await admin.PostAsJsonAsync("/api/disruptions", new { type = "FacultyAbsence", facultyId = faculty, date = weekStart.AddDays(2).ToString("yyyy-MM-dd"), reason = "Valid date" });
        ok.EnsureSuccessStatusCode();
        var created = await ok.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, created.GetProperty("day").GetInt32()); // Wednesday of the exam week
        await admin.DeleteAsync($"/api/disruptions/{created.GetProperty("id").GetInt32()}");
    }
}
