using System.Text;
using VehicleVision.PleasanterTools.DotNetClient.Models;

namespace VehicleVision.PleasanterTools.DotNetClient.ContractTests;

/// <summary>
/// ApiKey なし・ログイン Cookie だけで呼べることを、実機の Pleasanter に対して確かめる（Issue #150。SessionLink#17 の検証と同じ形）。
/// 渡す Cookie は、ログインで得た全 Cookie（<c>Pleasanter_SessionGuid</c> を含む）。クライアントが認証 Cookie 以外を取り除くので通る。
/// 確かめた環境以外（TokenCheck 有効・SecureCookies・リバースプロキシ・SAML／LDAP・ほかの版）は未確認（_documents/Cookie認証.md）。
/// </summary>
[Collection(ContractCollection.Name)]
[Trait("Category", "Contract")]
public sealed class CookieAuthenticationContractTests(ContractFixture fixture)
{
    private PleasanterApiClient Client => fixture.CookieClient;

    [CookieContractFact]
    public async Task Cookie_だけで接続の確認と利用者の取得が通る()
    {
        Assert.True(await Client.CheckConnectionAsync());

        var response = await Client.Users.GetAsync();
        Assert.True(response.IsSuccess, $"{response.StatusCode} {response.Message}");
        Assert.Contains("Administrator", response.Body!.ToJsonString(), StringComparison.Ordinal);
    }

    [CookieContractFact]
    public async Task Cookie_だけで版を問い合わせられる()
    {
        // 版を自動で取れない版（1.4.21.0 より前）では、口が無い（1.4.13.0 より前）か、Version が無い（Issue #69）
        if (!ContractEnvironment.AtLeast("1.4.13.0"))
        {
            await ContractEnvironment.AssertNotSupportedAsync(() => Client.Utility.GetLicenseInfoAsync(), "1.4.13.0");
            return;
        }

        var response = await Client.Utility.GetLicenseInfoAsync();
        if (!ContractEnvironment.AtLeast(ContractEnvironment.FirstDetectableVersion.ToString()))
        {
            Assert.True(response.IsSuccess, $"{response.StatusCode} {response.Message}");
            Assert.Null(response.Body!["Response"]!["Version"]);
            return;
        }

        Assert.True(response.IsSuccess, $"{response.StatusCode} {response.Message}");
        Assert.False(string.IsNullOrEmpty(response.Body!["Response"]!["Version"]!.GetValue<string>()));
    }

    [CookieContractFact]
    public async Task Cookie_だけでサイトとレコードを作成_取得_更新_削除できる()
    {
        var unique = ContractFixture.Unique();
        var site = await Client.Items.CreateSiteAsync(0, new SiteApiModel
        {
            Title = $"cookie-{unique}",
            ReferenceType = "Results",
            SiteSettings = new SiteSettings { ReferenceType = "Results", Version = 1.017m },
        });
        Assert.True(site.IsSuccess, $"{site.StatusCode} {site.Message}");
        var siteId = site.Id!.Value;
        try
        {
            var created = await Client.Items.CreateAsync(siteId, new ResultApiModel { Title = "c1" });
            Assert.True(created.IsSuccess, $"{created.StatusCode} {created.Message}");
            var id = created.Id!.Value;

            var got = await Client.Items.GetAsync(id);
            Assert.True(got.IsSuccess);
            Assert.Contains("c1", got.Body!.ToJsonString(), StringComparison.Ordinal);

            var updated = await Client.Items.UpdateAsync(id, new ResultApiModel { Title = "c2" });
            Assert.True(updated.IsSuccess, $"{updated.StatusCode} {updated.Message}");

            var deleted = await Client.Items.DeleteAsync(id);
            Assert.True(deleted.IsSuccess, $"{deleted.StatusCode} {deleted.Message}");
        }
        finally
        {
            await Client.Items.DeleteSiteAsync(siteId);
        }
    }

    [CookieContractFact]
    public async Task Cookie_が無効なら_401_Unauthorized()
    {
        using var http = new HttpClient();
        var invalid = new PleasanterApiClient(http, new PleasanterOptions
        {
            BaseUrl = ContractEnvironment.CreateOptions().BaseUrl,
            AuthenticationCookie = ".AspNetCore.Cookies=invalid-" + ContractFixture.Unique(),
            DetectServerVersion = false,
        });

        var response = await invalid.Users.GetAsync();

        Assert.Equal(PleasanterErrorKind.Unauthorized, response.ErrorKind);
        Assert.Equal(401, response.StatusCode);
    }

    [CookieContractFact]
    public async Task Cookie_だけで添付をアップロードできるか()
    {
        var site = await Client.Items.CreateSiteAsync(0, new SiteApiModel
        {
            Title = $"cookie-up-{ContractFixture.Unique()}",
            ReferenceType = "Results",
            SiteSettings = new SiteSettings { ReferenceType = "Results", Version = 1.017m },
        });
        Assert.True(site.IsSuccess, $"{site.StatusCode} {site.Message}");
        var siteId = site.Id!.Value;
        try
        {
            var record = await Client.Items.CreateAsync(siteId, new ResultApiModel { Title = "添付" });
            var upload = await Client.Binaries.UploadAsync(
                new PleasanterFile(new MemoryStream(Encoding.UTF8.GetBytes("cookie 契約")), "a.txt", "text/plain"),
                record.Id!.Value);
            Assert.True(upload.IsSuccess, $"{upload.StatusCode} {upload.Message}");
        }
        finally
        {
            await Client.Items.DeleteSiteAsync(siteId);
        }
    }
}
