using System.Net;
using System.Text;
using Sidedash.Core.Lights;

namespace Sidedash.Core.Tests.Lights;

public class HaClientTests
{
    private static readonly Uri Base = new("https://ha.example:8446");

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public int Calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return respond(request, ct);
        }
    }

    private static HaClient Client(FakeHandler h, string? token = "t", TimeSpan? timeout = null) =>
        new(new HttpClient(h), Base, () => token, timeout);

    private static Task<HttpResponseMessage> Ok(string body = "{}") =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    [Fact]
    public async Task HaClient_NoToken_Problem()
    {
        var h = new FakeHandler((_, _) => Ok());
        var r = await Client(h, token: null).GetState("light.all_lights");
        Assert.False(r.Ok);
        Assert.Equal("Add a Home Assistant token in Settings", r.Problem);
        Assert.Equal(0, h.Calls);

        var c = await Client(h, token: "").Call(HaCommands.TurnOff("light.all_lights"));
        Assert.Equal("Add a Home Assistant token in Settings", c.Problem);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task HaClient_401_ReportsAuthProblem(HttpStatusCode code)
    {
        var h = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(code)));
        var r = await Client(h, "bogus").GetState("light.all_lights");
        Assert.False(r.Ok);
        Assert.Equal("Home Assistant rejected the token", r.Problem);
        var c = await Client(h, "bogus").Call(HaCommands.TurnOff("light.all_lights"));
        Assert.Equal("Home Assistant rejected the token", c.Problem);
    }

    [Fact]
    public async Task HaClient_Timeout_Offline()
    {
        var h = new FakeHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var r = await Client(h, "t", TimeSpan.FromMilliseconds(100)).GetState("light.all_lights");
        Assert.False(r.Ok);
        Assert.Equal("Home Assistant offline", r.Problem);
    }

    [Fact]
    public async Task HaClient_NetworkError_Offline()
    {
        var h = new FakeHandler((_, _) => throw new HttpRequestException("no route"));
        var r = await Client(h).Call(HaCommands.TurnOff("light.all_lights"));
        Assert.Equal("Home Assistant offline", r.Problem);
    }

    [Fact]
    public async Task HaClient_SendsBearerAndBody()
    {
        var cmd = HaCommands.TurnOn("light.all_lights", rgb: (255, 77, 77));
        string? auth = null, body = null, path = null;
        HttpMethod? method = null;
        var h = new FakeHandler(async (req, _) =>
        {
            auth = req.Headers.Authorization?.ToString();
            body = await req.Content!.ReadAsStringAsync();
            path = req.RequestUri!.AbsolutePath;
            method = req.Method;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") };
        });

        var r = await Client(h).Call(cmd);

        Assert.True(r.Ok);
        Assert.Null(r.Problem);
        Assert.Equal("Bearer t", auth);
        Assert.Equal(cmd.Body, body);
        Assert.Equal(cmd.Path, path);
        Assert.Equal(HttpMethod.Post, method);
    }

    [Fact]
    public async Task HaClient_Post_ReturnsBody_WithQuery()
    {
        string? path = null, query = null, body = null;
        var h = new FakeHandler(async (req, _) =>
        {
            path = req.RequestUri!.AbsolutePath;
            query = req.RequestUri!.Query;
            body = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"service_response\":{}}") };
        });

        var r = await Client(h).Post("/api/services/todo/get_items?return_response", "{\"a\":1}");

        Assert.True(r.Ok);
        Assert.Equal("{\"service_response\":{}}", r.Value);
        Assert.Equal("/api/services/todo/get_items", path);
        Assert.Equal("?return_response", query);
        Assert.Equal("{\"a\":1}", body);
    }

    [Fact]
    public async Task HaClient_Post_Error_ShortProblemNoBody()
    {
        var h = new FakeHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)));
        var r = await Client(h).Post("/x", "{}");
        Assert.False(r.Ok);
        Assert.Equal("Home Assistant returned 400", r.Problem);
        Assert.Null(r.Value);
    }

    [Fact]
    public async Task HaClient_GetState_ReturnsBody()
    {
        string? path = null;
        var h = new FakeHandler((req, _) => { path = req.RequestUri!.AbsolutePath; return Ok("{\"state\":\"on\"}"); });
        var r = await Client(h).GetState("light.all_lights");
        Assert.True(r.Ok);
        Assert.Equal("{\"state\":\"on\"}", r.Value);
        Assert.Equal("/api/states/light.all_lights", path);
    }
}
