using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TayinSepeti.Hangfire.Data;

public sealed class HangfireDbContext : IdentityDbContext<ApplicationUser>
{
    public HangfireDbContext(DbContextOptions<HangfireDbContext> options) : base(options)
    {
    }

    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobAction> JobActions => Set<JobAction>();
    public DbSet<PendingMatchSmsLog> PendingMatchSmsLogs => Set<PendingMatchSmsLog>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema("public");
        builder.UseIdentityByDefaultColumns();

        // Match tayin-api ASP.NET Identity table names in public schema
        builder.Entity<ApplicationUser>().ToTable("users");
        builder.Entity<IdentityRole>().ToTable("roles");
        builder.Entity<IdentityUserRole<string>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<string>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<string>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<string>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<string>>().ToTable("role_claims");

        builder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CreatedAtUtc).HasColumnType("timestamp with time zone");
            entity.Property(x => x.UpdatedAtUtc).HasColumnType("timestamp with time zone");
            entity.Property(x => x.ExpiresAtUtc).HasColumnType("timestamp with time zone");
            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Job>(entity =>
        {
            entity.ToTable("jobs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.UserId).HasMaxLength(450).IsRequired();
            entity.Property(x => x.CreatedAtUtc).HasColumnType("timestamp with time zone");
            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<JobAction>(entity =>
        {
            entity.ToTable("job_actions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.CreatedAtUtc).HasColumnType("timestamp with time zone");
            entity.Property(x => x.RespondedAtUtc).HasColumnType("timestamp with time zone");
            entity.HasOne(x => x.Job)
                .WithMany()
                .HasForeignKey(x => x.JobId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.RequestedJob)
                .WithMany()
                .HasForeignKey(x => x.RequestedJobId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PendingMatchSmsLog>(entity =>
        {
            entity.ToTable("pending_match_sms_log", "hangfire");
            entity.HasKey(x => x.JobActionId);
            entity.Property(x => x.JobActionId).ValueGeneratedNever();
            entity.Property(x => x.RecipientUserId).IsRequired();
            entity.Property(x => x.PhoneNumber).IsRequired();
            entity.Property(x => x.SentAtUtc).HasColumnType("timestamp with time zone");
        });
    }
}
