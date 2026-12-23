using Microsoft.AspNetCore.Identity;

namespace TayinSepeti.Hangfire.Data;

public static class RoleNames
{
    public const string Admin = "Admin";
    public const string Premium = "Premium";
    public const string Mutemet = "Mutemet";
}

public enum PaymentStatus
{
    Created = 0,
    Failure = 1,
    Success = 2
}

public enum JobActionStatus
{
    Pending = 0,
    Rejected = 1,
    Approved = 2
}

public class ApplicationUser : IdentityUser
{
    public string Name { get; set; } = string.Empty;
    public string Surname { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Payment
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public PaymentStatus Status { get; set; } = PaymentStatus.Created;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }

    public ApplicationUser User { get; set; } = null!;
}

public class Job
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ApplicationUser User { get; set; } = null!;
}

public class JobAction
{
    public int Id { get; set; }
    public int JobId { get; set; }
    public int RequestedJobId { get; set; }
    public JobActionStatus Status { get; set; } = JobActionStatus.Pending;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? RespondedAtUtc { get; set; }

    public Job Job { get; set; } = null!;
    public Job RequestedJob { get; set; } = null!;
}

public class PendingMatchSmsLog
{
    public int JobActionId { get; set; }
    public string RecipientUserId { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
    public string? ProviderResponse { get; set; }
}
