using System;
using System.Diagnostics;
using System.Linq;
using System.Web.Script.Serialization;

// Fake key events and a mock launcher only. No Win32 actions.
internal static class Tests
{
    static int checks;
    static void Expect(bool test, string label)
    {
        if (!test) throw new Exception(label);
        checks++;
    }
    static string Event(string kind, string id = "a")
    {
        return new JavaScriptSerializer().Serialize(new {
            @event = kind, action = DeskKey.ActionId, context = id,
            payload = new { isInMultiAction = false }
        });
    }
    public static void Main()
    {
        var status = new DeskKey.Status { state = "ready", updated = 100, seconds = 120 };
        Expect(status.Label(108) == "Copy 2m", "ready");
        Expect(status.Label(108.1) == "Off" && status.Label(98) == "Off", "stale or future");
        status.state = "buffering";
        status.seconds = 119;
        Expect(status.Label(104) == "119 / 120", "not enough buffered");
        status.seconds = 121;
        Expect(status.Label(104) == "Copy 2m", "enough buffered");
        foreach (string blocked in new [] { "off", "error", "copying", "paused", "unknown", null })
        {
            status.state = blocked;
            Expect(status.Label(104) != "Copy 2m", "blocked state");
        }

        int taps = 0, holds = 0;
        var k = new DeskKey(() => status.Label(104), menu => {
            if (menu) holds++; else taps++;
            return true;
        });
        Expect(k.Refresh().Count() == 0, "idle");
        k.Handle(Event("willAppear"), 0);
        Expect(k.Refresh().Count() == 1 && k.Refresh().Count() == 0, "only update on change");
        Expect(holds + taps == 0, "no launch on appearance");
        k.Handle(Event("keyDown"), 0);
        Expect(!k.Handle(Event("keyUp"), 10) && taps == 0, "no tap when disabled");
        k.Handle(Event("keyDown"), 500);
        k.Handle(Event("keyDown"), 800);
        k.Handle(Event("keyUp"), 950);
        Expect(holds == 1 && taps == 0, "open menu on held release, including when off");
        status.state = "ready";
        k.Handle(Event("keyDown"), 1400);
        k.Handle(Event("keyUp"), 1849);
        k.Handle(Event("keyUp"), 1850);
        Expect(taps == 1 && holds == 1, "tap only once");
        k.Handle(Event("keyDown"), 1870);
        k.Handle(Event("keyUp"), 1900);
        Expect(taps == 1, "debounce");
        k.Handle(Event("keyDown"), 2500);
        status.state = "paused";
        Expect(!k.Handle(Event("keyUp"), 2600) && taps == 1, "paused before release");
        k.Handle(Event("keyDown"), 3000);
        k.Handle(Event("willDisappear"), 3100);
        k.Handle(Event("keyUp"), 3550);
        Expect(holds == 1, "cancel on page change");
        k.Handle(Event("willAppear"), 4000);
        k.Handle(Event("keyDown"), 4050);
        k.Handle(Event("keyUp", "b"), 4900);
        k.Handle(Event("keyUp"), 20000);
        k.Handle(Event("keyDown").Replace(DeskKey.ActionId, "other"), 20100);
        k.Handle(Event("keyUp"), 20900);
        Expect(holds == 1, "ignore orphaned presses or unrelated actions");
        foreach (bool menu in new [] { true, false })
        {
            var info = DeskKey.StartInfo(menu);
            Expect(info.Arguments == (menu ? "menu" : "copy 2"), "literal arguments");
            Expect(info.FileName.EndsWith(@"\DeskTranscript\DeskTranscript.exe") &&
                !info.UseShellExecute && info.CreateNoWindow &&
                info.WindowStyle == ProcessWindowStyle.Hidden, "no console or shell");
        }
        Console.WriteLine("Desk Transcript key checks: " + checks);
    }
}
