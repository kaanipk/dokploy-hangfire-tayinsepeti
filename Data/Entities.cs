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
