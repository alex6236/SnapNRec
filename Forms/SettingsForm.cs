using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

public sealed class SettingsForm : Form
{
    private static readonly Color WindowBg = Color.FromArgb(32, 32, 32);
    private static readonly Color PanelBg = Color.FromArgb(39, 39, 39);
    private static readonly Color TextColor = Color.FromArgb(242, 242, 242);
    private static readonly Color MutedColor = Color.FromArgb(170, 170, 170);
    private static readonly Color AccentColor = Color.FromArgb(76, 194, 255);

    private readonly FluentField _shotFolder = new();
    private readonly FluentField _videoFolder = new();
    private readonly HotkeyBox _hotkeyRegion = new();
    private readonly HotkeyBox _hotkeyActive = new();
    private readonly HotkeyBox _hotkeyFull = new();
    private readonly HotkeyBox _hotkeyVideo = new();

    private readonly ToggleSwitch _copy = new();
    private readonly ToggleSwitch _shotCursor = new();
    private readonly ToggleSwitch _toolbar = new();
    private readonly ToggleSwitch _sound = new();
    private readonly ToggleSwitch _autoStart = new();
    private readonly ToggleSwitch _askLocation = new();
    private readonly ToggleSwitch _mouseChord = new();
    private readonly ToggleSwitch _systemSound = new();
    private readonly ToggleSwitch _cursor = new();
    private readonly ToggleSwitch _mic = new();
    private readonly ToggleSwitch _audioCheck = new();

    private readonly NumericUpDown _fps = new();
    private readonly NumericUpDown _maxMinutes = new();
    private readonly ComboBox _qualityCombo = new();
    private readonly ComboBox _micCombo = new();
    private readonly FluentButton _micRefresh = new() { Text = "Обновить", Width = 96 };
    private readonly FluentButton _micTest = new() { Text = "Проверить", Width = 96 };
    private readonly Label _micStatus = new() { Text = "", AutoSize = true, ForeColor = MutedColor };

    private readonly List<NavItem> _navItems = new();
    private readonly List<Panel> _pages = new();
    private readonly Panel _content = new();

    public AppSettings Result { get; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public SettingsForm(AppSettings settings)
    {
        Result = settings.Clone();

        Text = "Настройки";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(960, 660);
        MinimumSize = new Size(820, 580);
        BackColor = WindowBg;
        ForeColor = TextColor;
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.Sizable;

        BuildContent();
        BuildHeader();
        BuildFooter();

        LoadValues();

        _micRefresh.Click += async (_, _) => await LoadMicrophonesAsync();
        _micTest.Click += async (_, _) => await TestMicrophoneAsync();

        SelectPage(0);
    }

    private void BuildHeader()
    {
        var sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 220,
            BackColor = WindowBg
        };

        var stack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = WindowBg,
            Padding = new Padding(0, 0, 0, 0)
        };

        var title = new Label
        {
            Text = "Настройки",
            Font = new Font("Segoe UI Semibold", 13f),
            ForeColor = TextColor,
            Height = 58,
            Width = 214,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(18, 0, 0, 0),
            Margin = new Padding(0, 0, 0, 6)
        };

        stack.Controls.Add(title);

