using System.Runtime.InteropServices;

namespace Sidedash.App.Forms;

/// <summary>Dark styling for the two dialogs, using the dashboard's palette.</summary>
internal static class Dark
{
    public static readonly Color Bg = Color.FromArgb(0x0f, 0x0f, 0x10);
    public static readonly Color Card = Color.FromArgb(0x19, 0x19, 0x1b);
    public static readonly Color Raised = Color.FromArgb(0x23, 0x23, 0x25);
    public static readonly Color Text = Color.FromArgb(0xed, 0xed, 0xed);
    public static readonly Color Muted = Color.FromArgb(0xa1, 0xa1, 0xa6);
    public static readonly Color Dim = Color.FromArgb(0x85, 0x85, 0x8b);
    public static readonly Color Accent = Color.FromArgb(0xf2, 0xb2, 0x4c);
    public static readonly Color Error = Color.FromArgb(0xff, 0x6b, 0x6b);
    public static readonly Color Ok = Color.FromArgb(0x7c, 0xc8, 0x9a);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Applies the palette to a form and everything on it (call after the controls exist).</summary>
    public static void Apply(Form form)
    {
        form.BackColor = Bg;
        form.ForeColor = Text;
        form.Font = new Font("Segoe UI", 10f);
        form.HandleCreated += (_, _) =>
        {
            var on = 1;
            DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int)); // immersive dark title bar
        };
        Style(form);
    }

    private static void Style(Control c)
    {
        foreach (Control child in c.Controls)
        {
            switch (child)
            {
                case Button b:
                    b.FlatStyle = FlatStyle.Flat;
                    b.FlatAppearance.BorderColor = Color.FromArgb(0x3a, 0x3a, 0x3d);
                    b.BackColor = Raised;
                    b.ForeColor = Text;
                    b.UseVisualStyleBackColor = false;
                    break;
                case TextBox t:
                    t.BorderStyle = BorderStyle.FixedSingle;
                    t.BackColor = Card;
                    t.ForeColor = Text;
                    break;
                case ComboBox cb:
                    cb.FlatStyle = FlatStyle.Flat;
                    cb.BackColor = Card;
                    cb.ForeColor = Text;
                    break;
                case NumericUpDown n:
                    n.BackColor = Card;
                    n.ForeColor = Text;
                    break;
                case ListView lv:
                    lv.BackColor = Card;
                    lv.ForeColor = Text;
                    lv.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case Label l when l.ForeColor == SystemColors.ControlText:
                    l.ForeColor = Text;
                    break;
            }
            Style(child);
        }
    }

    /// <summary>
    /// These dialogs are the one place the app may take focus. Windows only lets the foreground app do that, and a page click
    /// is not input to us, so use the zero-length mouse-input nudge (the same one the focus guard uses) before activating.
    /// </summary>
    public static void BringToFront(Form f)
    {
        f.TopMost = true;
        f.Shown += (_, _) =>
        {
            if (!Native.SetForegroundWindow(f.Handle))
            {
                var nudge = new[] { new Native.MOUSE_INPUT() };
                Native.SendInput(1, nudge, Marshal.SizeOf<Native.MOUSE_INPUT>());
                Native.SetForegroundWindow(f.Handle);
            }
            f.Activate();
        };
    }

    /// <summary>
    /// Centers <paramref name="f"/> on <paramref name="area"/> (the monitor the dash lives on) so a dialog opened from the
    /// dash appears where the click happened, not behind a game on the main monitor. Call before ShowDialog.
    /// </summary>
    public static void CenterOn(Form f, Rectangle? area)
    {
        if (area is not { } a) return;
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(a.Left + (a.Width - f.Width) / 2, a.Top + (a.Height - f.Height) / 2);
    }

    public static Label Caption(string text) => new() { Text = text, AutoSize = true, ForeColor = Muted };
}
