using System.ComponentModel;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using TayinSepeti.Hangfire.Auth;
using TayinSepeti.Hangfire.Data;
using TayinSepeti.Hangfire.Services;

namespace TayinSepeti.Hangfire.Jobs;

public sealed class PendingMatchReminderJob
{
    private const string ReminderMessage =
        "Bekleyen eşleşmeniz bulunmaktadır. Lütfen Gelen Talepler sayfasından kontrol ediniz. https://tayinsepeti.com/becayis/gelen-talepler";

    private readonly HangfireDbContext _db;
    private readonly NetGsmSmsService _smsService;
    private readonly ILogger<PendingMatchReminderJob> _logger;

    public PendingMatchReminderJob(
        HangfireDbContext db,
        NetGsmSmsService smsService,
        ILogger<PendingMatchReminderJob> logger)
    {
        _db = db;
        _smsService = smsService;
        _logger = logger;
    }

    [DisableConcurrentExecution(timeoutInSeconds: 300)]
    [AutomaticRetry(Attempts = 2)]
    [DisplayName("3 Gündür Bekleyen Eşleşme Talebi SMS Hatırlatma")]
    public async Task<string> ExecuteAsync(CancellationToken ct = default)
    {
        await _db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS hangfire.pending_match_sms_log (
                job_action_id integer PRIMARY KEY,
                recipient_user_id text NOT NULL,
                phone_number text NOT NULL,
                sent_at_utc timestamp with time zone NOT NULL,
                provider_response text NULL
            );
            """,
            ct);

        var now = DateTime.UtcNow;
        var windowEnd = now.AddDays(-3);
        var windowStart = now.AddDays(-4);

        var candidates = await _db.JobActions
            .AsNoTracking()
            .Where(a => a.Status == JobActionStatus.Pending
                && a.Job.IsActive
                && a.RequestedJob.IsActive
                && a.CreatedAtUtc <= windowEnd
                && a.CreatedAtUtc > windowStart)
            .Select(a => new
            {
                ActionId = a.Id,
                a.CreatedAtUtc,
                RecipientUserId = a.RequestedJob.UserId,
                RecipientName = a.RequestedJob.User.Name,
                RecipientSurname = a.RequestedJob.User.Surname,
                PhoneNumber = a.RequestedJob.User.PhoneNumber
            })
            .ToListAsync(ct);

        if (candidates.Count == 0)
        {
            const string emptySummary = "3 günlük bekleyen talep: 0 | Zaten gönderilmiş: 0 | SMS gönderilen kullanıcı: 0 (0 talep) | Başarısız: 0";
            _logger.LogInformation("{Summary}", emptySummary);
            return emptySummary;
        }

        var candidateIds = candidates.Select(c => c.ActionId).ToList();
        var notifiedIds = (await _db.PendingMatchSmsLogs
            .AsNoTracking()
            .Where(l => candidateIds.Contains(l.JobActionId))
            .Select(l => l.JobActionId)
            .ToListAsync(ct))
            .ToHashSet();

        var pendingToNotify = candidates
            .Where(c => !notifiedIds.Contains(c.ActionId))
            .ToList();

        var alreadyNotifiedCount = candidates.Count - pendingToNotify.Count;
        var sentUsers = 0;
        var sentActions = 0;
        var failedCount = 0;

        var groupedByRecipient = pendingToNotify
            .Where(c => !string.IsNullOrWhiteSpace(c.PhoneNumber))
            .GroupBy(c => new
            {
                c.RecipientUserId,
                NormalizedPhone = PhoneNormalizer.Normalize(c.PhoneNumber!)
            })
            .Where(g => g.Key.NormalizedPhone.Length == 10)
            .ToList();

        var skippedInvalidPhone = pendingToNotify.Count - groupedByRecipient.Sum(g => g.Count());
        if (skippedInvalidPhone > 0)
        {
            _logger.LogWarning("Geçersiz/eksik telefon numarası nedeniyle {Count} talep atlandı.", skippedInvalidPhone);
        }

        foreach (var group in groupedByRecipient)
        {
            var phone = group.Key.NormalizedPhone;
            var result = await _smsService.SendAsync(phone, ReminderMessage, ct);

            if (!result.IsSuccess)
            {
                failedCount += group.Count();
                _logger.LogWarning(
                    "Bekleyen eşleşme hatırlatma SMS'i gönderilemedi. UserId={UserId}, ActionCount={Count}, Error={Error}",
                    group.Key.RecipientUserId,
                    group.Count(),
                    result.Error);
                continue;
            }

            var sentAt = DateTime.UtcNow;
            foreach (var action in group)
            {
                _db.PendingMatchSmsLogs.Add(new PendingMatchSmsLog
                {
                    JobActionId = action.ActionId,
                    RecipientUserId = group.Key.RecipientUserId,
                    PhoneNumber = phone,
                    SentAtUtc = sentAt,
                    ProviderResponse = result.ProviderResponse
                });
            }

            await _db.SaveChangesAsync(ct);
            sentUsers++;
            sentActions += group.Count();
        }

        var summary = $"3 günlük bekleyen talep: {candidates.Count} | Zaten gönderilmiş: {alreadyNotifiedCount} | SMS gönderilen kullanıcı: {sentUsers} ({sentActions} talep) | Başarısız: {failedCount}";
        _logger.LogInformation("{Summary}", summary);
        return summary;
    }
}
