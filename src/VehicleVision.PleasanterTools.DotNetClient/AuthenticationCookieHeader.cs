using System.Text;
using System.Text.RegularExpressions;

namespace VehicleVision.PleasanterTools.DotNetClient;

/// <summary>
/// <see cref="PleasanterOptions.AuthenticationCookie"/> から、送る <c>Cookie</c> ヘッダの値を作る。
/// </summary>
/// <remarks>
/// <para>送るのは認証 Cookie（<c>.AspNetCore.Cookies</c> と、分割時の <c>.AspNetCore.CookiesC1</c>…）だけ。
/// 許可した名前以外は、黙って取り除く。<c>Pleasanter_SessionGuid</c> もここで取り除く
/// （<c>Security.TokenCheck</c> が有効なとき、付けると本文の <c>Token</c> が要り、API が 400 になる。Token は画面の隠し項目からしか得られない）。</para>
/// <para>返す文言に Cookie の値は含めない。</para>
/// </remarks>
internal static partial class AuthenticationCookieHeader
{
    /// <summary>認証 Cookie の名前（ASP.NET Core の既定。長いときは <c>C</c> と番号で分割される）。</summary>
    [GeneratedRegex(@"^\.AspNetCore\.Cookies(C[0-9]+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex AllowedName();

    /// <summary>
    /// ヘッダの値を作る。使えなければ理由（Cookie の値を含まない文言）を返し、<paramref name="header"/> は空になる。使えれば <c>null</c>。
    /// </summary>
    public static string? TryBuild(string cookie, out string header)
    {
        header = string.Empty;
        var kept = new StringBuilder();
        foreach (var segment in cookie.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = segment.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
            {
                return "「名前=値」の形（Cookie ヘッダの中身）で指定してください。";
            }

            var name = segment[..equals].Trim();
            if (!AllowedName().IsMatch(name))
            {
                // 認証 Cookie 以外（Pleasanter_SessionGuid を含む）は送らない
                continue;
            }

            var value = segment[(equals + 1)..].Trim();
            if (value.Length == 0)
            {
                continue;
            }

            var pair = $"{name}={value}";
            if (pair.Any(c => c is < ' ' or > '~'))
            {
                return "認証 Cookie に、使えない文字（制御文字・ASCII 以外）が含まれています。";
            }

            if (kept.Length > 0)
            {
                kept.Append("; ");
            }

            kept.Append(pair);
        }

        if (kept.Length == 0)
        {
            return "認証 Cookie（.AspNetCore.Cookies）が含まれていません（Pleasanter_SessionGuid など、ほかの Cookie は送りません）。";
        }

        header = kept.ToString();
        return null;
    }
}
