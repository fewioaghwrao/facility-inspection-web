using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FacilityInspection.IntegrationTests;

/// <summary>Cookie を保持する HttpClient。状態変更リクエストの前に CSRF トークンを取得して付ける。</summary>
public sealed class ApiSession(HttpClient client)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public Task<HttpResponseMessage> GetAsync(string url) => client.GetAsync(url);

    public async Task<T> GetJsonAsync<T>(string url)
    {
        var response = await client.GetAsync(url);
        return await ReadAsync<T>(response, HttpStatusCode.OK);
    }

    public Task<HttpResponseMessage> PostAsync(string url, object? body = null) => SendAsync(HttpMethod.Post, url, body);

    public Task<HttpResponseMessage> PutAsync(string url, object body) => SendAsync(HttpMethod.Put, url, body);

    public Task<HttpResponseMessage> PatchAsync(string url, object body) => SendAsync(HttpMethod.Patch, url, body);

    public Task<HttpResponseMessage> DeleteAsync(string url) => SendAsync(HttpMethod.Delete, url, null);

    /// <summary>multipart/form-data の送信（写真アップロード）。</summary>
    public Task<HttpResponseMessage> PostMultipartAsync(string url, MultipartFormDataContent content, bool withCsrf = true)
        => SendAsync(HttpMethod.Post, url, content, withCsrf);

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body, bool withCsrf = true)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is HttpContent raw)
        {
            request.Content = raw;
        }
        else if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        if (withCsrf)
        {
            var csrf = await client.GetFromJsonAsync<CsrfResponse>("/api/v1/auth/csrf", Json);
            request.Headers.Add("X-CSRF-TOKEN", csrf!.Token);
        }

        return await client.SendAsync(request);
    }

    /// <summary>このセッションの CSRF トークンを取得する（Cookie も更新される）。</summary>
    public async Task<string> GetCsrfTokenAsync()
        => (await client.GetFromJsonAsync<CsrfResponse>("/api/v1/auth/csrf", Json))!.Token;

    /// <summary>指定した CSRF トークンで送る（別セッション・ログイン前のトークンの検証用）。</summary>
    public async Task<HttpResponseMessage> SendWithTokenAsync(HttpMethod method, string url, object? body, string token)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        request.Headers.Add("X-CSRF-TOKEN", token);
        return await client.SendAsync(request);
    }

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {(int)expected} but got {(int)response.StatusCode}: {text}");
        return JsonSerializer.Deserialize<T>(text, Json)!;
    }

    /// <summary>ProblemDetails の code を検証する。</summary>
    public static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Expected {(int)status} but got {(int)response.StatusCode}: {text}");
        using var doc = JsonDocument.Parse(text);
        Assert.Equal(code, doc.RootElement.GetProperty("code").GetString());
    }

    private sealed record CsrfResponse(string Token);
}
