using Sidedash.Core.Lights;
using Sidedash.Core.Shortcuts;
using Sidedash.Core.Storage;

namespace Sidedash.App.Forms;

/// <summary>
/// Home Assistant token, Canvas feed URL, Sunshade hotkey, focus scene. Secret boxes never show a stored value: they say
/// "Stored" and save only when something is typed. Save writes the secrets and config.json; the caller reloads sources.
/// </summary>
internal sealed class SettingsForm : Form
{
    private readonly string _dataDir;
    private readonly SidedashConfig _config;
    private readonly SecretStore _secrets;
    private readonly HttpClient _http;

    private readonly TextBox _token = new() { UseSystemPasswordChar = true, Width = 300, PlaceholderText = "Type to replace" };
    private readonly Label _tokenState = new() { AutoSize = true };
    private readonly Button _test = new() { Text = "Test", Width = 80, Height = 29 };
    private readonly Label _testResult = new() { AutoSize = true, ForeColor = Dark.Muted };
    private readonly TextBox _canvas = new() { UseSystemPasswordChar = true, Width = 400, PlaceholderText = "Type to replace" };
    private readonly Label _canvasState = new() { AutoSize = true };
    private readonly TextBox _hotkey = new() { Width = 300 };
    private readonly Label _hotkeyError = new() { AutoSize = true, ForeColor = Dark.Error };
    private readonly ComboBox _scene = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly Label _formError = new() { AutoSize = true, ForeColor = Dark.Error };

    /// <summary>The saved config, or null when the dialog was cancelled.</summary>
    public SidedashConfig? Saved { get; private set; }
    public bool TokenChanged { get; private set; }
    public bool CanvasChanged { get; private set; }

    public SettingsForm(string dataDir, SidedashConfig config, SecretStore secrets, HttpClient http)
    {
        _dataDir = dataDir;
        _config = config;
        _secrets = secrets;
        _http = http;

        Text = "Sidedash settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        ClientSize = new Size(520, 430);

        var y = 18;
        Place(Dark.Caption("Home Assistant token"), 20, ref y);
        _tokenState.Location = new Point(400, y - 22);
        Controls.Add(_tokenState);
        _token.Location = new Point(20, y);
        _test.Location = new Point(330, y - 2);
        Controls.Add(_token);
        Controls.Add(_test);
        y += 34;
        _testResult.Location = new Point(20, y);
        Controls.Add(_testResult);
        y += 34;

        Place(Dark.Caption("Canvas feed URL"), 20, ref y);
        _canvasState.Location = new Point(400, y - 22);
        Controls.Add(_canvasState);
        _canvas.Location = new Point(20, y);
        Controls.Add(_canvas);
        y += 46;

        Place(Dark.Caption("Sunshade on hotkey (empty to disable, for example Ctrl+Alt+Shift+F10)"), 20, ref y);
        _hotkey.Location = new Point(20, y);
        Controls.Add(_hotkey);
        y += 28;
        _hotkeyError.Location = new Point(20, y);
        Controls.Add(_hotkeyError);
        y += 26;

        Place(Dark.Caption("Focus scene"), 20, ref y);
        _scene.Location = new Point(20, y);
        Controls.Add(_scene);
        y += 46;

        _formError.Location = new Point(20, y);
        Controls.Add(_formError);

        var save = new Button { Text = "Save", Width = 90, Height = 31, Location = new Point(320, 384), DialogResult = DialogResult.None };
        var cancel = new Button { Text = "Cancel", Width = 90, Height = 31, Location = new Point(416, 384), DialogResult = DialogResult.Cancel };
        Controls.Add(save);
        Controls.Add(cancel);
        AcceptButton = save;
        CancelButton = cancel;

        _scene.Items.Add(new SceneItem("None", null));
        foreach (var s in config.Scenes) _scene.Items.Add(new SceneItem(s.Label, s.EntityId));
        _scene.SelectedIndex = Math.Max(0, _scene.Items.Cast<SceneItem>().ToList().FindIndex(i => i.EntityId == config.FocusScene));

        _hotkey.Text = config.SunshadeOnHotkey;
        ShowStored();

        _test.Click += async (_, _) => await RunTest();
        save.Click += (_, _) => Save();

        Dark.Apply(this);
        Dark.BringToFront(this);
    }

    private void Place(Label l, int x, ref int y)
    {
        l.Location = new Point(x, y);
        Controls.Add(l);
        y += 22;
    }

    private void ShowStored()
    {
        SetState(_tokenState, _secrets.Has("haToken"));
        SetState(_canvasState, _secrets.Has("canvasFeedUrl"));
    }

    private static void SetState(Label l, bool stored)
    {
        l.Text = stored ? "Stored" : "Not set";
        l.ForeColor = stored ? Dark.Ok : Dark.Dim;
    }

    private async Task RunTest()
    {
        _test.Enabled = false;
        _testResult.ForeColor = Dark.Muted;
        _testResult.Text = "Testing...";
        try
        {
            // The typed token if there is one, else the stored one. Neither is ever shown or logged.
            var typed = _token.Text.Trim();
            var ha = new HaClient(_http, new Uri(_config.HaBaseUrl), () => typed.Length > 0 ? typed : _secrets.Get("haToken"));
            var r = await ha.GetState("light.all_lights");
            if (IsDisposed) return; // closed while the test was running
            _testResult.ForeColor = r.Ok ? Dark.Ok : Dark.Error;
            _testResult.Text = r.Ok ? "OK" : r.Problem;
        }
        catch (ObjectDisposedException) { }
        finally
        {
            if (!IsDisposed) _test.Enabled = true;
        }
    }

    private void Save()
    {
        _hotkeyError.Text = "";
        _formError.Text = "";

        var hotkey = _hotkey.Text.Trim();
        if (hotkey.Length > 0 && !Hotkey.TryParse(hotkey, out _))
        {
            _hotkeyError.Text = "Not a valid hotkey. Use Ctrl, Alt, Shift or Win plus A-Z, 0-9 or F1-F24";
            return;
        }

        var canvas = _canvas.Text.Trim();
        if (canvas.Length > 0 &&
            !(Uri.TryCreate(canvas, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" or "webcal"))
        {
            _formError.Text = "The Canvas feed must be an https or webcal address";
            return;
        }

        var token = _token.Text.Trim();
        try
        {
            if (token.Length > 0) _secrets.Set("haToken", token);
            if (canvas.Length > 0) _secrets.Set("canvasFeedUrl", canvas);

            var scene = (_scene.SelectedItem as SceneItem)?.EntityId;
            // Start from what is on disk now, so hand edits to config.json made while the app ran are not overwritten.
            Saved = ConfigStore.Load(_dataDir) with { SunshadeOnHotkey = hotkey, FocusScene = scene };
            ConfigStore.Save(_dataDir, Saved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            Log.Error("settings: save failed", ex);
            _formError.Text = "Could not save. See the log in the data folder";
            Saved = null;
            return;
        }

        TokenChanged = token.Length > 0;
        CanvasChanged = canvas.Length > 0;
        DialogResult = DialogResult.OK;
        Close();
    }

    private sealed record SceneItem(string Label, string? EntityId)
    {
        public override string ToString() => Label;
    }
}
