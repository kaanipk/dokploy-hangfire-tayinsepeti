using System.Net;

namespace TayinSepeti.Hangfire.Auth;

public static class LoginPages
{
    public static string RenderLogin(string antiforgeryFieldName, string antiforgeryToken, string? error = null, string? identifier = null)
    {
        var errorHtml = string.IsNullOrWhiteSpace(error)
            ? string.Empty
            : $"""<div class="alert">{WebUtility.HtmlEncode(error)}</div>""";

        var encodedId = WebUtility.HtmlEncode(identifier ?? string.Empty);

        return $$"""
        <!DOCTYPE html>
        <html lang="tr">
        <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <title>Giriş — Tayin Sepeti Hangfire</title>
            <style>
                *, *::before, *::after { box-sizing: border-box; }
                body {
                    margin: 0;
                    min-height: 100vh;
                    display: flex;
                    align-items: center;
                    justify-content: center;
                    font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
                    background: linear-gradient(160deg, #0b2f63 0%, #072246 60%, #051730 100%);
                    color: #0f172a;
                    padding: 24px;
                }
                .card {
                    width: 100%;
                    max-width: 410px;
                    background: #ffffff;
                    border-radius: 18px;
                    padding: 36px 32px;
                    box-shadow: 0 24px 60px rgba(0, 0, 0, 0.35);
                }
                .badge {
                    display: inline-block;
                    padding: 5px 12px;
                    border-radius: 999px;
                    background: #eff6ff;
                    color: #1d4ed8;
                    font-size: 11px;
                    font-weight: 700;
                    letter-spacing: 0.08em;
                    text-transform: uppercase;
                    margin-bottom: 14px;
                }
                h1 {
                    margin: 0 0 8px;
                    font-size: 24px;
                    font-weight: 800;
                    color: #0a2540;
                }
                .subtitle {
                    margin: 0 0 24px;
                    font-size: 14px;
                    line-height: 1.5;
                    color: #64748b;
                }
                .alert {
                    background: #fef2f2;
                    border: 1px solid #fecaca;
                    color: #991b1b;
                    padding: 12px 14px;
                    border-radius: 10px;
                    font-size: 13px;
                    font-weight: 600;
                    margin-bottom: 18px;
                }
                label {
                    display: block;
                    font-size: 13px;
                    font-weight: 600;
                    color: #334155;
                    margin-bottom: 6px;
                }
                input[type="text"],
                input[type="password"] {
                    width: 100%;
                    padding: 11px 14px;
                    border: 1px solid #cbd5e1;
                    border-radius: 10px;
                    font-size: 14px;
                    color: #0f172a;
                    margin-bottom: 16px;
                    outline: none;
                    transition: border-color 0.15s ease, box-shadow 0.15s ease;
                }
                input[type="text"]:focus,
                input[type="password"]:focus {
                    border-color: #1d4ed8;
                    box-shadow: 0 0 0 3px rgba(29, 78, 216, 0.15);
                }
                button {
                    width: 100%;
                    padding: 12px 16px;
                    border: none;
                    border-radius: 10px;
                    background: linear-gradient(135deg, #0b2f63 0%, #1d4ed8 100%);
                    color: #ffffff;
                    font-size: 15px;
                    font-weight: 700;
                    cursor: pointer;
                    margin-top: 4px;
                    transition: opacity 0.15s ease, transform 0.15s ease;
                }
                button:hover {
                    opacity: 0.95;
                    transform: translateY(-1px);
                }
                .foot {
                    margin-top: 20px;
                    text-align: center;
                    font-size: 12px;
                    color: #94a3b8;
                }
            </style>
        </head>
        <body>
            <main class="card">
                <span class="badge">Yönetici Erişimi</span>
                <h1>Tayin Sepeti Hangfire</h1>
                <p class="subtitle">
                    Arka plan görev paneline yalnızca <strong>Admin</strong> rolüne sahip hesaplar giriş yapabilir.
                </p>
                {{errorHtml}}
                <form method="post" action="/login" autocomplete="on">
                    <input type="hidden" name="{{WebUtility.HtmlEncode(antiforgeryFieldName)}}" value="{{WebUtility.HtmlEncode(antiforgeryToken)}}" />
                    <label for="identifier">E-posta veya Telefon Numarası</label>
                    <input id="identifier" name="identifier" type="text" required value="{{encodedId}}" placeholder="ornek@tayinsepeti.com veya 532 111 11 11" />
                    <label for="password">Şifre</label>
                    <input id="password" name="password" type="password" required placeholder="••••••••" />
                    <button type="submit">Giriş Yap</button>
                </form>
                <div class="foot">Tayin Sepeti &middot; Arka Plan Görev Yönetimi</div>
            </main>
        </body>
        </html>
        """;
    }

    public static string RenderAccessDenied()
    {
        return """
        <!DOCTYPE html>
        <html lang="tr">
        <head>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1" />
            <title>Yetkisiz Erişim — Tayin Sepeti Hangfire</title>
            <style>
                *, *::before, *::after { box-sizing: border-box; }
                body {
                    margin: 0;
                    min-height: 100vh;
                    display: flex;
                    align-items: center;
                    justify-content: center;
                    font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
                    background: linear-gradient(160deg, #0b2f63 0%, #072246 60%, #051730 100%);
                    color: #0f172a;
                    padding: 24px;
                }
                .card {
                    width: 100%;
                    max-width: 420px;
                    background: #ffffff;
                    border-radius: 18px;
                    padding: 36px 32px;
                    text-align: center;
                    box-shadow: 0 24px 60px rgba(0, 0, 0, 0.35);
                }
                h1 {
                    margin: 0 0 10px;
                    font-size: 24px;
                    font-weight: 800;
                    color: #991b1b;
                }
                p {
                    margin: 0 0 24px;
                    font-size: 14px;
                    line-height: 1.6;
                    color: #475569;
                }
                a {
                    display: inline-block;
                    padding: 11px 22px;
                    border-radius: 10px;
                    background: #0a2540;
                    color: #ffffff;
                    font-size: 14px;
                    font-weight: 700;
                    text-decoration: none;
                }
                a:hover { opacity: 0.92; }
            </style>
        </head>
        <body>
            <main class="card">
                <h1>403 &middot; Yetkisiz Erişim</h1>
                <p>Bu panele yalnızca <strong>Admin</strong> rolüne sahip kullanıcılar erişebilir.</p>
                <a href="/logout">Çıkış Yap ve Giriş Ekranına Dön</a>
            </main>
        </body>
        </html>
        """;
    }
}
