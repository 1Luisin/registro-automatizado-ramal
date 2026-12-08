using Microsoft.EntityFrameworkCore;
using SCMJF.Telefonia.Core.Entities;

namespace SCMJF.Telefonia.Infrastructure.Data;

public sealed class TelefoniaDbContext(DbContextOptions<TelefoniaDbContext> options) : DbContext(options)
{
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<RawEvent> RawEvents => Set<RawEvent>();
    public DbSet<Call> Calls => Set<Call>();
    public DbSet<HoldInterval> HoldIntervals => Set<HoldInterval>();
    public DbSet<Contact> Contacts => Set<Contact>();
    public DbSet<CommandAudit> CommandAudits => Set<CommandAudit>();
    public DbSet<CallServiceRecord> CallServiceRecords => Set<CallServiceRecord>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTimeOffset>()
            .HaveConversion<UtcDateTimeOffsetToTicksConverter>();
        configurationBuilder.Properties<DateTimeOffset?>()
            .HaveConversion<UtcNullableDateTimeOffsetToTicksConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigureDevice(modelBuilder.Entity<Device>());
        ConfigureRawEvent(modelBuilder.Entity<RawEvent>());
        ConfigureCall(modelBuilder.Entity<Call>());
        ConfigureHoldInterval(modelBuilder.Entity<HoldInterval>());
        ConfigureContact(modelBuilder.Entity<Contact>());
        ConfigureCommandAudit(modelBuilder.Entity<CommandAudit>());
        ConfigureCallServiceRecord(modelBuilder.Entity<CallServiceRecord>());
    }

    private static void ConfigureDevice(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Device> entity)
    {
        entity.ToTable("Devices");
        entity.HasKey(value => value.Id);
        entity.Property(value => value.Name).HasMaxLength(160).IsRequired();
        entity.Property(value => value.MacAddress).HasMaxLength(32).IsRequired();
        entity.Property(value => value.IpAddress).HasMaxLength(64).IsRequired();
        entity.Property(value => value.LocalExtension).HasMaxLength(80).IsRequired();
        entity.Property(value => value.Model).HasMaxLength(100);
        entity.Property(value => value.Firmware).HasMaxLength(100);
        entity.Property(value => value.AllowedSourceIp).HasMaxLength(64);
        entity.Property(value => value.AnswerCommand).HasMaxLength(50).IsRequired();
        entity.Property(value => value.RejectCommand).HasMaxLength(50).IsRequired();
        entity.Property(value => value.EndCommand).HasMaxLength(50).IsRequired();
        entity.Property(value => value.SpeakerCommand).HasMaxLength(50).IsRequired();
        entity.Property(value => value.OkCommand).HasMaxLength(50).IsRequired();
        entity.Property(value => value.HoldCommand).HasMaxLength(50).IsRequired();
        entity.Property(value => value.ResumeCommand).HasMaxLength(50).IsRequired();
        entity.HasIndex(value => value.MacAddress).IsUnique();
        entity.HasIndex(value => value.AllowedSourceIp)
            .IsUnique()
            .HasFilter("\"IsEnabled\" = 1 AND \"AllowedSourceIp\" IS NOT NULL");
        entity.HasIndex(value => value.IpAddress);
        entity.HasIndex(value => value.LocalExtension);
        entity.HasIndex(value => value.IsEnabled);
    }

    private static void ConfigureRawEvent(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<RawEvent> entity)
    {
        entity.ToTable("RawEvents");
        entity.HasKey(value => value.Id);
        entity.Property(value => value.RawEventName).HasMaxLength(80).IsRequired();
        entity.Property(value => value.CallId).HasMaxLength(256);
        entity.Property(value => value.RemoteIp).HasMaxLength(64);
        entity.Property(value => value.QueryString).IsRequired();
        entity.Property(value => value.ParametersJson).IsRequired();
        entity.Property(value => value.ProcessingError).HasMaxLength(1000);
        entity.HasIndex(value => value.CallId);
        entity.HasIndex(value => value.ReceivedAtUtc);
        entity.HasIndex(value => value.EventType);
        entity.HasIndex(value => value.ProcessingStatus);
        entity.HasOne<Device>().WithMany().HasForeignKey(value => value.DeviceId).OnDelete(DeleteBehavior.SetNull);
    }

    private static void ConfigureCall(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Call> entity)
    {
        entity.ToTable("Calls");
        entity.HasKey(value => value.Id);
        entity.Property(value => value.CallId).HasMaxLength(256).IsRequired();
        entity.Property(value => value.LocalExtension).HasMaxLength(100);
        entity.Property(value => value.RemoteExtension).HasMaxLength(160);
        entity.Property(value => value.DisplayedRemoteName).HasMaxLength(300);
        entity.Property(value => value.CallerIdRaw).HasMaxLength(500);
        entity.Property(value => value.LocalUriRaw).HasMaxLength(1000);
        entity.Property(value => value.RemoteUriRaw).HasMaxLength(1000);
        entity.HasIndex(value => new { value.DeviceId, value.CallId, value.CorrelationOccurrence }).IsUnique();
        entity.HasIndex(value => value.CallId);
        entity.HasIndex(value => value.StartedAtUtc);
        entity.HasIndex(value => value.LocalExtension);
        entity.HasIndex(value => value.RemoteExtension);
        entity.HasIndex(value => value.Status);
        entity.HasIndex(value => value.Direction);
        entity.HasOne<Device>().WithMany().HasForeignKey(value => value.DeviceId).OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(value => value.HoldIntervals).WithOne().HasForeignKey(value => value.CallId).OnDelete(DeleteBehavior.Cascade);
    }

    private static void ConfigureHoldInterval(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<HoldInterval> entity)
    {
        entity.ToTable("HoldIntervals");
        entity.HasKey(value => value.Id);
        entity.HasIndex(value => value.CallId);
    }

    private static void ConfigureContact(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Contact> entity)
    {
        entity.ToTable("Contacts");
        entity.HasKey(value => value.Id);
        entity.Property(value => value.Extension).HasMaxLength(160).IsRequired();
        entity.Property(value => value.Name).HasMaxLength(300).IsRequired();
        entity.Property(value => value.Department).HasMaxLength(200);
        entity.Property(value => value.Notes).HasMaxLength(2000);
        entity.HasIndex(value => value.Extension);
        entity.HasIndex(value => value.Name);
        entity.HasIndex(value => value.IsActive);
    }

    private static void ConfigureCommandAudit(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<CommandAudit> entity)
    {
        entity.ToTable("CommandAudit");
        entity.HasKey(value => value.Id);
        entity.Property(value => value.CommandValue).HasMaxLength(100).IsRequired();
        entity.Property(value => value.Result).HasMaxLength(500);
        entity.Property(value => value.ErrorMessageSanitized).HasMaxLength(1000);
        entity.HasIndex(value => value.DeviceId);
        entity.HasIndex(value => value.CallId);
        entity.HasIndex(value => value.RequestedAtUtc);
        entity.HasOne<Device>().WithMany().HasForeignKey(value => value.DeviceId).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureCallServiceRecord(
        Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<CallServiceRecord> entity)
    {
        entity.ToTable("CallServiceRecords");
        entity.HasKey(value => value.Id);
        entity.Property(value => value.Registration).HasMaxLength(80).IsRequired();
        entity.Property(value => value.Sector).HasMaxLength(200).IsRequired();
        entity.Property(value => value.AttendanceType).HasMaxLength(80).IsRequired();
        entity.Property(value => value.IpOrCode).HasMaxLength(120);
        entity.Property(value => value.Report).HasMaxLength(4000).IsRequired();
        entity.Property(value => value.Locality).HasMaxLength(160).IsRequired();
        entity.Property(value => value.Service).HasMaxLength(240).IsRequired();
        entity.Property(value => value.PerformedService).HasMaxLength(2000).IsRequired();
        entity.Property(value => value.OracleSyncStatus).HasMaxLength(32).IsRequired();
        entity.Property(value => value.OracleIntegrationKey).HasMaxLength(50);
        entity.Property(value => value.OracleOperatorUser).HasMaxLength(30);
        entity.Property(value => value.OracleSyncError).HasMaxLength(1000);
        entity.HasIndex(value => value.CallId).IsUnique();
        entity.HasIndex(value => value.Registration);
        entity.HasIndex(value => value.Sector);
        entity.HasIndex(value => value.Locality);
        entity.HasIndex(value => value.Service);
        entity.HasIndex(value => value.OracleSyncStatus);
        entity.HasIndex(value => value.OracleIntegrationKey);
        entity.HasOne<Call>()
            .WithOne()
            .HasForeignKey<CallServiceRecord>(value => value.CallId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
