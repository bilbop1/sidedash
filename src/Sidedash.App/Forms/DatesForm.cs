using System.Globalization;
using Sidedash.Core.Dates;
using Sidedash.Core.Storage;

namespace Sidedash.App.Forms;

/// <summary>Birthdays and custom dates: a list with Add, Edit and Delete. Save writes dates.json; the caller refreshes Coming up.</summary>
internal sealed class DatesForm : Form
{
    private readonly string _dataDir;
    private readonly List<DateEntry> _entries;
    private readonly ListView _list = new()
    {
        View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, Location = new Point(20, 20), Size = new Size(480, 280),
    };
    private readonly Button _edit = new() { Text = "Edit", Width = 90, Height = 31 };
    private readonly Button _delete = new() { Text = "Delete", Width = 90, Height = 31 };

    public bool Saved { get; private set; }

    public DatesForm(string dataDir)
    {
        _dataDir = dataDir;
        _entries = DatesStore.Load(dataDir);

        Text = "Sidedash dates";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(520, 410);

        _list.Columns.Add("Name", 230);
        _list.Columns.Add("Date", 130);
        _list.Columns.Add("Kind", 100);
        var add = new Button { Text = "Add", Width = 90, Height = 31, Location = new Point(20, 312) };
        _edit.Location = new Point(116, 312);
        _delete.Location = new Point(212, 312);
        var save = new Button { Text = "Save", Width = 90, Height = 31, Location = new Point(320, 364) };
        var cancel = new Button { Text = "Cancel", Width = 90, Height = 31, Location = new Point(416, 364), DialogResult = DialogResult.Cancel };
        Controls.AddRange([_list, add, _edit, _delete, save, cancel]);
        CancelButton = cancel;

        add.Click += (_, _) => AddEntry();
        _edit.Click += (_, _) => EditSelected();
        _delete.Click += (_, _) => DeleteSelected();
        _list.DoubleClick += (_, _) => EditSelected();
        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        save.Click += (_, _) => Save();

        Reload(null);
        Dark.Apply(this);
        Dark.BringToFront(this);
    }

