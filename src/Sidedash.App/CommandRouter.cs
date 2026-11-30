using System.Text.Json;

namespace Sidedash.App;

/// <summary>Dispatches page commands (<c>lights.toggle</c>, <c>media.next</c>, ...) to registered handlers.</summary>
internal sealed class CommandRouter
{
    private readonly Dictionary<string, Func<JsonElement, Task>> _handlers = new(StringComparer.Ordinal);

    public void Register(string cmd, Action<JsonElement> handler) =>
        _handlers[cmd] = args => { handler(args); return Task.CompletedTask; };

    public void Register(string cmd, Func<JsonElement, Task> handler) => _handlers[cmd] = handler;

    /// <summary>Runs the handler for <paramref name="cmd"/>. Unknown commands and handler failures are logged, never thrown.</summary>
    public async Task Handle(string cmd, JsonElement args)
    {
        if (!_handlers.TryGetValue(cmd, out var handler))
        {
            Log.Info($"command: no handler for '{cmd}'");
            return;
        }

        try
        {
            await handler(args);
        }
        catch (Exception ex)
        {
            Log.Error($"command '{cmd}' failed", ex);
        }
    }
}
