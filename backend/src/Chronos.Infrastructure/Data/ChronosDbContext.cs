using Chronos.Domain;
using Microsoft.EntityFrameworkCore;

namespace Chronos.Infrastructure.Data;

public class ChronosDbContext(DbContextOptions<ChronosDbContext> options) : DbContext(options)
{
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<TimeSlot> TimeSlots => Set<TimeSlot>();
    public DbSet<Faculty> Faculty => Set<Faculty>();
    public DbSet<FacultyUnavailability> FacultyUnavailability => Set<FacultyUnavailability>();
    public DbSet<FacultyPreference> FacultyPreferences => Set<FacultyPreference>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseOffering> Offerings => Set<CourseOffering>();
    public DbSet<Timetable> Timetables => Set<Timetable>();
    public DbSet<ScheduledSession> ScheduledSessions => Set<ScheduledSession>();
    public DbSet<Disruption> Disruptions => Set<Disruption>();
    public DbSet<RepairProposal> RepairProposals => Set<RepairProposal>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Room>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100);
        });
        b.Entity<TimeSlot>(e =>
        {
            e.HasIndex(x => new { x.Day, x.Period }).IsUnique();
            e.Ignore(x => x.Label);
        });
        b.Entity<Faculty>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Email).HasMaxLength(150);
            e.HasMany(x => x.Unavailability).WithOne().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Preferences).WithOne().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<FacultyUnavailability>(e =>
        {
            e.HasIndex(x => new { x.FacultyId, x.TimeSlotId }).IsUnique();
            e.HasOne<TimeSlot>().WithMany().HasForeignKey(x => x.TimeSlotId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<FacultyPreference>(e =>
        {
            e.HasIndex(x => new { x.FacultyId, x.TimeSlotId }).IsUnique();
            e.HasOne<TimeSlot>().WithMany().HasForeignKey(x => x.TimeSlotId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Section>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Program).HasMaxLength(50);
        });
        b.Entity<Course>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Title).HasMaxLength(150).IsRequired();
        });
        b.Entity<CourseOffering>(e =>
        {
            e.HasIndex(x => new { x.CourseId, x.SectionId }).IsUnique();
            e.HasOne(x => x.Course).WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Section).WithMany().HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Timetable>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Origin).HasMaxLength(100);
            e.HasIndex(x => x.Status);
            e.HasMany(x => x.Sessions).WithOne().HasForeignKey(x => x.TimetableId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ScheduledSession>(e =>
        {
            e.HasIndex(x => new { x.TimetableId, x.OfferingId, x.SessionIndex }).IsUnique();
            e.HasOne(x => x.Offering).WithMany().HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.TimeSlot).WithMany().HasForeignKey(x => x.TimeSlotId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Room).WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Disruption>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasOne(x => x.Faculty).WithMany().HasForeignKey(x => x.FacultyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Room).WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.TimeSlot).WithMany().HasForeignKey(x => x.TimeSlotId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<RepairProposal>(e =>
        {
            e.HasIndex(x => x.BatchId);
            e.Property(x => x.Message).HasMaxLength(2000);
        });
        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Username).HasMaxLength(50).IsRequired();
            e.Property(x => x.Role).HasMaxLength(20);
        });
        b.Entity<Notification>(e => e.HasIndex(x => x.UserId));
        b.Entity<AuditEntry>(e => e.HasIndex(x => x.At));
    }
}
