using Sidedash.Core.Lifecycle;
using Xunit;

namespace Sidedash.Core.Tests.Lifecycle;

public sealed class DashLifecycleTests
{
    [Fact]
    public void ExplorerRestartMidClick_ClearsButtonsAndTarget_NeverDoubleCreates()
    {
        var m = new DashLifecycleMachine();
        var g1 = m.CreateDash(progmanReady: true);
        Assert.True(m.OnCoreReady(g1, workerWAttached: true));
        Assert.True(m.OnPointerDown(0x0001));
        Assert.False(m.ShouldForwardWheel()); // wheel blocked mid-click

        // Explorer dies mid-click while LBUTTON is held down
        m.OnDashHandleDestroyed(g1);
        Assert.Equal(0, m.PressedButtons);
        Assert.False(m.PointerInside);
        Assert.Equal(0, m.TargetHwnd);
        Assert.Equal(0, m.AttachedBridgeGen);
        Assert.False(m.InputHooked);

        // Shell restarts BEFORE the queued recreate UI callback fires
        m.OnShellRestarted(progmanReady: true);
        var g2 = m.ActiveDashGen;
        Assert.True(g2 > g1);
        Assert.Equal(1, m.LiveDashCount);

        // Stale queued recreate arm + stale recreate tick + stale CoreReady from g1 MUST all be no-ops
        m.OnQueuedRecreateArm();
        m.OnRecreateTimerTick(progmanReady: true);
        Assert.False(m.OnCoreReady(g1, workerWAttached: true));
        Assert.Equal(g2, m.ActiveDashGen);
        Assert.Equal(0, m.AttachedBridgeGen);

        // New core ready attaches cleanly
        Assert.True(m.OnCoreReady(g2, workerWAttached: true));
        Assert.Equal(g2, m.AttachedBridgeGen);
        Assert.True(m.ShouldForwardWheel());
    }

    [Fact]
    public void WebView2CrashDuringCooldown_SuspendsInputImmediately_AndExplorerRestartSupersedesDefer()
    {
        var m = new DashLifecycleMachine();
        var t0 = new DateTimeOffset(2026, 12, 5, 17, 0, 0, TimeSpan.Zero);

        var g1 = m.CreateDash(true);
        Assert.True(m.OnCoreReady(g1, true));

        // First crash rebuilds immediately
        m.OnBrowserFailed(g1, t0, progmanReady: true);
        var g2 = m.ActiveDashGen;
        Assert.True(g2 > g1);
        Assert.True(m.OnCoreReady(g2, true));

        // Second crash 10s later -> deferred, MUST suspend input and detach bridge immediately
        m.OnBrowserFailed(g2, t0.AddSeconds(10), progmanReady: true);
        Assert.Equal(DashPhase.DeferredRebuild, m.Phase);
        Assert.False(m.InputHooked);
        Assert.Equal(0, m.AttachedBridgeGen);
        Assert.False(m.OnWebMessage(g2, "deck.action"));
        Assert.False(m.OnCoreReady(g2, true)); // late CoreReady during DeferredRebuild rejected

        // Explorer restarts during the 1-minute cooldown -> supersedes deferred rebuild cleanly
        m.OnShellRestarted(progmanReady: true);
        var g3 = m.ActiveDashGen;
        Assert.True(g3 > g2);
        Assert.True(m.OnCoreReady(g3, true));

        // Old deferred timer fires later -> MUST NOT kill g3
        m.OnDeferredRebuildDue(g2, t0.AddMinutes(2), progmanReady: true);
        Assert.Equal(g3, m.ActiveDashGen);
        Assert.Equal(g3, m.AttachedBridgeGen);
    }

