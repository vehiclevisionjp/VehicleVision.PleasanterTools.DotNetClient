# Cookie だけで認証する（Issue #150）

`PleasanterOptions.AuthenticationCookie` に、ログイン済みの利用者の認証 Cookie を渡すと、**API キーなし**で API を呼べる。
利用者ごとのセッションで Pleasanter を呼ぶアプリ（SessionLink のような、ログイン済みの利用者の代理で動くもの）向け。

## 根拠と確かめた範囲

出典は SessionLink の Issue #17（vehiclevisionjp/VehicleVision.PleasanterTools.SessionLink#17）の実機検証。
本リポジトリの契約テスト（`CookieAuthenticationContractTests`。[契約テスト](契約テスト.md)）で、`implem/pleasanter:1.5.11.0`（TokenCheck 無効）に対して再確認した。

- 本文に `ApiKey` なし（`{"ApiVersion":1.1}` など）・`Authorization` なし・`Cookie: .AspNetCore.Cookies=<値>` だけで、`users/get`・`items` の取得・作成・更新・削除・`createsite` が通る。権限の判定はキー認証と同じ（利用者の権限）
- 添付のアップロード（`Binaries/upload`。キー認証では `Authorization: Bearer`）も、Cookie だけで通る（契約テストで確認）
- 認証 Cookie が無い・不正だと 401（`PleasanterErrorKind.Unauthorized`）
- `Security.TokenCheck` が有効でも、**認証 Cookie だけ**を送れば通る。`Pleasanter_SessionGuid` を付けると、本文の `Token`（画面の隠し項目からしか得られない）が要り、400 になる
- 本文に `ApiKey` と Cookie の両方があると ApiKey の利用者が優先され、誤った ApiKey は Cookie が有効でも 401
- 利用者の ApiKey の IP 制限（`ApiAllowIpAddressRange`）は**キー認証にだけ**効き、Cookie 認証には効かない

**未確認**: TokenCheck 有効の環境での本ライブラリの実機試験（SessionLink#17 の確認のみ）・`SecureCookies=true`・リバースプロキシ・SAML／LDAP 認証での Cookie・レート制限・1.5.11.0 以外の版。
TokenCheck 有効のときに通るのは、本体の実装の癖（`Context.Token()` と本文の `Token` が共に null）に依る。**公式に保証された経路ではない**ので、本体が変わったら見直す。

## 使い方

認証は、`ApiKey` と `AuthenticationCookie` の**どちらか 1 つ**。両方・どちらも無しは、通信の前に `ArgumentException`（値は文言に出さない）。
`ApiKey` は `required` を外し、既定を空にした（`ApiKey` で認証する従来のコードは変更なしで同じに動く）。

Cookie は利用者ごとに違うので、`IPleasanterOptionsProvider` を**呼び出しごと**に解決する形で使う（クライアントは呼び出しごとに `GetAsync` を呼ぶ）。
`WithAuthenticationCookie` が、ほかの設定を引き継いだ複製を作る。

```csharp
// ASP.NET Core の例: 受けた要求の Cookie ヘッダをそのまま渡してよい（認証 Cookie 以外は、クライアントが取り除く）
sealed class PerUserOptionsProvider(IHttpContextAccessor accessor, PleasanterOptions template) : IPleasanterOptionsProvider
{
    public Task<PleasanterOptions> GetAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(template.WithAuthenticationCookie(accessor.HttpContext!.Request.Headers.Cookie.ToString()));
}
// template には BaseUrl など（ApiKey は無し）を設定しておく
```

要求の外（バックグラウンド処理・定期実行）は、Cookie が無い・期限が切れるので使えない。API キーを使う。

## 送るもの（決定）

| 項目 | Cookie 認証のとき |
| --- | --- |
| 本文の `ApiKey` | 載せない（呼び出し側が渡した本文の `ApiKey` も取り除く） |
| `Authorization: Bearer` | 付けない（`Binaries/upload` も） |
| `Cookie` ヘッダ | 認証 Cookie だけ |
| `Pleasanter_SessionGuid` ほか | **取り除く（拒否しない）** |

### `Pleasanter_SessionGuid` は、拒否ではなく取り除く（決定）

送るのは許可した名前（`.AspNetCore.Cookies` と、長いときの分割 `.AspNetCore.CookiesC1`…）だけ。それ以外は、`Pleasanter_SessionGuid` を含めて黙って取り除く。
理由: 要求の `Cookie` ヘッダをそのまま渡す使い方が自然で、拒否すると毎回自前で選り分けが要る。許可リストなら、アプリのほかの Cookie（アプリ自身のセッションなど）を Pleasanter へ漏らす事故も防げる。
認証 Cookie が 1 つも残らない（`Pleasanter_SessionGuid` だけ・「名前=値」の形でない・値が空）ときは、通信せずに `ArgumentException`（Cookie の値は文言に出さない）。
制御文字・ASCII 以外を含む値も拒否する（ヘッダの注入の防止）。Cookie の名前は大文字小文字を区別する。名前を変えている Pleasanter（`.AspNetCore.Cookies` 以外）は対象外。

## 注意

- **IP 制限が効かない**: 利用者の `ApiAllowIpAddressRange` はキー認証にだけ効く。Cookie 認証にも効くのは、`Security.json` の `AllowIpAddresses` とテナントの IP 制限
- **CSRF は呼び出し側の責任**: Cookie 認証の API には CSRF トークンが無い（`TokenCheck` 無効のとき、守りは Cookie の `SameSite=Lax` だけ）。ブラウザーから受けた要求を Cookie で中継するアプリは、`SameSite`・`Origin` の確認・確認用トークンなどを自分で行う
- **Cookie は秘密**: コード・ログ・設定ファイル・ブラウザーへ出さない。クライアントは、例外・応答の文字列に Cookie を出さない。https 以外へは送らない（`BaseUrl` の検査）。リダイレクトを辿らない `HttpClient`（`PleasanterHttp`）を使う
- **`HttpClient` は Cookie を自動で扱わない設定**（`PleasanterHttp.CreateHandler()` は `UseCookies = false`）にする。自動の Cookie 管理が有効だと、手で付けた `Cookie` ヘッダとの関係が実装依存になる
- **版の問い合わせにも Cookie を使う**。版の記憶は接続先ごとにプロセスで共通なので、利用者ごとの Cookie が切れていると、問い合わせが失敗して版が不明として扱われうる（再試行の間隔は `ServerVersionRetryInterval`）。`PleasanterOptions.ServerVersion` を指定しておくと、問い合わせない
- 環境変数（`FromEnvironment()`）では Cookie を指定できない。Cookie は利用者ごとの値で、プロセスの環境変数に置く性質ではないため。共通の `VVPT_PLEASANTER_*` に Cookie の名前は無く、勝手に名前を足していない
