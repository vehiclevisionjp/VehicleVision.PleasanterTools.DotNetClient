using VehicleVision.PleasanterTools.DotNetClient.Models;

namespace VehicleVision.PleasanterTools.DotNetClient.ContractTests;

/// <summary>全テストで 1 つの Pleasanter を共有する（試験は 1 つずつ動かす）。</summary>
[CollectionDefinition(Name)]
public sealed class ContractCollection : ICollectionFixture<ContractFixture>
{
    public const string Name = "contract";
}

/// <summary>クライアントを持ち、試験用のサイトを作る。</summary>
public sealed class ContractFixture : IDisposable
{
    private readonly HttpClient _http = new();

    public ContractFixture()
    {
        Client = ContractEnvironment.Enabled
            ? new PleasanterApiClient(_http, ContractEnvironment.CreateOptions())
            : null!;
    }

    public PleasanterApiClient Client { get; }

    /// <summary>
    /// ログインして得た Cookie だけで呼ぶクライアント（ApiKey なし。Issue #150）。
    /// ブラウザーと同じく、Cookie の入れ物にある<b>すべての Cookie</b>（<c>Pleasanter_SessionGuid</c> も）を渡し、認証 Cookie 以外はクライアントが取り除くことも確かめる。
    /// </summary>
    public PleasanterApiClient CookieClient => _cookieClient ??= CreateCookieClient();

    private PleasanterApiClient? _cookieClient;
    private HttpClient? _cookieHttp;

    private PleasanterApiClient CreateCookieClient()
    {
        var options = ContractEnvironment.CreateOptions();
        var cookie = LoginAsync(options.BaseUrl).GetAwaiter().GetResult();
        _cookieHttp = new HttpClient();
        return new PleasanterApiClient(_cookieHttp, new PleasanterOptions
        {
            BaseUrl = options.BaseUrl,
            AuthenticationCookie = cookie,
            ServerVersion = options.ServerVersion,
            AllowInsecureHttp = options.AllowInsecureHttp,
        });
    }

    /// <summary>ログインの画面と同じ POST を行い、Cookie ヘッダの中身（全 Cookie）を返す。</summary>
    internal static async Task<string> LoginAsync(string baseUrl)
    {
        var jar = new System.Net.CookieContainer();
        using var handler = new HttpClientHandler { CookieContainer = jar, UseCookies = true, AllowAutoRedirect = false };
        using var http = new HttpClient(handler);
        var root = new Uri(baseUrl.TrimEnd('/') + "/");
        var form = new FormUrlEncodedContent(
        [
            new("Users_LoginId", Environment.GetEnvironmentVariable(ContractEnvironment.LoginIdVariable) is { Length: > 0 } id ? id : "Administrator"),
            new("Users_Password", Environment.GetEnvironmentVariable(ContractEnvironment.LoginPasswordVariable)!),
            new("ReturnUrl", string.Empty),
        ]);
        using var response = await http.PostAsync(new Uri(root, "users/authenticate"), form);
        var cookies = jar.GetCookies(root).Select(c => $"{c.Name}={c.Value}").ToList();
        Assert.True(
            cookies.Any(c => c.StartsWith(".AspNetCore.Cookies", StringComparison.Ordinal)),
            $"ログインに失敗した（認証 Cookie が無い）: {(int)response.StatusCode}");
        return string.Join("; ", cookies);
    }

    /// <summary>試験ごとに一意な接尾辞（前回の残りと混ざらないように）。</summary>
    public static string Unique() => Guid.NewGuid().ToString("N")[..8];

    /// <summary>表（Results）のサイトを、最上位に作る。</summary>
    public async Task<long> CreateResultsSiteAsync(string title, SiteSettings? siteSettings = null)
    {
        var response = await Client.Items.CreateSiteAsync(0, new SiteApiModel
        {
            Title = title,
            ReferenceType = "Results",
            SiteSettings = siteSettings ?? new SiteSettings { ReferenceType = "Results", Version = 1.017m },
        });
        Assert.True(response.IsSuccess, $"サイトの作成に失敗: {response.StatusCode} {response.Message}");
        return response.Id!.Value;
    }

    public void Dispose()
    {
        _http.Dispose();
        _cookieHttp?.Dispose();
    }
}
