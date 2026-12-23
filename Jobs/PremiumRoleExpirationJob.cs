using System.ComponentModel;
using Hangfire;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TayinSepeti.Hangfire.Data;

namespace TayinSepeti.Hangfire.Jobs;

public sealed class PremiumRoleExpirationJob
{
    private readonly HangfireDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<PremiumRoleExpirationJob> _logger;

    public PremiumRoleExpirationJob(
        HangfireDbContext db,
        UserManager<ApplicationUser> userManager,
        ILogger<PremiumRoleExpirationJob> logger)
    {
        _db = db;
        _userManager = userManager;
        _logger = logger;
    }

    [DisableConcurrentExecution(timeoutInSeconds: 300)]
    [AutomaticRetry(Attempts = 2)]
    [DisplayName("Süresi Dolan (1 Yıl+) Premium Rollerini Kaldır")]
    public async Task<string> ExecuteAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var premiumUsers = await _userManager.GetUsersInRoleAsync(RoleNames.Premium);

        if (premiumUsers.Count == 0)
        {
            const string emptySummary = "Kontrol edilen Premium: 0 | Rolü kaldırılan: 0 | Aktif kalan: 0 | Ödemesiz atlanan: 0 | Hatalı: 0";
            _logger.LogInformation("{Summary}", emptySummary);
            return emptySummary;
        }

        var userIds = premiumUsers.Select(u => u.Id).ToList();

        var successfulPayments = await _db.Payments
            .AsNoTracking()
            .Where(p => userIds.Contains(p.UserId) && p.Status == PaymentStatus.Success)
            .Select(p => new
            {
                p.UserId,
                p.CreatedAtUtc,
                p.UpdatedAtUtc,
                p.ExpiresAtUtc
            })
            .ToListAsync(ct);

        var paymentsByUser = successfulPayments
            .GroupBy(p => p.UserId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var removedCount = 0;
        var stillActiveCount = 0;
        var skippedNoPaymentCount = 0;
        var failedCount = 0;

        foreach (var user in premiumUsers)
        {
            if (!paymentsByUser.TryGetValue(user.Id, out var userPayments) || userPayments.Count == 0)
            {
                skippedNoPaymentCount++;
                _logger.LogInformation(
                    "Premium kullanıcı için başarılı ödeme kaydı bulunamadı (manuel/VIP korundu). UserId={UserId}, FullName={FullName}",
                    user.Id,
                    $"{user.Name} {user.Surname}".Trim());
                continue;
            }

            var latestPayment = userPayments
                .Select(p => new
                {
                    PaymentDateUtc = p.UpdatedAtUtc ?? p.CreatedAtUtc,
                    ExpiryUtc = p.ExpiresAtUtc ?? (p.UpdatedAtUtc ?? p.CreatedAtUtc).AddYears(1)
                })
                .OrderByDescending(x => x.ExpiryUtc)
                .First();

            if (latestPayment.ExpiryUtc > now)
            {
                stillActiveCount++;
                continue;
            }

            var result = await _userManager.RemoveFromRoleAsync(user, RoleNames.Premium);
            if (result.Succeeded)
            {
                removedCount++;
                _logger.LogInformation(
                    "Süresi dolan Premium rolü kaldırıldı. UserId={UserId}, FullName={FullName}, LastPaymentUtc={PaymentDateUtc:O}, ExpiryUtc={ExpiryUtc:O}",
                    user.Id,
                    $"{user.Name} {user.Surname}".Trim(),
                    latestPayment.PaymentDateUtc,
                    latestPayment.ExpiryUtc);
            }
            else
            {
                failedCount++;
                _logger.LogError(
                    "Premium rolü kaldırılamadı. UserId={UserId}, Errors={Errors}",
                    user.Id,
                    string.Join("; ", result.Errors.Select(e => e.Description)));
            }
        }

        var summary = $"Kontrol edilen Premium: {premiumUsers.Count} | Rolü kaldırılan: {removedCount} | Aktif kalan: {stillActiveCount} | Ödemesiz atlanan: {skippedNoPaymentCount} | Hatalı: {failedCount}";
        _logger.LogInformation("{Summary}", summary);
        return summary;
    }
}