    [Fact]
    public void TransientMessages_NeverEnterReplayCache_AndStaleWebMessagesIgnored()
    {
        var m = new DashLifecycleMachine();
        var g1 = m.CreateDash(true);
        Assert.True(m.OnCoreReady(g1, true));
        m.PostCard("weather", transient: false);
        m.PostCard("deck", transient: false);
        m.PostCard("deckResult", transient: true);
        m.PostCard("deckToast", transient: true);
        m.PostCard("wheel", transient: true);

        Assert.DoesNotContain("deckResult", m.CachedCards);
        Assert.DoesNotContain("deckToast", m.CachedCards);
        Assert.DoesNotContain("wheel", m.CachedCards);
        Assert.True(m.OnWebMessage(g1, "page.ready"));
        Assert.False(m.OnWebMessage(g1 + 99, "deck.action"));
    }

    [Theory]
    [InlineData(101)]
    [InlineData(202)]
    [InlineData(303)]
    [InlineData(404)]
    [InlineData(505)]
    public void LifecycleAdversarialFuzzer_2000StepsPerSeed_HoldsAllInvariants(int seed)
    {
        var rng = new Random(seed);
        var life = new DashLifecycleMachine();
        var tWall = new DateTimeOffset(2026, 12, 5, 17, 0, 0, TimeSpan.Zero);
        var seenGens = new List<int>();

        for (var step = 0; step < 2_000; step++)
        {
            tWall = tWall.AddSeconds(rng.Next(0, 15));

            switch (rng.Next(12))
            {
                case 0:
                    var g = life.CreateDash(progmanReady: rng.Next(5) != 0);
                    if (g > 0) seenGens.Add(g);
                    break;
                case 1:
                    var targetGen = seenGens.Count > 0 && rng.Next(3) == 0
                        ? seenGens[rng.Next(seenGens.Count)] // deliberately inject stale gen
                        : life.ActiveDashGen;
                    life.OnCoreReady(targetGen, workerWAttached: rng.Next(4) != 0);
                    break;
                case 2:
                    life.OnPointerDown(1 << rng.Next(3));
                    break;
                case 3:
                    life.OnPointerUp(1 << rng.Next(3));
                    break;
                case 4:
                    var senderGen = seenGens.Count > 0 && rng.Next(2) == 0
                        ? seenGens[rng.Next(seenGens.Count)]
                        : life.AttachedBridgeGen;
                    life.OnWebMessage(senderGen, rng.Next(2) == 0 ? "page.ready" : "deck.action");
                    break;
                case 5:
                    var isTransient = rng.Next(2) == 0;
                    life.PostCard(isTransient ? "deckResult" : "deck", transient: isTransient);
                    break;
                case 6:
                    var killGen = seenGens.Count > 0 && rng.Next(4) == 0 ? seenGens[rng.Next(seenGens.Count)] : life.ActiveDashGen;
                    life.OnDashHandleDestroyed(killGen);
                    break;
                case 7:
                    life.OnQueuedRecreateArm();
                    break;
                case 8:
                    life.OnShellRestarted(progmanReady: rng.Next(5) != 0);
                    if (life.ActiveDashGen > 0) seenGens.Add(life.ActiveDashGen);
                    break;
                case 9:
                    var crashGen = seenGens.Count > 0 && rng.Next(4) == 0 ? seenGens[rng.Next(seenGens.Count)] : life.ActiveDashGen;
                    life.OnBrowserFailed(crashGen, tWall, progmanReady: rng.Next(5) != 0);
                    if (life.ActiveDashGen > 0) seenGens.Add(life.ActiveDashGen);
                    break;
                case 10:
                    var defGen = seenGens.Count > 0 ? seenGens[rng.Next(seenGens.Count)] : 0;
                    life.OnDeferredRebuildDue(defGen, tWall, progmanReady: true);
                    break;
                case 11:
                    life.OnRecreateTimerTick(progmanReady: rng.Next(4) != 0);
                    if (life.ActiveDashGen > 0) seenGens.Add(life.ActiveDashGen);
                    break;
            }
            life.AssertInvariants();
        }

        life.Exit();
        Assert.Equal(DashPhase.Exiting, life.Phase);
        Assert.Equal(0, life.LiveDashCount);
        Assert.Equal(0, life.AttachedBridgeGen);
    }
}
