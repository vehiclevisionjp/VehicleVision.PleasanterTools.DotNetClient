using System.Net;
using System.Net.Http.Headers;

namespace VehicleVision.PleasanterTools.DotNetClient.Tests;

public sealed class ContentRangeUploadTests
{
    [Fact]
    public async Task 断片の範囲を指定するとファイル部分にContentRangeを付けて送る()
    {
        string? range = null;
        long? length = null;
        var handler = new RangeHandler((r, content) =>
        {
            range = content.Headers.ContentRange?.ToString();
            length = content.Headers.ContentLength;
        });
        var client = new PleasanterApiClient(new HttpClient(handler), new PleasanterOptions { BaseUrl = "https://example.invalid", ApiKey = "k" });
        using var chunk = new MemoryStream([1, 2, 3, 4]);

        var response = await client.Binaries.UploadAsync(new PleasanterFile(chunk, "a.bin") { ContentRange = "bytes 0-3/10" }, id: 5);

        Assert.True(response.IsSuccess);
        Assert.Equal("bytes 0-3/10", range);
        Assert.Equal(4, length);
    }

    [Fact]
    public async Task GUID付きの口でも付ける()
    {
        string? range = null;
        var handler = new RangeHandler((_, content) => range = content.Headers.ContentRange?.ToString());
        var client = new PleasanterApiClient(new HttpClient(handler), new PleasanterOptions { BaseUrl = "https://example.invalid", ApiKey = "k" });
        using var chunk = new MemoryStream([9]);

        await client.Binaries.UploadAsync("0123abcd", new PleasanterFile(chunk, "a.bin") { ContentRange = "bytes 4-4/5" });

        Assert.Equal("bytes 4-4/5", range);
    }

    [Fact]
    public async Task 指定しなければ付けない()
    {
        string? range = "unset";
        var handler = new RangeHandler((_, content) => range = content.Headers.ContentRange?.ToString());
        var client = new PleasanterApiClient(new HttpClient(handler), new PleasanterOptions { BaseUrl = "https://example.invalid", ApiKey = "k" });
        using var file = new MemoryStream([1]);

        await client.Binaries.UploadAsync(new PleasanterFile(file, "a.bin"), id: 5);

        Assert.Null(range);
    }

    [Theory]
    [InlineData("bytes")]
    [InlineData("0-3/10")]
    [InlineData("bytes 5-3/10")]
    public async Task 形式が不正なら通信の前に拒否する(string invalid)
    {
        var handler = new FakeHandler();
        var client = new PleasanterApiClient(new HttpClient(handler), new PleasanterOptions { BaseUrl = "https://example.invalid", ApiKey = "k" });
        using var file = new MemoryStream([1]);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.Binaries.UploadAsync(new PleasanterFile(file, "a.bin") { ContentRange = invalid }, id: 5));
        Assert.Empty(handler.ApiRequests);
    }

    private sealed class RangeHandler(Action<HttpRequestMessage, HttpContent> inspect) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is MultipartFormDataContent multipart)
            {
                inspect(request, multipart.Single(p => p.Headers.ContentDisposition?.Name?.Trim('"') == "file"));
            }

            return Task.FromResult(FakeHandler.Json(HttpStatusCode.OK, """{"Id":0,"StatusCode":200,"Message":"ok"}"""));
        }
    }
}
