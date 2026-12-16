using System.Net;
using System.Text;

namespace VehicleVision.PleasanterTools.DotNetClient.Tests;

public sealed class RawBodyTests
{
    private static PleasanterApiClient Create(FakeHandler handler) =>
        new(new HttpClient(handler), new PleasanterOptions { BaseUrl = "https://example.invalid", ApiKey = "secret-key" });

    [Fact]
    public async Task 成功の応答の本文をそのまま持つ()
    {
        const string body = """{"Id":5,"StatusCode":200,"Message":"ok"}""";
        var response = await Create(new FakeHandler(_ => FakeHandler.Json(HttpStatusCode.OK, body))).PostJsonAsync("api/items/5/get", null);
        Assert.True(response.IsSuccess);
        Assert.Equal(body, response.RawBody);
        Assert.NotNull(response.Body);
    }

    [Fact]
    public async Task JSONでない応答でも本文が残る()
    {
        const string html = "<html><body>Bad Gateway</body></html>";
        var response = await Create(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent(html, Encoding.UTF8, "text/html")
        })).PostJsonAsync("api/items/5/get", null);
        Assert.False(response.IsSuccess);
        Assert.Null(response.Body);
        Assert.Equal(html, response.RawBody);
    }

    [Fact]
    public async Task 失敗の応答の本文も残る()
    {
        const string body = """{"StatusCode":404,"Message":"not found"}""";
        var response = await Create(new FakeHandler(_ => FakeHandler.Json(HttpStatusCode.NotFound, body))).PostJsonAsync("api/items/5/get", null);
        Assert.Equal(PleasanterErrorKind.Permanent, response.ErrorKind);
        Assert.Equal(body, response.RawBody);
    }

    [Fact]
    public async Task 応答が返らなかったときは本文がnull()
    {
        var response = await Create(new FakeHandler { ThrowOnSend = true }).PostJsonAsync("api/items/5/get", null);
        Assert.Equal(PleasanterErrorKind.Unknown, response.ErrorKind);
        Assert.Null(response.RawBody);
    }

    [Fact]
    public async Task 型付きの応答にも本文を引き継ぐ()
    {
        const string body = """{"StatusCode":200,"Response":{"TotalCount":0,"Data":[]}}""";
        var response = await Create(FakeHandler.WithServerVersion("1.5.11.0", _ => FakeHandler.Json(HttpStatusCode.OK, body)))
            .Users.GetAsync();
        Assert.Equal(body, response.RawBody);
    }
}
