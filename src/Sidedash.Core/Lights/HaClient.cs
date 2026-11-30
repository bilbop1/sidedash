using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Sidedash.Core.Lights;

public record HaResult(bool Ok, string? Problem);

public sealed record HaResult<T>(bool Ok, string? Problem, T? Value) : HaResult(Ok, Problem);

/// <summary>
/// Minimal Home Assistant REST client. The token comes from a callback so it is read fresh on every call and never held here.
/// Problems are short user-facing strings; no URLs, tokens or exception text ever leave this class.
/// </summary>
public sealed class HaClient(HttpClient http, Uri baseUrl, Func<string?> token, TimeSpan? timeout = null)
{
    public const string NoToken = "Add a Home Assistant token in Settings";
    public const string Rejected = "Home Assistant rejected the token";
    public const string Offline = "Home Assistant offline";

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(5);

    public async Task<HaResult<string>> GetState(string entityId)
    {
        var (problem, body) = await Send(HttpMethod.Get, "/api/states/" + Uri.EscapeDataString(entityId), null);
        return problem is null ? new HaResult<string>(true, null, body) : new HaResult<string>(false, problem, null);
    }

    public async Task<HaResult> Call((string Path, string Body) cmd)
    {
        var (problem, _) = await Send(HttpMethod.Post, cmd.Path, cmd.Body);
        return new HaResult(problem is null, problem);
    }

    /// <summary>POSTs <paramref name="json"/> to <paramref name="path"/> (which may carry a query, e.g. <c>?return_response</c>) and returns the response body.</summary>
    public async Task<HaResult<string>> Post(string path, string json)
    {
        var (problem, body) = await Send(HttpMethod.Post, path, json);
        return problem is null ? new HaResult<string>(true, null, body) : new HaResult<string>(false, problem, null);
    }

    private async Task<(string? Problem, string? Body)> Send(HttpMethod method, string path, string? json)
    {
        var t = token();
        if (string.IsNullOrWhiteSpace(t)) return (NoToken, null);

        using var cts = new CancellationTokenSource(_timeout);
        try
        {
            using var req = new HttpRequestMessage(method, new Uri(baseUrl, path));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", t);
            if (json is not null) req.Content = new StringContent(json, Encoding.UTF8, "application/json");

            using var resp = await http.SendAsync(req, cts.Token);
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return (Rejected, null);
            if (!resp.IsSuccessStatusCode) return ($"Home Assistant returned {(int)resp.StatusCode}", null);
            return (null, await resp.Content.ReadAsStringAsync(cts.Token));
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            return (Offline, null);
        }
    }
}
