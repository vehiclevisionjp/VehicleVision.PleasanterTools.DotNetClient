using System.Net;
using System.Reflection;
using System.Text;
using VehicleVision.PleasanterTools.DotNetClient.Models;

namespace VehicleVision.PleasanterTools.DotNetClient.Tests;

/// <summary>
/// Cookie だけの認証（Issue #150）。通信はフェイクで、実機の Pleasanter には当てない（実機は契約テスト）。
/// </summary>
public sealed class CookieAuthenticationTests
{
    private const string Secret = "cookie-secret-value-do-not-leak";
    private const string AuthCookie = ".AspNetCore.Cookies=" + Secret;

    private static PleasanterOptions CookieOptions(string cookie = AuthCookie, string? serverVersion = "1.5.11.0") => new()
    {
        BaseUrl = "https://example.invalid",
        AuthenticationCookie = cookie,
        ServerVersion = serverVersion is null ? null : Version.Parse(serverVersion),
        DetectServerVersion = false,
    };

    private static PleasanterOptions KeyOptions() => new()
    {
        BaseUrl = "https://example.invalid",
        ApiKey = "secret-key",
        ServerVersion = new Version(1, 5, 11, 0),
        DetectServerVersion = false,
    };

    [Fact]
    public async Task Cookie_認証では本文に_ApiKey_を載せず_Authorization_も付けず_Cookie_を付ける()
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), CookieOptions());

        var response = await client.Items.CreateAsync(100, new IssueApiModel { Title = "t" });

        Assert.True(response.IsSuccess);
        var request = handler.Last;
        Assert.Equal(AuthCookie, request.Cookie);
        Assert.Null(request.Authorization);
        Assert.False(request.Json.ContainsKey("ApiKey"));
        Assert.Equal(1.1m, (decimal?)request.Json["ApiVersion"]);
        Assert.Equal("t", (string?)request.Json["Title"]);
    }

    [Fact]
    public async Task Cookie_認証の_PostJsonAsync_は呼び出し側の本文の_ApiKey_も取り除く()
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), CookieOptions());

        await client.PostJsonAsync("api/users/get", new System.Text.Json.Nodes.JsonObject { ["ApiKey"] = "other-key", ["Offset"] = 0 });

        Assert.False(handler.Last.Json.ContainsKey("ApiKey"));
        Assert.Equal(0, (int?)handler.Last.Json["Offset"]);
        Assert.Equal(AuthCookie, handler.Last.Cookie);
    }

    [Fact]
    public async Task Cookie_認証では版の問い合わせにも_ApiKey_を載せず_Cookie_を付ける()
    {
        var handler = FakeHandler.WithServerVersion("1.5.11.0");
        var options = new PleasanterOptions { BaseUrl = "https://example.invalid", AuthenticationCookie = AuthCookie };
        var client = new PleasanterApiClient(new HttpClient(handler), new StaticPleasanterOptionsProvider(options), new ServerVersionCache());

        var version = await client.GetServerVersionAsync();

        Assert.Equal(new Version(1, 5, 11, 0), version);
        var query = handler.Requests.Single();
        Assert.EndsWith("GetLicenseInfo", query.Path, StringComparison.Ordinal);
        Assert.False(query.Json.ContainsKey("ApiKey"));
        Assert.Equal(AuthCookie, query.Cookie);
        Assert.Null(query.Authorization);
    }

    [Fact]
    public async Task Cookie_認証のアップロードは_Bearer_を付けず_Cookie_を付ける()
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), CookieOptions());
        using var content = new MemoryStream([1, 2, 3]);

        await client.Binaries.UploadAsync(new PleasanterFile(content, "a.bin"));

        Assert.Null(handler.Last.Authorization);
        Assert.Equal(AuthCookie, handler.Last.Cookie);
    }

    [Fact]
    public async Task ApiKey_認証は従来どおり本文と_Bearer_で送り_Cookie_は付けない()
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), KeyOptions());
        using var content = new MemoryStream([1, 2, 3]);

        await client.Items.CreateAsync(100, new IssueApiModel { Title = "t" });
        await client.Binaries.UploadAsync(new PleasanterFile(content, "a.bin"));

        var create = handler.ApiRequests.First();
        Assert.Equal("secret-key", (string?)create.Json["ApiKey"]);
        Assert.Null(create.Cookie);
        Assert.Null(create.Authorization);
        var upload = handler.Last;
        Assert.Equal("Bearer secret-key", upload.Authorization);
        Assert.Null(upload.Cookie);
    }

    [Fact]
    public async Task 呼び出しごとに設定を返すプロバイダーで_利用者ごとの_Cookie_を送れる()
    {
        var handler = new FakeHandler();
        var provider = new PerUserProvider(CookieOptions());
        var client = new PleasanterApiClient(new HttpClient(handler), provider);

        provider.Cookie = ".AspNetCore.Cookies=alice";
        await client.PostJsonAsync("api/users/get", null);
        provider.Cookie = ".AspNetCore.Cookies=bob";
        await client.PostJsonAsync("api/users/get", null);

        Assert.Equal([".AspNetCore.Cookies=alice", ".AspNetCore.Cookies=bob"], handler.ApiRequests.Select(r => r.Cookie));
    }

    [Fact]
    public async Task ApiKey_も_Cookie_も無ければ通信せず_ArgumentException()
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), new PleasanterOptions { BaseUrl = "https://example.invalid" });

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => client.PostJsonAsync("api/users/get", null));

        Assert.Equal("ApiKey", ex.ParamName);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ApiKey_と_Cookie_の両方があれば通信せず_ArgumentException_で値を出さない()
    {
        var handler = new FakeHandler();
        var options = new PleasanterOptions { BaseUrl = "https://example.invalid", ApiKey = "secret-key", AuthenticationCookie = AuthCookie };
        var client = new PleasanterApiClient(new HttpClient(handler), options);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => client.PostJsonAsync("api/users/get", null));

        Assert.Equal("AuthenticationCookie", ex.ParamName);
        Assert.DoesNotContain(Secret, ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret-key", ex.ToString(), StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void 空白だけの_ApiKey_は未設定として扱う(string blank)
    {
        var options = new PleasanterOptions { BaseUrl = "https://example.invalid", ApiKey = blank, AuthenticationCookie = AuthCookie };

        options.Validate();
        Assert.True(options.UsesCookie);
    }

    [Theory]
    [InlineData(".AspNetCore.Cookies=" + Secret + "; Pleasanter_SessionGuid=guid-secret", ".AspNetCore.Cookies=" + Secret)]
    [InlineData("Pleasanter_SessionGuid=guid; .AspNetCore.Cookies=" + Secret + "; other=1", ".AspNetCore.Cookies=" + Secret)]
    [InlineData(" .AspNetCore.Cookies=aaa ;.AspNetCore.CookiesC1=bbb;.AspNetCore.CookiesC2=ccc", ".AspNetCore.Cookies=aaa; .AspNetCore.CookiesC1=bbb; .AspNetCore.CookiesC2=ccc")]
    public async Task Pleasanter_SessionGuid_などの認証以外の_Cookie_は取り除いて送る(string given, string expectedHeader)
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), CookieOptions(given));

        await client.PostJsonAsync("api/users/get", null);

        Assert.Equal(expectedHeader, handler.Last.Cookie);
        Assert.DoesNotContain("Pleasanter_SessionGuid", handler.Last.Cookie, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Pleasanter_SessionGuid=guid-secret")]
    [InlineData("other=1; another=2")]
    [InlineData(".AspNetCore.Cookies=")]
    [InlineData("CfDJ8-raw-value-without-name")]
    [InlineData(".AspNetCore.CookiesX=abc")]
    [InlineData(".aspnetcore.cookies=abc")]
    public async Task 認証_Cookie_が残らないときは通信せず_ArgumentException_で値を出さない(string given)
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), CookieOptions(given));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => client.PostJsonAsync("api/users/get", null));

        Assert.Equal("AuthenticationCookie", ex.ParamName);
        Assert.DoesNotContain("guid-secret", ex.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("CfDJ8-raw", ex.ToString(), StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(".AspNetCore.Cookies=abc\r\nX-Injected: 1")]
    [InlineData(".AspNetCore.Cookies=abあc")]
    public async Task 認証_Cookie_に制御文字や_ASCII_以外があれば通信せず拒否する(string given)
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), CookieOptions(given));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => client.PostJsonAsync("api/users/get", null));

        Assert.DoesNotContain("abc", ex.Message, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task 通信に失敗しても結果と例外に_Cookie_の値を出さない()
    {
        var handler = new FakeHandler { ThrowOnSend = true };
        var client = new PleasanterApiClient(new HttpClient(handler), CookieOptions());

        var response = await client.PostJsonAsync("api/users/get", null);

        Assert.Equal(PleasanterErrorKind.Unknown, response.ErrorKind);
        Assert.DoesNotContain(Secret, response.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task 設定の文字列表現と応答の文字列表現に_Cookie_の値を出さない()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(HttpStatusCode.Unauthorized, """{"StatusCode":401,"Message":"x"}"""));
        var options = CookieOptions();
        var client = new PleasanterApiClient(new HttpClient(handler), options);

        var response = await client.PostJsonAsync("api/users/get", null);

        Assert.Equal(PleasanterErrorKind.Unauthorized, response.ErrorKind);
        Assert.DoesNotContain(Secret, options.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, response.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void WithAuthenticationCookie_は_ApiKey_を空にし_ほかの設定をすべて引き継ぐ()
    {
        var original = new PleasanterOptions
        {
            BaseUrl = "https://example.invalid/p",
            AllowInsecureHttp = true,
            ApiKey = "secret-key",
            ApiVersion = 1.2m,
            Timeout = TimeSpan.FromSeconds(5),
            ServerVersion = new Version(1, 5, 11, 0),
            DetectServerVersion = false,
            ServerVersionTimeout = TimeSpan.FromSeconds(3),
            ServerVersionRetryInterval = TimeSpan.FromSeconds(7),
            UnknownServerVersion = UnknownServerVersionBehavior.Reject,
        };

        var copy = original.WithAuthenticationCookie(AuthCookie);

        var changed = new HashSet<string> { nameof(PleasanterOptions.ApiKey), nameof(PleasanterOptions.AuthenticationCookie) };
        foreach (var property in typeof(PleasanterOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (changed.Contains(property.Name))
            {
                continue;
            }

            Assert.True(
                Equals(property.GetValue(original), property.GetValue(copy)),
                $"{property.Name} が引き継がれていない（WithAuthenticationCookie に足す）");
        }

        Assert.Equal(string.Empty, copy.ApiKey);
        Assert.Equal(AuthCookie, copy.AuthenticationCookie);
        Assert.Equal("secret-key", original.ApiKey);
        Assert.Null(original.AuthenticationCookie);
    }

    private sealed class PerUserProvider(PleasanterOptions template) : IPleasanterOptionsProvider
    {
        public string Cookie { get; set; } = AuthCookie;

        public Task<PleasanterOptions> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(template.WithAuthenticationCookie(Cookie));
    }
}
