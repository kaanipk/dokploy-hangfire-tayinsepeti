using Microsoft.Extensions.Options;

namespace TayinSepeti.Hangfire.Services;

public sealed class NetGsmSettings
{
    public const string SectionName = "NetGsm";

    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = "https://api.netgsm.com.tr/sms/send/get";
    public string UserCode { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string MsgHeader { get; set; } = "TayinSepeti";
}

public sealed record SmsSendResult(bool IsSuccess, string? ProviderResponse, string? Error = null);

public sealed class NetGsmSmsService
{
    private readonly HttpClient _httpClient;
    private readonly NetGsmSettings _settings;
    private readonly ILogger<NetGsmSmsService> _logger;

    public NetGsmSmsService(
        HttpClient httpClient,
        IOptions<NetGsmSettings> settings,
        ILogger<NetGsmSmsService> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<SmsSendResult> SendAsync(string phoneNumber, string message, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            return new SmsSendResult(false, null, "EMPTY_PHONE");
        }

        if (!_settings.Enabled || string.IsNullOrWhiteSpace(_settings.UserCode) || string.IsNullOrWhiteSpace(_settings.Password))
        {
            _logger.LogInformation(
                "[SMS-DEV] NetGSM devre dışı. Hedef={Phone} | Mesaj={Message}",
                phoneNumber,
                message);
            return new SmsSendResult(true, "DEV_MODE_LOGGED");
        }

        try
        {
            var payload = new Dictionary<string, string>
            {
                ["usercode"] = _settings.UserCode,
                ["password"] = _settings.Password,
                ["gsmno"] = phoneNumber,
                ["message"] = message,
                ["msgheader"] = _settings.MsgHeader,
                ["dil"] = "TR"
            };

            using var response = await _httpClient.PostAsync(
                _settings.BaseUrl,
                new FormUrlEncodedContent(payload),
                ct);

            var body = (await response.Content.ReadAsStringAsync(ct)).Trim();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("NetGSM HTTP hatası: {Status} | {Body}", response.StatusCode, body);
                return new SmsSendResult(false, body, $"HTTP {(int)response.StatusCode}");
            }

            var ok = body.StartsWith("00", StringComparison.Ordinal)
                || body.StartsWith("01", StringComparison.Ordinal)
                || body.StartsWith("02", StringComparison.Ordinal);

            if (ok)
            {
                _logger.LogInformation("NetGSM SMS gönderildi. Yanıt={Body}", body);
            }
            else
            {
                _logger.LogWarning("NetGSM yanıt hatası: {Body}", body);
            }

            return new SmsSendResult(ok, body, ok ? null : body);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "NetGSM SMS gönderim hatası.");
            return new SmsSendResult(false, null, ex.Message);
        }
    }
}