        string[] names = { "Общее", "Скриншоты", "Видео", "Горячие клавиши" };
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            var item = new NavItem(names[i]) { Width = 214, Margin = new Padding(0, 0, 0, 2) };
            item.Click += (_, _) => SelectPage(index);
            _navItems.Add(item);
            stack.Controls.Add(item);
        }

        sidebar.Controls.Add(stack);
        Controls.Add(sidebar);
    }

    private void BuildContent()
    {
        _content.Dock = DockStyle.Fill;
        _content.BackColor = WindowBg;
        _content.Padding = new Padding(8, 8, 8, 8);

        _pages.Add(BuildGeneralPage());
        _pages.Add(BuildScreenshotPage());
        _pages.Add(BuildVideoPage());
        _pages.Add(BuildHotkeyPage());

        foreach (Panel page in _pages)
        {
            _content.Controls.Add(page);
        }

        Controls.Add(_content);
    }

    private void BuildFooter()
    {
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            BackColor = WindowBg,
            Padding = new Padding(0, 14, 20, 14)
        };

        var save = new FluentButton { Text = "Сохранить", Width = 130, Accent = true, Dock = DockStyle.Right, Margin = new Padding(8, 0, 0, 0) };
        save.Click += (_, _) => SaveAndClose();

        var cancel = new FluentButton { Text = "Отмена", Width = 110, Dock = DockStyle.Right };
        cancel.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        footer.Controls.Add(cancel);
        footer.Controls.Add(save);
        Controls.Add(footer);
    }

    private Panel CreatePage()
    {
        return new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = WindowBg,
            AutoScroll = true,
            Visible = false
        };
    }

    private static TableLayoutPanel CreateTable()
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Padding = new Padding(16, 4, 16, 16),
            BackColor = WindowBg
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return table;
    }

    private static void AddHeader(TableLayoutPanel table, string text)
    {
        var label = new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = AccentColor,
            Font = new Font("Segoe UI Semibold", 9f),
            Margin = new Padding(0, 18, 0, 6)
        };
        table.Controls.Add(label);
        table.SetColumnSpan(label, 2);
    }

    private static void AddRow(TableLayoutPanel table, string caption, Control control)
    {
        var label = new Label
        {
            Text = caption,
            AutoSize = true,
            ForeColor = TextColor,
            Margin = new Padding(0, 12, 10, 8)
        };
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        control.Margin = new Padding(0, 7, 0, 7);
        table.Controls.Add(label);
        table.Controls.Add(control);
    }

    private static void AddToggleRow(TableLayoutPanel table, string caption, string hint, ToggleSwitch toggle)
    {
        var label = new Label
        {
            Text = string.IsNullOrEmpty(hint) ? caption : caption + "\n" + hint,
            AutoSize = true,
            ForeColor = TextColor,
            Margin = new Padding(0, 10, 10, 8)
        };

        toggle.Anchor = AnchorStyles.Right;
        toggle.Margin = new Padding(0, 12, 0, 8);
        table.Controls.Add(label);
        table.Controls.Add(toggle);
    }

    private static void AddHint(TableLayoutPanel table, string text)
    {
        var label = new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = MutedColor,
            Margin = new Padding(0, 2, 0, 10)
        };
        table.Controls.Add(label);
        table.SetColumnSpan(label, 2);
    }

    private Control MakeFolderRow(FluentField field)
    {
        var row = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, BackColor = WindowBg };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        field.Dock = DockStyle.Fill;

        var browse = new FluentButton { Text = "Обзор…", Dock = DockStyle.Fill, Margin = new Padding(6, 0, 0, 0), Height = 32 };
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { SelectedPath = field.Value };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                field.Value = dialog.SelectedPath;
            }
        };

        row.Controls.Add(field, 0, 0);
        row.Controls.Add(browse, 1, 0);
        return row;
    }

    private Panel BuildGeneralPage()
    {
        Panel page = CreatePage();
        var table = CreateTable();

        AddHeader(table, "Папки");
        AddRow(table, "Скриншоты", MakeFolderRow(_shotFolder));
        AddRow(table, "Видео", MakeFolderRow(_videoFolder));

        AddHeader(table, "Сохранение");
        AddToggleRow(table, "Спрашивать папку при сохранении", "Каждый раз открывается окно выбора места", _askLocation);
        AddToggleRow(table, "Копировать скриншот в буфер обмена", "", _copy);
        AddToggleRow(table, "Звуковой сигнал при снимке", "", _sound);
        AddToggleRow(table, "Запускать при входе в Windows", "", _autoStart);

        page.Controls.Add(table);
        return page;
    }

    private Panel BuildScreenshotPage()
    {
        Panel page = CreatePage();
        var table = CreateTable();

        AddHeader(table, "Скриншоты");
        AddToggleRow(table, "Показывать панель инструментов", "Панель появляется рядом с выделенной областью", _toolbar);
        AddToggleRow(table, "Показывать курсор на скриншоте", "Курсор попадёт в снимок там, где он находится", _shotCursor);
        AddToggleRow(table, "Вызов двумя кнопками мыши", "Нажать левую и правую одновременно", _mouseChord);
        AddHint(table, "Толщина линии, цвет и панель запоминаются между снимками.");

        page.Controls.Add(table);
        return page;
    }

    private Panel BuildVideoPage()
    {
        Panel page = CreatePage();
        var table = CreateTable();

        _fps.Minimum = 5;
        _fps.Maximum = 60;
        _fps.Width = 70;
        _fps.BackColor = Color.FromArgb(43, 43, 43);
        _fps.ForeColor = TextColor;
        _fps.BorderStyle = BorderStyle.FixedSingle;

        _maxMinutes.Minimum = 0;
        _maxMinutes.Maximum = 1440;
        _maxMinutes.Width = 70;
        _maxMinutes.BackColor = Color.FromArgb(43, 43, 43);
        _maxMinutes.ForeColor = TextColor;
        _maxMinutes.BorderStyle = BorderStyle.FixedSingle;

        _qualityCombo.Width = 300;
        _qualityCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _qualityCombo.FlatStyle = FlatStyle.Flat;
        _qualityCombo.BackColor = Color.FromArgb(43, 43, 43);
        _qualityCombo.ForeColor = TextColor;
        _qualityCombo.Items.AddRange(new object[]
        {
            "Экономное — файл меньше",
            "Обычное",
            "Высокое — чёткий текст"
        });

        _micCombo.Width = 300;
        _micCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _micCombo.FlatStyle = FlatStyle.Flat;
        _micCombo.BackColor = Color.FromArgb(43, 43, 43);
        _micCombo.ForeColor = TextColor;

        // Список устройств тянется по ширине, а кнопки имеют фиксированную ширину —
        // так кнопка «Проверить» не вылезает за край окна даже при его уменьшении.
        var micRow = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Fill,
            BackColor = WindowBg,
            Margin = new Padding(0)
        };
        micRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        micRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        micRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        micRow.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        _micCombo.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _micCombo.Margin = new Padding(0, 4, 6, 0);
        _micRefresh.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _micRefresh.Margin = new Padding(0, 0, 6, 0);
        _micTest.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _micTest.Margin = new Padding(0);
        micRow.Controls.Add(_micCombo, 0, 0);
        micRow.Controls.Add(_micRefresh, 1, 0);
        micRow.Controls.Add(_micTest, 2, 0);

        AddHeader(table, "Видео");
        AddToggleRow(table, "Звук компьютера", "То, что играет в колонках или наушниках", _systemSound);
        AddToggleRow(table, "Показывать курсор", "", _cursor);
        AddRow(table, "Кадров в секунду", _fps);
        AddRow(table, "Качество видео", _qualityCombo);
        AddRow(table, "Ограничение записи, мин", _maxMinutes);
        AddHint(table, "0 — без ограничения. Когда время выйдет, запись остановится сама.");
        AddToggleRow(table, "Проверка звука перед записью", "Показывать окно с полосками уровня звука в правом нижнем углу перед началом записи", _audioCheck);

        AddHeader(table, "Микрофон");
        AddToggleRow(table, "Записывать микрофон", "", _mic);
        AddRow(table, "Устройство", micRow);
        AddRow(table, "", _micStatus);

        page.Controls.Add(table);
        return page;
    }

    private Panel BuildHotkeyPage()
    {
        Panel page = CreatePage();
        var table = CreateTable();

        AddHeader(table, "Горячие клавиши");
        AddRow(table, "Снимок области", _hotkeyRegion);
        AddRow(table, "Снимок активного окна", _hotkeyActive);
        AddRow(table, "Снимок всего экрана", _hotkeyFull);
        AddRow(table, "Запись видео", _hotkeyVideo);
        AddHint(table, "Щёлкните по полю и нажмите нужное сочетание клавиш. Backspace — очистить (выключить), Esc — отмена. Если сочетание занято другой программой, приложение подберёт свободное.");

        page.Controls.Add(table);
        return page;
    }

    private void SelectPage(int index)
    {
        for (int i = 0; i < _pages.Count; i++)
        {
            _pages[i].Visible = i == index;
            if (_navItems.Count > i)
            {
                _navItems[i].Selected = i == index;
                _navItems[i].Invalidate();
            }
        }
    }

    private void LoadValues()
    {
        _shotFolder.Value = Result.ScreenshotFolder;
        _videoFolder.Value = Result.VideoFolder;
        _hotkeyRegion.Value = Result.HotkeyRegion;
        _hotkeyActive.Value = Result.HotkeyActiveWindow;
        _hotkeyFull.Value = Result.HotkeyFullScreen;
        _hotkeyVideo.Value = Result.HotkeyVideo;
        _hotkeyRegion.Width = 320;
        _hotkeyActive.Width = 320;
        _hotkeyFull.Width = 320;
        _hotkeyVideo.Width = 320;

        _copy.Checked = Result.CopyToClipboard;
        _shotCursor.Checked = Result.ShowCursorOnScreenshot;
        _toolbar.Checked = Result.ShowToolbar;
        _sound.Checked = Result.PlaySound;
        _autoStart.Checked = Result.AutoStart;
        _askLocation.Checked = Result.AskSaveLocation;
        _mouseChord.Checked = Result.MouseChordShot;
        _systemSound.Checked = Result.RecordSystemAudio;
        _cursor.Checked = Result.RecordCursor;
        _mic.Checked = Result.RecordMicrophone;
        _audioCheck.Checked = Result.AudioCheckBeforeRecord;

        _fps.Value = Math.Min(60, Math.Max(5, Result.VideoFps));
        _maxMinutes.Value = Math.Min(1440, Math.Max(0, Result.VideoMaxMinutes));
        _qualityCombo.SelectedIndex = Math.Min(2, Math.Max(0, Result.VideoQuality));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        }
        catch
        {
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _ = LoadMicrophonesAsync();
    }

    private async Task LoadMicrophonesAsync()
    {
        _micStatus.Text = "Ищу микрофоны…";
        _micCombo.Enabled = false;

        List<string> devices = await Task.Run(() => VideoRecorder.ListMicrophones());

        _micCombo.Items.Clear();
        foreach (string device in devices)
        {
            _micCombo.Items.Add(device);
        }

        _micCombo.Enabled = true;

        if (devices.Count == 0)
        {
            _micStatus.Text = "Микрофоны не найдены";
            return;
        }

        _micStatus.Text = "Найдено устройств: " + devices.Count;
        int index = devices.IndexOf(Result.MicrophoneDevice);
        _micCombo.SelectedIndex = index >= 0 ? index : 0;
    }

    private async Task TestMicrophoneAsync()
    {
        string device = _micCombo.SelectedItem?.ToString() ?? "";
        _micTest.Enabled = false;
        _micStatus.Text = "Говорите что-нибудь 3 секунды…";

        double level = await Task.Run(() => VideoRecorder.MeasureMicrophone(device, 3000));

        _micTest.Enabled = true;

        if (double.IsNaN(level))
        {
            _micStatus.Text = "Микрофон недоступен";
            MessageBox.Show(this, "Не удалось открыть микрофон. Проверьте, что он подключён и разрешён в Windows.",
                "Проверка микрофона", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _micStatus.Text = "Уровень: " + level.ToString("0") + " дБ";
        bool ok = level > -45;
        MessageBox.Show(this,
            "Уровень сигнала: " + level.ToString("0") + " дБ.\n\n" +
            (ok ? "Микрофон слышит звук — запись должна работать."
                : "Сигнал очень тихий или отсутствует. Проверьте, включён ли микрофон и не на нуле ли его громкость в Windows."),
            "Проверка микрофона", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void SaveAndClose()
    {
        string regionKey = _hotkeyRegion.Value.Trim();
        string activeKey = _hotkeyActive.Value.Trim();
        string fullKey = _hotkeyFull.Value.Trim();
        string videoKey = _hotkeyVideo.Value.Trim();
        string[] allKeys = { regionKey, activeKey, fullKey, videoKey };

        if (allKeys.Any(key => !string.IsNullOrEmpty(key) && !HotkeyParser.TryParse(key, out _, out _)))
        {
            MessageBox.Show(this, "Одно из сочетаний клавиш записано неверно.\nПример: Control+Shift+1, Alt+A, F9.",
                "Проверьте горячие клавиши", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        for (int i = 0; i < allKeys.Length; i++)
        {
            for (int j = i + 1; j < allKeys.Length; j++)
            {
                if (!string.IsNullOrEmpty(allKeys[i]) && !string.IsNullOrEmpty(allKeys[j]) && HotkeyParser.Same(allKeys[i], allKeys[j]))
                {
                    MessageBox.Show(this, "Одно и то же сочетание назначено двум действиям. Выберите разные.",
                        "Проверьте горячие клавиши", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
        }

        Result.ScreenshotFolder = _shotFolder.Value.Trim();
        Result.VideoFolder = _videoFolder.Value.Trim();
        Result.HotkeyRegion = regionKey;
        Result.HotkeyActiveWindow = activeKey;
        Result.HotkeyFullScreen = fullKey;
        Result.HotkeyVideo = videoKey;
        Result.CopyToClipboard = _copy.Checked;
        Result.ShowCursorOnScreenshot = _shotCursor.Checked;
        Result.ShowToolbar = _toolbar.Checked;
        Result.PlaySound = _sound.Checked;
        Result.AutoStart = _autoStart.Checked;
        Result.AskSaveLocation = _askLocation.Checked;
        Result.MouseChordShot = _mouseChord.Checked;
        Result.RecordSystemAudio = _systemSound.Checked;
        Result.RecordCursor = _cursor.Checked;
        Result.RecordMicrophone = _mic.Checked;
        Result.AudioCheckBeforeRecord = _audioCheck.Checked;
        Result.VideoFps = (int)_fps.Value;
        Result.VideoMaxMinutes = (int)_maxMinutes.Value;
        Result.VideoQuality = _qualityCombo.SelectedIndex < 0 ? 1 : _qualityCombo.SelectedIndex;


        if (_micCombo.SelectedItem != null)
        {
            Result.MicrophoneDevice = _micCombo.SelectedItem.ToString() ?? "";
        }

        try
        {
            Directory.CreateDirectory(Result.ScreenshotFolder);
            Directory.CreateDirectory(Result.VideoFolder);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Не удалось создать папку:\n" + ex.Message, "Проверьте пути",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        AutoStart.Apply(Result.AutoStart);
        SettingsStore.Save(Result);
        DialogResult = DialogResult.OK;
        Close();
    }
}




