using Sidedash.Core.Earnings;
using Sidedash.Core.Lifecycle;
using Xunit;

namespace Sidedash.Core.Tests.Lifecycle;

public sealed class DeckStateMachineTests
{
    [Fact]
    public void HorizontalWheelInertiaStorm_NeverDoubleSkipsPages()
    {
        var d = new DeckStateMachine();
        long t = 1_000;

        // Simulate aggressive free-spin / trackpad inertia flick: 14 decaying ticks over 224ms
        double[] inertiaTicks = [90, 82, 74, 65, 58, 50, 42, 35, 28, 22, 16, 12, 8, 4];
        var steps = 0;
        foreach (var tick in inertiaTicks)
        {
            if (d.OnWheel(tick, t)) steps++;
            t += 16;
        }

        Assert.Equal(1, steps);
        Assert.Equal(DeckView.Page2, d.View); // MUST land on Page2, NEVER skip to Earnings

        // After idle pause (>300ms), a second deliberate flick advances to Earnings
        t += 400;
        Assert.True(d.OnWheel(120, t));
        Assert.Equal(DeckView.Earnings, d.View);
    }

    [Fact]
    public void RapidWheelPlusClickRace_BlocksWheelFlipMidClick()
    {
        var d = new DeckStateMachine();
        long t = 5_000;

        d.SetPointerDown(true, t);
        // Wheel flick arrives while mouse button is down -> MUST NOT flip page
        Assert.False(d.OnWheel(120, t + 10));
        Assert.Equal(DeckView.Page1, d.View);

        // User releases and triggers optimistic tile click
        d.SetPointerDown(false, t + 25);
        d.BeginOptimisticAction("projector", optimisticOn: false, optimisticSub: "Off…", nowMs: t + 25);

        // Post-click accidental wheel jitter inside 180ms click lock -> MUST NOT flip page
        Assert.False(d.OnWheel(120, t + 120));
        Assert.Equal(DeckView.Page1, d.View);

        // After click lock expires (>180ms), deliberate wheel works
        Assert.True(d.OnWheel(120, t + 260));
        Assert.Equal(DeckView.Page2, d.View);
    }

    [Fact]
    public void LostPointerUpOffMonitor_SelfExpiresLease_NeverWedgesWheelPaging()
    {
        var d = new DeckStateMachine();
        long t = 20_000;
        d.SetPointerDown(true, t);
        // Simulate pointerup lost during drag off WorkerW monitor: blocked at +500ms, self-healed after 2.5s lease
        Assert.False(d.OnWheel(120, t + 500));
        Assert.Equal(DeckView.Page1, d.View);
        Assert.True(d.OnWheel(120, t + DeckStateMachine.PointerLeaseMs + 10));
        Assert.Equal(DeckView.Page2, d.View);
    }

    [Fact]
    public void OptimisticUi_CommitsRollsBackAndFencesOutOfOrderNonces()
    {
        var d = new DeckStateMachine();
        d.SetConfirmedTile("ac_quiet", on: false, subLabel: "74° · Cool");

        // Tap 1: optimistic ON
        var n1 = d.BeginOptimisticAction("ac_quiet", true, "74° · 20%…", nowMs: 1000);
        Assert.True(d.GetEffectiveTile("ac_quiet", 1010).On);
        Assert.True(d.IsPending("ac_quiet", 1010));

        // Tap 2 before Tap 1 returns: user toggles back OFF
        var n2 = d.BeginOptimisticAction("ac_quiet", false, "74° · Auto…", nowMs: 1200);
        Assert.False(d.GetEffectiveTile("ac_quiet", 1210).On);

        // Stale failure from Tap 1 arrives late -> MUST BE IGNORED (must not clobber Tap 2)
        Assert.False(d.ApplyActionResult("ac_quiet", n1, ok: false, message: "stale err", nowMs: 1500));
        Assert.True(d.IsPending("ac_quiet", 1500));
        Assert.False(d.HasErrorFlash("ac_quiet", 1500));

        // Tap 2 fails -> rolls back to original ground truth (false, "74° · Cool") + sets error flash
        Assert.True(d.ApplyActionResult("ac_quiet", n2, ok: false, message: "Bridge timeout", nowMs: 1800));
        Assert.False(d.IsPending("ac_quiet", 1800));
        Assert.False(d.GetEffectiveTile("ac_quiet", 1800).On);
        Assert.Equal("74° · Cool", d.GetEffectiveTile("ac_quiet", 1800).SubLabel);
        Assert.True(d.HasErrorFlash("ac_quiet", 1900));

        // Tap 3 never responds -> 12s timeout rolls back cleanly
        _ = d.BeginOptimisticAction("ac_quiet", true, "74° · 20%…", nowMs: 5000);
        Assert.Equal(1, d.ExpireTimeouts(5000 + DeckStateMachine.OptimisticTimeoutMs));
        Assert.False(d.GetEffectiveTile("ac_quiet", 18000).On);
        Assert.Equal("74° · Cool", d.GetEffectiveTile("ac_quiet", 18000).SubLabel);
    }

