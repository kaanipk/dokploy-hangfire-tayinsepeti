using System.ComponentModel;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using TayinSepeti.Hangfire.Data;

namespace TayinSepeti.Hangfire.Jobs;

public sealed class PremiumRoleExpirationJob
{
    private const int BatchSize = 500;

    private readonly HangfireDbContext _db;
    private readonly ILogger<PremiumRoleExpirationJob> _logger;

    public PremiumRoleExpirationJob(
        HangfireDbContext db,
        ILogger<PremiumRoleExpirationJob> logger)
    {
        _db = db;
        _logger = logger;
    }

    [DisableConcurrentExecution(timeoutInSeconds: 300)]
    [AutomaticRetry(Attempts = 2)]
    [DisplayName("Süresi Dolan (1 Yıl+) Premium Rollerini Kaldır")]
    public async Task<string> ExecuteAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        var premiumRoleIds = await _db.Roles
            .AsNoTracking()
            .Where(r => r.NormalizedName == "PREMIUM" || r.Name == RoleNames.Premium)
            .Select(r => r.Id)
            .ToListAsync(ct);

        if (premiumRoleIds.Count == 0)
        {
            const string missingRoleSummary = "Kontrol edilen Premium: 0 | Rolü kaldırılan: 0 | Aktif kalan: 0 | Ödemesiz atlanan: 0 | Hatalı: 0";
            _logger.LogWarning("Premium rolü bulunamadı. {Summary}", missingRoleSummary);
            return missingRoleSummary;
        }

        var premiumUsers = await (
            from ur in _db.UserRoles.AsNoTracking()
            join u in _db.Users.AsNoTracking() on ur.UserId equals u.Id
            where premiumRoleIds.Contains(ur.RoleId)
            select new
            {
                u.Id,
                u.Name,
                u.Surname
            })
            .Distinct()
            .ToListAsync(ct);

        if (premiumUsers.Count == 0)
        {
            const string emptySummary = "Kontrol edilen Premium: 0 | Rolü kaldırılan: 0 | Aktif kalan: 0 | Ödemesiz atlanan: 0 | Hatalı: 0";
            _logger.LogInformation("{Summary}", emptySummary);
            return emptySummary;
        }

        var userIds = premiumUsers.Select(u => u.Id).ToList();

        var successfulPayments = new List<(string UserId, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, DateTime? ExpiresAtUtc)>();
        foreach (var chunk in userIds.Chunk(1000))
        {
            var chunkIds = chunk.ToList();
            var rows = await _db.Payments
                .AsNoTracking()
                .Where(p => chunkIds.Contains(p.UserId) && p.Status == PaymentStatus.Success)
                .Select(p => new
                {
                    p.UserId,
                    p.CreatedAtUtc,
                    p.UpdatedAtUtc,
                    p.ExpiresAtUtc
                })
                .ToListAsync(ct);

            foreach (var r in rows)
            {
                successfulPayments.Add((r.UserId, r.CreatedAtUtc, r.UpdatedAtUtc, r.ExpiresAtUtc));
            }
        }

        var paymentsByUser = successfulPayments
            .GroupBy(p => p.UserId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var expiredUsers = new List<(string Id, string FullName, DateTime LastPaymentUtc, DateTime ExpiryUtc)>();
        var stillActiveCount = 0;
        var skippedNoPaymentCount = 0;
        var removedCount = 0;
        var failedCount = 0;

        foreach (var user in premiumUsers)
        {
            if (!paymentsByUser.TryGetValue(user.Id, out var userPayments) || userPayments.Count == 0)
            {
                skippedNoPaymentCount++;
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

            expiredUsers.Add((
                user.Id,
                $"{user.Name} {user.Surname}".Trim(),
                latestPayment.PaymentDateUtc,
                latestPayment.ExpiryUtc));
        }

        foreach (var chunk in expiredUsers.Chunk(BatchSize))
        {
            var chunkUserIds = chunk.Select(x => x.Id).ToList();
            try
            {
                await _db.UserRoles
                    .Where(ur => premiumRoleIds.Contains(ur.RoleId) && chunkUserIds.Contains(ur.UserId))
                    .ExecuteDeleteAsync(ct);

                var newStamp = Guid.NewGuid().ToString();
                await _db.Users
                    .Where(u => chunkUserIds.Contains(u.Id))
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, newStamp), ct);

                removedCount += chunkUserIds.Count;
            }
            catch (Exception ex)
            {
                failedCount += chunkUserIds.Count;
                _logger.LogError(ex, "Toplu Premium rol kaldırma hatası. ChunkSize={ChunkSize}", chunkUserIds.Count);
            }
        }

        if (expiredUsers.Count <= 50)
        {
            foreach (var item in expiredUsers)
            {
                _logger.LogInformation(
                    "Süresi dolan Premium rolü kaldırıldı. UserId={UserId}, FullName={FullName}, LastPaymentUtc={PaymentDateUtc:O}, ExpiryUtc={ExpiryUtc:O}",
                    item.Id,
                    item.FullName,
                    item.LastPaymentUtc,
                    item.ExpiryUtc);
            }
        }
        else
        {
            foreach (var item in expiredUsers.Take(10))
            {
                _logger.LogInformation(
                    "Örnek (ilk 10) süresi dolan Premium rolü kaldırıldı. UserId={UserId}, FullName={FullName}, LastPaymentUtc={PaymentDateUtc:O}, ExpiryUtc={ExpiryUtc:O}",
                    item.Id,
                    item.FullName,
                    item.LastPaymentUtc,
                    item.ExpiryUtc);
            }
        }

        var summary = $"Kontrol edilen Premium: {premiumUsers.Count} | Rolü kaldırılan: {removedCount} | Aktif kalan: {stillActiveCount} | Ödemesiz atlanan: {skippedNoPaymentCount} | Hatalı: {failedCount}";
        _logger.LogInformation("{Summary}", summary);
        return summary;
    }
}
