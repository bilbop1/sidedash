using System.Text.Json;
using Sidedash.Core.Lights;
using Sidedash.Core.Storage;

namespace Sidedash.App.Sources;

/// <summary>
/// The lights card and its commands. Holds the current target, polls it, and reads it back 1.5 s after every command.
/// A Home Assistant problem (no token, rejected token, offline) is a card state, not a failed fetch: the controls go inert
/// and the header says why.
/// </summary>
internal sealed class LightsSource
{
    private static readonly TimeSpan ReadBack = TimeSpan.FromMilliseconds(1500);

    private readonly SourceEnv _env;
    private readonly HaClient _ha;
    private readonly Dictionary<string, int> _lastBrightnessPct = new(StringComparer.OrdinalIgnoreCase);
    private int _target;

    public Poller<LightsCard> Poller { get; }

    public LightsSource(SourceEnv env, HaClient ha)
    {
        _env = env;
        _ha = ha;
        Poller = new Poller<LightsCard>("lights", TimeSpan.FromSeconds(env.Config().LightsIntervalSec), Fetch, env.Bridge, env.Time);
    }

    public void Register(CommandRouter router)
    {
        router.Register("lights.toggle", async a => await Toggle(Index(a)));
        router.Register("lights.target.next", _ => NextTarget());
        router.Register("lights.target.set", a => { if (Index(a) is { } i) SetTarget(i); });
        router.Register("lights.rgb", async a =>
            await TurnOn(rgb: (Channel(a, "r"), Channel(a, "g"), Channel(a, "b"))));
        router.Register("lights.kelvin", async a =>
            await TurnOn(kelvin: Math.Clamp(Int(a, "k", 2700), 1500, 9000)));
        router.Register("lights.brightness", async a =>
            await TurnOn(brightnessPct: Math.Clamp(Int(a, "pct", 100), 1, 100)));
        router.Register("lights.scene", async a => await RunScene(a));
    }

    private LightTarget Target
    {
        get
        {
            var targets = Targets;
            return targets[Math.Abs(_target) % targets.Count];
        }
    }

    /// <summary>The configured targets, or the defaults when the list is empty (never divide by zero).</summary>
    private IReadOnlyList<LightTarget> Targets =>
        _env.Config().LightTargets is { Count: > 0 } t ? t : new SidedashConfig().LightTargets;

    /// <summary>Reads every target (each entity once, all at the same time) so each quick tile shows its own state.</summary>
    private async Task<LightsCard> Fetch(CancellationToken ct)
    {
        var targets = Targets;
        var scenes = _env.Config().Scenes;
        var ids = targets.SelectMany(t => t.EntityIds()).Distinct().ToList();
        var results = await Task.WhenAll(ids.Select(id => _ha.GetState(id)));
        var byId = ids.Zip(results).ToDictionary(p => p.First, p => p.Second);

        var cards = targets.Select(t => Read(t, byId, scenes)).ToList();
        for (int i = 0; i < targets.Count; i++)
            RememberBrightness(targets[i], cards[i]);
        var index = Math.Abs(_target) % targets.Count;
        return cards[index] with { Targets = cards.Select(HaLights.Summary).ToList(), TargetIndex = index };
    }

    private static LightsCard Read(LightTarget target, Dictionary<string, HaResult<string>> byId, IReadOnlyList<SceneButton> scenes)
    {
        var members = target.EntityIds().Select(id => byId[id]).ToList();
        var ok = members.Where(r => r.Ok).Select(r => r.Value!).ToList();
        // No member answered at all: that is a Home Assistant problem (token, offline), so say which.
        if (ok.Count == 0)
            return HaLights.Problem(target, scenes, members.FirstOrDefault()?.Problem ?? HaClient.Offline);
        return HaLights.MapStates(ok, target, scenes);
    }

    private async Task<LightsCard> ReadOne(LightTarget target)
    {
        var ids = target.EntityIds();
        var results = await Task.WhenAll(ids.Select(id => _ha.GetState(id)));
        return Read(target, ids.Zip(results).ToDictionary(p => p.First, p => p.Second), _env.Config().Scenes);
    }

    private void NextTarget() => SetTarget((_target + 1) % Targets.Count);

    private void SetTarget(int index)
    {
        if (index < 0 || index >= Targets.Count) return;
        _target = index;
        Poller.Kick(); // post the new target right away
    }

    /// <summary>Make a changed config (targets, scenes, token) show up now.</summary>
    public void Reload() => Poller.Kick();

    /// <summary>Toggles the target at <paramref name="index"/> (a quick tile's own switch), or the current one.</summary>
    private async Task Toggle(int? index)
    {
        var targets = Targets;
        if (index is { } i && (i < 0 || i >= targets.Count)) return;
        var target = index is { } n ? targets[n] : Target;
        var card = await ReadOne(target);
        if (!card.Available) { Poller.Kick(); return; }
        RememberBrightness(target, card);
        if (card.On)
        {
            await Send(HaCommands.TurnOff(target.EntityId));
        }
        else
        {
            int? saved = _lastBrightnessPct.TryGetValue(target.EntityId, out var pct) ? pct : null;
            await Send(HaCommands.TurnOn(target.EntityId, brightnessPct: saved));
        }
    }

    private Task TurnOn((int, int, int)? rgb = null, int? kelvin = null, int? brightnessPct = null)
    {
        if (brightnessPct is >= 1 and <= 100)
            _lastBrightnessPct[Target.EntityId] = brightnessPct.Value;
        return Send(HaCommands.TurnOn(Target.EntityId, rgb, kelvin, brightnessPct));
    }

    private void RememberBrightness(LightTarget target, LightsCard card)
    {
        if (card.On && card.BrightnessPct is >= 1 and <= 100)
            _lastBrightnessPct[target.EntityId] = card.BrightnessPct.Value;
    }

    private async Task RunScene(JsonElement args)
    {
        var id = args.TryGetProperty("entityId", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        // Only scenes from the config: the page can ask for nothing else.
        if (id is null || !_env.Config().Scenes.Any(s => s.EntityId == id)) return;
        await Send(HaCommands.Scene(id));
    }

    private async Task Send((string Path, string Body) cmd)
    {
        var r = await _ha.Call(cmd);
        if (!r.Ok) Log.Info($"lights: {cmd.Path} failed: {r.Problem}");
        Poller.KickAfter(ReadBack);
    }

    private static int? Index(JsonElement a) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty("index", out var v) && v.ValueKind == JsonValueKind.Number
        && v.TryGetInt32(out var i) ? i : null;

    private static int Int(JsonElement a, string name, int fallback) =>
        a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d)
            ? (int)Math.Round(d) : fallback;

    private static int Channel(JsonElement a, string name) => Math.Clamp(Int(a, name, 0), 0, 255);
}