    [Fact]
    public void LeavingRevealedEarnings_ImmediatelyReCensors_AndStaleSourceNeverSilent()
    {
        var d = new DeckStateMachine();
        d.SetView(DeckView.Earnings, 1000);
        d.RevealEarnings(1100);
        Assert.True(d.EarningsRevealed);

        // Wheel left back to Page 2 -> MUST immediately re-censor
        Assert.True(d.OnWheel(-120, 1500));
        Assert.Equal(DeckView.Page2, d.View);
        Assert.False(d.EarningsRevealed);

        // Stale upstream degradation check
        var deg = DeckStateMachine.EvaluateEarningsDegradation(sourceOnline: false, ageSec: 2520, lastError: "timeout");
        Assert.True(deg.IsStale);
        Assert.False(deg.SourceOnline);
        Assert.Contains("42m ago", deg.BadgeText);
        Assert.Contains("source offline", deg.BadgeText);
    }

    [Fact]
    public void ElevenLabsMapper_ParsesBridgeMeta_WhenSourceUnreachable()
    {
        const string json = """
        {
          "latest": { "date": "2026-12-05", "dailyAvailable": true, "dailyTotal": 123.45, "eligibleTotal": 999.00, "successfulCount": 13, "finishedAt": "2026-12-05T14:00:00Z" },
          "summary": { "enabledCount": 13 },
          "series": [{ "date": "2026-12-05", "amount": 123.45, "partial": true }],
          "bridgeMeta": { "sourceOnline": false, "stale": true, "ageSec": 3660, "ageText": "1h ago", "lastError": "upstream timeout" }
        }
        """;
        var card = ElevenLabsMapper.Map(json, new DateOnly(2026, 12, 5));
        Assert.False(card.SourceOnline);
        Assert.True(card.BridgeStale);
        Assert.Equal(3660, card.BridgeAgeSec);
        Assert.Equal("1h ago", card.BridgeAgeText);
        Assert.Equal("upstream timeout", card.BridgeError);
    }

    [Theory]
    [InlineData(101)]
    [InlineData(202)]
    [InlineData(303)]
    [InlineData(404)]
    [InlineData(505)]
    public void DeckAdversarialFuzzer_2000StepsPerSeed_HoldsAllDeckInvariants(int seed)
    {
        var rng = new Random(seed);
        var deck = new DeckStateMachine();
        deck.SetConfirmedTile("ps5_gaming", false, "Standby");
        deck.SetConfirmedTile("projector", true, "HUD On");
        deck.SetConfirmedTile("dim_screens", false, "100%");

        long tMs = 10_000;
        var pendingNonces = new List<(string Tile, long Nonce)>();
        string[] tiles = ["ps5_gaming", "projector", "dim_screens"];

        for (var step = 0; step < 2_000; step++)
        {
            tMs += rng.Next(5, 250);
            var viewBefore = (int)deck.View;

            switch (rng.Next(8))
            {
                case 0:
                case 1:
                    double delta = rng.Next(10) == 0 ? double.NaN : rng.Next(-180, 181);
                    deck.OnWheel(delta, tMs);
                    // Invariant: single wheel call NEVER jumps more than 1 page
                    Assert.True(Math.Abs((int)deck.View - viewBefore) <= 1);
                    break;
                case 2:
                    deck.SetPointerDown(rng.Next(2) == 0, tMs);
                    break;
                case 3:
                    var tid = tiles[rng.Next(tiles.Length)];
                    var cur = deck.GetEffectiveTile(tid, tMs);
                    var nc = deck.BeginOptimisticAction(tid, !cur.On, !cur.On ? "On…" : "Off…", tMs);
                    pendingNonces.Add((tid, nc));
                    break;
                case 4:
                    if (pendingNonces.Count > 0)
                    {
                        var idx = rng.Next(pendingNonces.Count); // deliberate out-of-order reply
                        var item = pendingNonces[idx];
                        pendingNonces.RemoveAt(idx);
                        deck.ApplyActionResult(item.Tile, item.Nonce, rng.Next(3) != 0, "reply", tMs);
                    }
                    break;
                case 5:
                    deck.ExpireTimeouts(tMs);
                    break;
                case 6:
                    deck.RevealEarnings(tMs);
                    break;
                case 7:
                    deck.TickAutoReturn(tMs + rng.Next(0, 25_000));
                    break;
            }
            deck.AssertInvariants();
        }
    }
}
