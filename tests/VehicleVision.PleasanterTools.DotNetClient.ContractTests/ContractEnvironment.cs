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

    public static PleasanterOptions CreateOptions()
        => new()
        {
            BaseUrl = Required("PLEASANTER_BASE_URL"),
            ApiKey = Required("PLEASANTER_API_KEY"),
        };

    private static string Required(string name)
        => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"環境変数 {name} が要る");
}
