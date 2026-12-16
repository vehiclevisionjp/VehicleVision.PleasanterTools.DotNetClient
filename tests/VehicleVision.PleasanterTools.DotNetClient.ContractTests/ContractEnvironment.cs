namespace VehicleVision.PleasanterTools.DotNetClient.ContractTests;

/// <summary>接続先は環境変数で受ける。API キーはコード・ログ・例外の文言に出さない。</summary>
internal static class ContractEnvironment
{
    public static bool Enabled => Environment.GetEnvironmentVariable(ContractFactAttribute.OptInVariable) == "1";

    /// <summary>
    /// Cookie 認証の試験を動かせるか。ログイン用の ID・パスワード（<c>PLEASANTER_LOGIN_ID</c>・<c>PLEASANTER_LOGIN_PASSWORD</c>）が渡されたときだけ。
    /// <c>run.sh</c> が、使い捨ての Pleasanter の Administrator の初期パスワードを乱数へ変えて渡す。
    /// </summary>
    public static bool CookieEnabled => Enabled
        && Environment.GetEnvironmentVariable(LoginPasswordVariable) is { Length: > 0 };

    public const string LoginIdVariable = "PLEASANTER_LOGIN_ID";

    public const string LoginPasswordVariable = "PLEASANTER_LOGIN_PASSWORD";

    public const string TargetVersionVariable = "PLEASANTER_CONTRACT_VERSION";

    /// <summary>
    /// <c>GetLicenseInfo</c> の応答に <c>Version</c> が現れる最初の版。これより前は版を自動で取れない（_documents/クライアントの生成と版の判定.md）。
    /// </summary>
    public static readonly Version FirstDetectableVersion = new(1, 4, 21, 0);

    /// <summary>
    /// 接続先の版（<c>PLEASANTER_CONTRACT_VERSION</c>。<c>run.sh</c> がイメージのタグから渡す。Issue #69）。
    /// 渡されなければ <c>null</c>（最新版を前提にした期待で確かめる）。
    /// </summary>
    public static Version? TargetVersion
        => Environment.GetEnvironmentVariable(TargetVersionVariable) is { Length: > 0 } value
            ? Version.Parse(value)
            : null;

    /// <summary>接続先の版が <paramref name="version"/> 以上か（版が分からなければ、最新版とみなして <c>true</c>）。</summary>
    public static bool AtLeast(string version) => TargetVersion is not { } target || target >= Version.Parse(version);

    /// <summary>
    /// 接続の設定。版を自動で取れない接続先（1.4.21.0 より前）には、利用者に求めるのと同じく <see cref="PleasanterOptions.ServerVersion"/> を明示する（Issue #73・#69）。
    /// </summary>
    public static PleasanterOptions CreateOptions()
        => new()
        {
            BaseUrl = Required("PLEASANTER_BASE_URL"),
            ApiKey = Required("PLEASANTER_API_KEY"),
            ServerVersion = TargetVersion is { } target && target < FirstDetectableVersion ? target : null,
        };

    /// <summary>
    /// 接続先の版で使えない口・項目は、クライアントが送らずに <see cref="PleasanterVersionNotSupportedException"/> を投げることを確かめる（Since・Until の境界。Issue #69）。
    /// </summary>
    public static async Task AssertNotSupportedAsync(Func<Task> call, string expectedSince)
    {
        var ex = await Assert.ThrowsAsync<PleasanterVersionNotSupportedException>(call);
        Assert.Equal(Version.Parse(expectedSince), ex.Since);
    }

    private static string Required(string name)
        => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"環境変数 {name} が要る");
}