    private void Reload(string? select)
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var e in _entries.OrderBy(e => e.Month).ThenBy(e => e.Day).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            var item = new ListViewItem(e.Name) { Tag = e, Selected = e.Id == select };
            item.SubItems.Add(Describe(e));
            item.SubItems.Add(e.Kind == DateEntryKind.Birthday ? "Birthday" : "Custom date");
            _list.Items.Add(item);
        }
        _list.EndUpdate();
        UpdateButtons();
    }

    internal static string Describe(DateEntry e)
    {
        var month = CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(e.Month);
        return e.Year is { } y ? $"{month} {e.Day}, {y}" : $"{month} {e.Day}";
    }

    private void UpdateButtons() => _edit.Enabled = _delete.Enabled = _list.SelectedItems.Count == 1;

    private DateEntry? Selected => _list.SelectedItems.Count == 1 ? (DateEntry)_list.SelectedItems[0].Tag! : null;

    private void AddEntry()
    {
        using var dlg = new EntryDialog(null);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result is not { } entry) return;
        _entries.Add(entry);
        Reload(entry.Id);
    }

    private void EditSelected()
    {
        if (Selected is not { } current) return;
        using var dlg = new EntryDialog(current);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result is not { } entry) return;
        _entries[_entries.FindIndex(e => e.Id == current.Id)] = entry;
        Reload(entry.Id);
    }

    private void DeleteSelected()
    {
        if (Selected is not { } current) return;
        _entries.RemoveAll(e => e.Id == current.Id);
        Reload(null);
    }

    private void Save()
    {
        try
        {
            DatesStore.Save(_dataDir, _entries);
            Saved = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("dates: save failed", ex);
            MessageBox.Show(this, "Could not save the dates. See the log in the data folder.", "Sidedash");
        }
    }

    /// <summary>Name, month, day, optional year, kind. Only real dates pass; Feb 29 is fine unless a non-leap year is given.</summary>
    private sealed class EntryDialog : Form
    {
        private readonly DateEntry? _existing;
        private readonly TextBox _name = new() { Width = 300, Location = new Point(20, 40), MaxLength = 80 };
        private readonly ComboBox _month = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, Location = new Point(20, 100) };
        private readonly NumericUpDown _day = new() { Minimum = 1, Maximum = 31, Value = 1, Width = 60, Location = new Point(172, 100) };
        private readonly TextBox _year = new() { Width = 80, Location = new Point(244, 100), MaxLength = 4 };
        private readonly ComboBox _kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Location = new Point(20, 160) };
        private readonly Label _error = new() { AutoSize = true, ForeColor = Dark.Error, Location = new Point(20, 196) };

        public DateEntry? Result { get; private set; }

        public EntryDialog(DateEntry? existing)
        {
            _existing = existing;
            Text = existing is null ? "Add date" : "Edit date";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(350, 290);

            var names = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames.Take(12).ToArray();
            _month.Items.AddRange(names);
            _kind.Items.AddRange(["Birthday", "Custom date"]);

            Controls.AddRange([
                Dark.Caption("Name").At(20, 18), _name,
                Dark.Caption("Month").At(20, 78), _month,
                Dark.Caption("Day").At(172, 78), _day,
                Dark.Caption("Year (optional)").At(244, 78), _year,
                Dark.Caption("Kind").At(20, 138), _kind,
                _error,
            ]);
            var ok = new Button { Text = "OK", Width = 90, Height = 31, Location = new Point(146, 240) };
            var cancel = new Button { Text = "Cancel", Width = 90, Height = 31, Location = new Point(242, 240), DialogResult = DialogResult.Cancel };
            Controls.AddRange([ok, cancel]);
            AcceptButton = ok;
            CancelButton = cancel;
            ok.Click += (_, _) => Accept();

            if (existing is null)
            {
                _month.SelectedIndex = DateTime.Today.Month - 1;
                _day.Value = DateTime.Today.Day;
                _kind.SelectedIndex = 0;
            }
            else
            {
                _name.Text = existing.Name;
                _month.SelectedIndex = existing.Month - 1;
                _day.Value = existing.Day;
                _year.Text = existing.Year?.ToString(CultureInfo.InvariantCulture) ?? "";
                _kind.SelectedIndex = existing.Kind == DateEntryKind.Birthday ? 0 : 1;
            }

            Dark.Apply(this);
        }

        private void Accept()
        {
            var name = _name.Text.Trim();
            if (name.Length == 0) { _error.Text = "Enter a name"; return; }

            int? year = null;
            var yearText = _year.Text.Trim();
            if (yearText.Length > 0)
            {
                if (!int.TryParse(yearText, NumberStyles.None, CultureInfo.InvariantCulture, out var y) || y is < 1900 or > 2200)
                {
                    _error.Text = "Year must be between 1900 and 2200, or empty";
                    return;
                }
                year = y;
            }

            var month = _month.SelectedIndex + 1;
            var day = (int)_day.Value;
            // 2000 is a leap year, so a year-less Feb 29 is allowed.
            if (day > DateTime.DaysInMonth(year ?? 2000, month))
            {
                _error.Text = month == 2 && day == 29 ? $"{year} had no Feb 29" : $"{_month.SelectedItem} has no day {day}";
                return;
            }

            Result = new DateEntry(
                _existing?.Id ?? Guid.NewGuid().ToString("N"), name, month, day, year,
                _kind.SelectedIndex == 0 ? DateEntryKind.Birthday : DateEntryKind.Custom);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}

internal static class ControlPlacement
{
    public static T At<T>(this T c, int x, int y) where T : Control
    {
        c.Location = new Point(x, y);
        return c;
    }
}
