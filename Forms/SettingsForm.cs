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
    private Color WindowBg = Color.FromArgb(32, 32, 32);
    private Color TextColor = Color.FromArgb(242, 242, 242);
    private Color MutedColor = Color.FromArgb(170, 170, 170);
    private Color AccentColor = Color.FromArgb(76, 194, 255);

    private readonly List<Control> _extraPanels = new();
    private readonly List<TableLayoutPanel> _tables = new();
    private readonly List<Label> _textLabels = new();
    private readonly List<Label> _mutedLabels = new();
    private readonly List<Label> _accentLabels = new();
    private Panel _sidebar = null!;
    private FlowLayoutPanel _navStack = null!;
    private Label _titleLabel = null!;
    private Panel _footer = null!;
    private Label? _fontLabel;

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
    private readonly ToggleSwitch _notifications = new();
    private readonly ToggleSwitch _autoStart = new();
    private readonly ToggleSwitch _askLocation = new();
    private readonly ToggleSwitch _mouseChord = new();
    private readonly ToggleSwitch _systemSound = new();
    private readonly ToggleSwitch _cursor = new();
    private readonly ToggleSwitch _mic = new();
    private readonly ToggleSwitch _audioCheck = new();
    private readonly ToggleSwitch _shareTelegram = new();
    private readonly ToggleSwitch _shareMax = new();
    private readonly ToggleSwitch _shareVk = new();
    private readonly ToggleSwitch _shareOnlyInstalled = new();
    private readonly ToggleSwitch _darkTheme = new();

    private readonly NumericUpDown _fps = new();
    private readonly NumericUpDown _maxMinutes = new();
    private readonly ComboBox _qualityCombo = new();
    private readonly ComboBox _languageCombo = new();
    private readonly NumericUpDown _fontSizeBox = new();
    private readonly ComboBox _micCombo = new();
    private readonly FluentButton _micRefresh = new() { Text = Loc.T("Обновить", "Refresh"), Width = UiFonts.S(96) };
    private readonly FluentButton _micTest = new() { Text = Loc.T("Проверить", "Test"), Width = UiFonts.S(96) };
    private readonly Label _micStatus = new() { Text = "", AutoSize = true, ForeColor = Color.FromArgb(170, 170, 170) };

    private readonly List<NavItem> _navItems = new();
    private readonly List<Panel> _pages = new();
    private readonly Panel _content = new();
    private readonly System.Windows.Forms.Timer _fontPreviewTimer = new() { Interval = 300 };
    private readonly int _startPage;
    private readonly bool _focusFontOnShow;

    public AppSettings Result { get; }
    public bool PreviewRequested { get; private set; }
    public int CurrentPage { get; private set; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public SettingsForm(AppSettings settings, int startPage = 0, bool focusFontField = false)
    {
        Result = settings.Clone();
        _startPage = startPage;
        _focusFontOnShow = focusFontField;

        Text = Loc.T("Настройки", "Settings");
        Icon = AppIcon.Window;
        StartPosition = FormStartPosition.CenterParent;
        Rectangle work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        int maxW = Math.Max(560, work.Width - 40);
        int maxH = Math.Max(420, work.Height - 60);
        ClientSize = new Size(Math.Min(UiFonts.S(960), maxW), Math.Min(UiFonts.S(660), maxH));
        MinimumSize = new Size(Math.Min(UiFonts.S(820), maxW), Math.Min(UiFonts.S(580), maxH));
        BackColor = WindowBg;
        ForeColor = TextColor;
        Font = UiFonts.Base();
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.Sizable;

        BuildContent();
        BuildHeader();
        BuildFooter();

        LoadValues();

        _darkTheme.CheckedChanged += (_, _) =>
        {
            Result.DarkTheme = _darkTheme.Checked;
            ApplyTheme();
        };

        _fontSizeBox.ValueChanged += (_, _) => ScheduleFontPreview();
        _fontSizeBox.TextChanged += (_, _) => ScheduleFontPreview();
        _fontPreviewTimer.Tick += (_, _) => ApplyFontPreview();

        _micRefresh.Click += async (_, _) => await LoadMicrophonesAsync();
        _micTest.Click += async (_, _) => await TestMicrophoneAsync();

        ApplyTheme();
        SelectPage(Math.Min(_pages.Count - 1, Math.Max(0, _startPage)));
    }

    private void BuildHeader()
    {
        _sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = UiFonts.S(220),
            BackColor = WindowBg
        };

        _navStack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = WindowBg,
            Padding = new Padding(0, 0, 0, 0)
        };

        _titleLabel = new Label
        {
            Text = Loc.T("Настройки", "Settings"),
            Font = UiFonts.Semibold(13f),
            ForeColor = TextColor,
            Height = UiFonts.S(58),
            Width = UiFonts.S(214),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(UiFonts.S(18), 0, 0, 0),
            Margin = new Padding(0, 0, 0, UiFonts.S(6))
        };
        _textLabels.Add(_titleLabel);

        _navStack.Controls.Add(_titleLabel);

        string[] names = { Loc.T("Общее", "General"), Loc.T("Скриншоты", "Screenshots"), Loc.T("Видео", "Video"), Loc.T("Горячие клавиши", "Hotkeys"), Loc.T("Поделиться", "Share") };
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            var item = new NavItem(names[i]) { Width = UiFonts.S(214), Margin = new Padding(0, 0, 0, UiFonts.S(2)) };
            item.Click += (_, _) => SelectPage(index);
            _navItems.Add(item);
            _navStack.Controls.Add(item);
        }

        _sidebar.Controls.Add(_navStack);
        Controls.Add(_sidebar);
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
        _pages.Add(BuildSharePage());

        foreach (Panel page in _pages)
        {
            _content.Controls.Add(page);
        }

        Controls.Add(_content);
    }

    private void BuildFooter()
    {
        _footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = UiFonts.S(64),
            BackColor = WindowBg,
            Padding = new Padding(0, UiFonts.S(14), UiFonts.S(20), UiFonts.S(14))
        };

        var save = new FluentButton { Text = Loc.T("Сохранить", "Save"), Width = UiFonts.S(130), Accent = true, Dock = DockStyle.Right, Margin = new Padding(UiFonts.S(8), 0, 0, 0) };
        save.Click += (_, _) => SaveAndClose();

        var cancel = new FluentButton { Text = Loc.T("Отмена", "Cancel"), Width = UiFonts.S(110), Dock = DockStyle.Right };
        cancel.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _fontLabel = new Label
        {
            Text = Loc.T("Размер шрифта", "Font size"),
            AutoSize = true,
            ForeColor = TextColor
        };
        _textLabels.Add(_fontLabel);

        _fontSizeBox.Minimum = UiFonts.MinSize;
        _fontSizeBox.Maximum = UiFonts.MaxSize;
        _fontSizeBox.Width = UiFonts.S(90);
        _fontSizeBox.Font = UiFonts.Base();
        _fontSizeBox.BackColor = Color.FromArgb(43, 43, 43);
        _fontSizeBox.ForeColor = TextColor;
        _fontSizeBox.BorderStyle = BorderStyle.FixedSingle;

        _footer.Controls.Add(_fontLabel);
        _footer.Controls.Add(_fontSizeBox);
        _footer.Resize += (_, _) => LayoutFooterFont();
        _footer.Layout += (_, _) => LayoutFooterFont();

        _footer.Controls.Add(cancel);
        _footer.Controls.Add(save);
        Controls.Add(_footer);
        LayoutFooterFont();
    }

    private void LayoutFooterFont()
    {
        if (_fontLabel == null)
        {
            return;
        }

        int pad = UiFonts.S(20);
        _fontSizeBox.Width = UiFonts.S(90);
        _fontLabel.Location = new Point(
            pad,
            Math.Max(0, (_footer.ClientSize.Height - _fontLabel.Height) / 2));
        _fontSizeBox.Location = new Point(
            _fontLabel.Right + UiFonts.S(12),
            Math.Max(0, (_footer.ClientSize.Height - _fontSizeBox.Height) / 2));
    }

    private Panel CreatePage()
    {
        var page = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = WindowBg,
            AutoScroll = true,
            Visible = false
        };
        _extraPanels.Add(page);
        return page;
    }

    private TableLayoutPanel CreateTable()
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Padding = new Padding(UiFonts.S(16), UiFonts.S(4), UiFonts.S(16), UiFonts.S(16)),
            BackColor = WindowBg
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiFonts.S(260)));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _tables.Add(table);
        return table;
    }

    private void AddHeader(TableLayoutPanel table, string text)
    {
        var label = new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = AccentColor,
            Font = UiFonts.Semibold(9f),
            Margin = new Padding(0, UiFonts.S(18), 0, UiFonts.S(6))
        };
        _accentLabels.Add(label);
        table.Controls.Add(label);
        table.SetColumnSpan(label, 2);
    }

    private void AddRow(TableLayoutPanel table, string caption, Control control)
    {
        var label = new Label
        {
            Text = caption,
            AutoSize = true,
            ForeColor = TextColor,
            Margin = new Padding(0, UiFonts.S(12), UiFonts.S(10), UiFonts.S(8))
        };
        _textLabels.Add(label);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        control.Margin = new Padding(0, UiFonts.S(7), 0, UiFonts.S(7));
        table.Controls.Add(label);
        table.Controls.Add(control);
    }

    private void AddToggleRow(TableLayoutPanel table, string caption, string hint, ToggleSwitch toggle)
    {
        var label = new Label
        {
            Text = string.IsNullOrEmpty(hint) ? caption : caption + "\n" + hint,
            AutoSize = true,
            ForeColor = TextColor,
            Margin = new Padding(0, UiFonts.S(10), UiFonts.S(10), UiFonts.S(8))
        };
        _textLabels.Add(label);

        toggle.Anchor = AnchorStyles.Right;
        toggle.Margin = new Padding(0, UiFonts.S(12), 0, UiFonts.S(8));
        table.Controls.Add(label);
        table.Controls.Add(toggle);
    }

    private void AddHint(TableLayoutPanel table, string text)
    {
        var label = new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = MutedColor,
            Margin = new Padding(0, UiFonts.S(2), 0, UiFonts.S(10))
        };
        _mutedLabels.Add(label);
        table.Controls.Add(label);
        table.SetColumnSpan(label, 2);
    }

    private Control MakeFolderRow(FluentField field)
    {
        var row = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill, BackColor = WindowBg };
        _tables.Add(row);
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiFonts.S(100)));
        field.Dock = DockStyle.Fill;

        var browse = new FluentButton { Text = Loc.T("Обзор…", "Browse…"), Dock = DockStyle.Fill, Margin = new Padding(UiFonts.S(6), 0, 0, 0), Height = UiFonts.S(32) };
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

        AddHeader(table, Loc.T("Папки", "Folders"));
        AddRow(table, Loc.T("Скриншоты", "Screenshots"), MakeFolderRow(_shotFolder));
        AddRow(table, Loc.T("Видео", "Video"), MakeFolderRow(_videoFolder));

        AddHeader(table, Loc.T("Сохранение", "Saving"));
        AddToggleRow(table, Loc.T("Спрашивать папку при сохранении", "Ask for folder when saving"), Loc.T("Каждый раз открывается окно выбора места", "A file dialog opens every time"), _askLocation);
        AddToggleRow(table, Loc.T("Копировать скриншот в буфер обмена", "Copy screenshot to the clipboard"), "", _copy);
        AddToggleRow(table, Loc.T("Звуковой сигнал при снимке", "Sound on screenshot"), "", _sound);
        AddToggleRow(table, Loc.T("Уведомления в трее", "Tray notifications"), Loc.T("Всплывающие сообщения о сохранении, записи и ошибках", "Balloon messages about saving, recording and errors"), _notifications);

        if (!SettingsStore.IsPortable)
        {
            AddToggleRow(table, Loc.T("Запускать при входе в Windows", "Run at Windows startup"), "", _autoStart);
        }

        _languageCombo.Width = UiFonts.S(220);
        _languageCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _languageCombo.FlatStyle = FlatStyle.Flat;
        _languageCombo.BackColor = Color.FromArgb(43, 43, 43);
        _languageCombo.ForeColor = TextColor;
        MakeThemedCombo(_languageCombo);
        _languageCombo.Items.AddRange(new object[]
        {
            Loc.T("Как в Windows", "Same as Windows"),
            "Русский",
            "English"
        });
        AddHeader(table, Loc.T("Интерфейс", "Interface"));
        AddRow(table, Loc.T("Язык интерфейса", "Interface language"), _languageCombo);
        AddToggleRow(table, Loc.T("Тёмная тема", "Dark theme"), "", _darkTheme);

        page.Controls.Add(table);
        return page;
    }

    private Panel BuildScreenshotPage()
    {
        Panel page = CreatePage();
        var table = CreateTable();

        AddHeader(table, Loc.T("Скриншоты", "Screenshots"));
        AddToggleRow(table, Loc.T("Показывать панель инструментов", "Show toolbar"), Loc.T("Панель появляется рядом с выделенной областью", "The toolbar appears next to the selected area"), _toolbar);
        AddToggleRow(table, Loc.T("Показывать курсор на скриншоте", "Show cursor in screenshots"), Loc.T("Курсор попадёт в снимок там, где он находится", "The cursor is drawn where it is"), _shotCursor);
        AddToggleRow(table, Loc.T("Вызов двумя кнопками мыши", "Trigger with two mouse buttons"), Loc.T("Нажать левую и правую одновременно", "Press left and right buttons together"), _mouseChord);
        AddHint(table, Loc.T("Толщина линии, цвет и панель запоминаются между снимками.", "Line width, color and toolbar are remembered between screenshots."));

        page.Controls.Add(table);
        return page;
    }

    private Panel BuildVideoPage()
    {
        Panel page = CreatePage();
        var table = CreateTable();

        _fps.Minimum = 5;
        _fps.Maximum = 60;
        _fps.Width = UiFonts.S(70);
        _fps.Font = UiFonts.Base();
        _fps.BackColor = Color.FromArgb(43, 43, 43);
        _fps.ForeColor = TextColor;
        _fps.BorderStyle = BorderStyle.FixedSingle;

        _maxMinutes.Minimum = 0;
        _maxMinutes.Maximum = 1440;
        _maxMinutes.Width = UiFonts.S(70);
        _maxMinutes.Font = UiFonts.Base();
        _maxMinutes.BackColor = Color.FromArgb(43, 43, 43);
        _maxMinutes.ForeColor = TextColor;
        _maxMinutes.BorderStyle = BorderStyle.FixedSingle;

        _qualityCombo.Width = UiFonts.S(300);
        _qualityCombo.Font = UiFonts.Base();
        _qualityCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _qualityCombo.FlatStyle = FlatStyle.Flat;
        _qualityCombo.BackColor = Color.FromArgb(43, 43, 43);
        _qualityCombo.ForeColor = TextColor;
        MakeThemedCombo(_qualityCombo);
        _qualityCombo.Items.AddRange(new object[]
        {
            Loc.T("Экономное — файл меньше", "Economy — smaller file"),
            Loc.T("Обычное", "Normal"),
            Loc.T("Высокое — чёткий текст", "High — crisp text")
        });

        _micCombo.Width = UiFonts.S(300);
        _micCombo.Font = UiFonts.Base();
        _micCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        _micCombo.FlatStyle = FlatStyle.Flat;
        _micCombo.BackColor = Color.FromArgb(43, 43, 43);
        _micCombo.ForeColor = TextColor;
        MakeThemedCombo(_micCombo);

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
        _tables.Add(micRow);
        micRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        micRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiFonts.S(104)));
        micRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiFonts.S(100)));
        micRow.RowStyles.Add(new RowStyle(SizeType.Absolute, UiFonts.S(34)));
        _micCombo.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _micCombo.Margin = new Padding(0, UiFonts.S(4), UiFonts.S(6), 0);
        _micRefresh.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _micRefresh.Margin = new Padding(0, 0, UiFonts.S(6), 0);
        _micTest.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _micTest.Margin = new Padding(0);
        micRow.Controls.Add(_micCombo, 0, 0);
        micRow.Controls.Add(_micRefresh, 1, 0);
        micRow.Controls.Add(_micTest, 2, 0);

        AddHeader(table, Loc.T("Видео", "Video"));
        AddToggleRow(table, Loc.T("Звук компьютера", "Computer sound"), Loc.T("То, что играет в колонках или наушниках", "What plays in the speakers or headphones"), _systemSound);
        AddToggleRow(table, Loc.T("Показывать курсор", "Show cursor"), "", _cursor);
        AddRow(table, Loc.T("Кадров в секунду", "Frames per second"), _fps);
        AddRow(table, Loc.T("Качество видео", "Video quality"), _qualityCombo);
        AddRow(table, Loc.T("Ограничение записи, мин", "Recording limit, min"), _maxMinutes);
        AddHint(table, Loc.T("0 — без ограничения. Когда время выйдет, запись остановится сама.", "0 — no limit. When time is up, recording stops automatically."));
        AddToggleRow(table, Loc.T("Проверка звука перед записью", "Sound check before recording"), Loc.T("Показывать окно с полосками уровня звука в правом нижнем углу перед началом записи", "Show the level meter window in the bottom-right corner before recording"), _audioCheck);

        AddHeader(table, Loc.T("Микрофон", "Microphone"));
        AddToggleRow(table, Loc.T("Записывать микрофон", "Record microphone"), "", _mic);
        AddRow(table, Loc.T("Устройство", "Device"), micRow);
        AddRow(table, "", _micStatus);

        page.Controls.Add(table);
        return page;
    }

    private Panel BuildHotkeyPage()
    {
        Panel page = CreatePage();
        var table = CreateTable();

        AddHeader(table, Loc.T("Горячие клавиши", "Hotkeys"));
        AddRow(table, Loc.T("Снимок области", "Area screenshot"), _hotkeyRegion);
        AddRow(table, Loc.T("Снимок активного окна", "Active window screenshot"), _hotkeyActive);
        AddRow(table, Loc.T("Снимок всего экрана", "Full screen screenshot"), _hotkeyFull);
        AddRow(table, Loc.T("Запись видео", "Video recording"), _hotkeyVideo);
        AddHint(table, Loc.T("Щёлкните по полю и нажмите нужное сочетание клавиш. Backspace — очистить (выключить), Esc — отмена. Если сочетание занято другой программой, приложение подберёт свободное.", "Click the field and press the hotkey. Backspace — clear (disable), Esc — cancel. If the hotkey is taken by another program, a free one will be chosen."));

        page.Controls.Add(table);
        return page;
    }

    private Panel BuildSharePage()
    {
        Panel page = CreatePage();
        var table = CreateTable();

        AddHeader(table, Loc.T("Поделиться", "Share"));
        AddHint(table, Loc.T("Кнопка «Поделиться» кладёт снимок или видео в буфер обмена и открывает выбранную сеть. Вставьте файл в чат (Ctrl+V) и отправьте.",
            "The Share button puts the screenshot or video into the clipboard and opens the chosen network. Paste it into a chat (Ctrl+V) and send."));
        AddToggleRow(table, "Telegram", "", _shareTelegram);
        AddToggleRow(table, "MAX", "", _shareMax);
        AddToggleRow(table, Loc.T("ВКонтакте", "VKontakte"), "", _shareVk);

        AddHeader(table, Loc.T("Открытие", "Opening"));
        AddToggleRow(table, Loc.T("Только установленные приложения", "Only installed apps"),
            Loc.T("Скрывать сети, которых нет на этом компьютере", "Hide networks that are not installed on this computer"), _shareOnlyInstalled);
        AddHint(table, Loc.T("Найдено на этом компьютере: ", "Found on this computer: ") + ShareService.DescribeInstalled());

        page.Controls.Add(table);
        return page;
    }

    /// <summary>
    /// Обычный ComboBox на тёмной теме рисует текст системным тёмным цветом
    /// (и в закрытом поле, и в раскрытом списке), поэтому пункты рисуем сами.
    /// </summary>
    private void MakeThemedCombo(ComboBox combo)
    {
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.Font = UiFonts.Base();
        combo.ItemHeight = Math.Max(UiFonts.S(16), combo.Font.Height + UiFonts.S(5));
        combo.DrawItem += ThemedComboDrawItem;
    }

    private void ThemedComboDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox combo)
        {
            return;
        }

        bool light = !Result.DarkTheme;
        Color enabledBack = light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(43, 43, 43);
        Color disabledBack = light ? Color.FromArgb(235, 235, 235) : Color.FromArgb(54, 54, 54);
        Color back = combo.Enabled ? enabledBack : disabledBack;
        using (var brush = new SolidBrush(back))
        {
            e.Graphics.FillRectangle(brush, e.Bounds);
        }

        // Для закрытого поля Windows присылает отрисовку с e.Index = -1 —
        // тогда рисуем выбранный пункт сами.
        int index = e.Index >= 0 ? e.Index : combo.SelectedIndex;
        if (index >= 0 && index < combo.Items.Count)
        {
            string text = combo.GetItemText(combo.Items[index]);
            Color enabledFore = light ? Color.FromArgb(25, 25, 25) : Color.FromArgb(242, 242, 242);
            Color disabledFore = light ? Color.FromArgb(120, 120, 120) : Color.FromArgb(200, 200, 200);
            Color fore = combo.Enabled ? enabledFore : disabledFore;
            TextRenderer.DrawText(e.Graphics, text, combo.Font, e.Bounds, fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Перекрашивает окно настроек под выбранную тему (тёмную или светлую).</summary>
    private void ApplyTheme()
    {
        bool light = !Result.DarkTheme;
        UiPalette p = UiPalette.For(light);

        WindowBg = p.WindowBg;
        TextColor = p.Text;
        MutedColor = p.Muted;
        AccentColor = p.Accent;

        BackColor = WindowBg;
        ForeColor = TextColor;
        _content.BackColor = WindowBg;
        _sidebar.BackColor = WindowBg;
        _navStack.BackColor = WindowBg;
        _footer.BackColor = WindowBg;

        _titleLabel.ForeColor = TextColor;

        foreach (Panel panel in _extraPanels.OfType<Panel>())
        {
            panel.BackColor = WindowBg;
        }

        foreach (TableLayoutPanel table in _tables)
        {
            table.BackColor = WindowBg;
        }

        foreach (Label label in _textLabels)
        {
            label.ForeColor = TextColor;
        }

        foreach (Label label in _mutedLabels)
        {
            label.ForeColor = MutedColor;
        }

        foreach (Label label in _accentLabels)
        {
            label.ForeColor = AccentColor;
        }

        Color comboBack = light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(43, 43, 43);
        Color comboFore = light ? Color.FromArgb(25, 25, 25) : Color.FromArgb(242, 242, 242);
        foreach (ComboBox combo in new[] { _languageCombo, _qualityCombo, _micCombo })
        {
            combo.BackColor = comboBack;
            combo.ForeColor = comboFore;
            combo.Invalidate();
        }

        _fps.BackColor = comboBack;
        _fps.ForeColor = comboFore;
        _maxMinutes.BackColor = comboBack;
        _maxMinutes.ForeColor = comboFore;
        _fontSizeBox.BackColor = comboBack;
        _fontSizeBox.ForeColor = comboFore;

        _micStatus.ForeColor = MutedColor;

        ApplyControlTheme(this, light);
        Invalidate(true);
        ApplyTitleBarTheme();
    }

    private static void ApplyControlTheme(Control root, bool light)
    {
        foreach (Control control in root.Controls)
        {
            if (control is IThemedControl themed)
            {
                themed.Light = light;
            }

            ApplyControlTheme(control, light);
        }
    }

    private void ApplyTitleBarTheme()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        try
        {
            int dark = Result.DarkTheme ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        }
        catch
        {
            // старая Windows может не поддерживать этот атрибут — заголовок просто останется системным
        }
    }

    private void SelectPage(int index)
    {
        CurrentPage = index;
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

    private int ReadFontSize()
    {
        string text = _fontSizeBox.Text.Trim();
        int value;
        if (!int.TryParse(text, out value))
        {
            value = (int)_fontSizeBox.Value;
        }

        return Math.Min(UiFonts.MaxSize, Math.Max(UiFonts.MinSize, value));
    }

    private void ScheduleFontPreview()
    {
        _fontPreviewTimer.Stop();
        _fontPreviewTimer.Start();
    }

    private void ApplyFontPreview()
    {
        _fontPreviewTimer.Stop();
        int size = ReadFontSize();
        if (size == (int)Math.Round(UiFonts.Size))
        {
            return;
        }

        CaptureSettingsValues();
        Result.UiFontSize = size;
        PreviewRequested = true;
        DialogResult = DialogResult.Cancel;
        Close();
    }

    private void LoadValues()
    {
        _shotFolder.Value = Result.ScreenshotFolder;
        _videoFolder.Value = Result.VideoFolder;
        _hotkeyRegion.Value = Result.HotkeyRegion;
        _hotkeyActive.Value = Result.HotkeyActiveWindow;
        _hotkeyFull.Value = Result.HotkeyFullScreen;
        _hotkeyVideo.Value = Result.HotkeyVideo;
        _hotkeyRegion.Width = UiFonts.S(320);
        _hotkeyActive.Width = UiFonts.S(320);
        _hotkeyFull.Width = UiFonts.S(320);
        _hotkeyVideo.Width = UiFonts.S(320);

        _copy.Checked = Result.CopyToClipboard;
        _shotCursor.Checked = Result.ShowCursorOnScreenshot;
        _toolbar.Checked = Result.ShowToolbar;
        _sound.Checked = Result.PlaySound;
        _notifications.Checked = Result.ShowNotifications;
        _autoStart.Checked = Result.AutoStart;
        _askLocation.Checked = Result.AskSaveLocation;
        _mouseChord.Checked = Result.MouseChordShot;
        _systemSound.Checked = Result.RecordSystemAudio;
        _cursor.Checked = Result.RecordCursor;
        _mic.Checked = Result.RecordMicrophone;
        _audioCheck.Checked = Result.AudioCheckBeforeRecord;
        _shareTelegram.Checked = Result.ShareTelegram;
        _shareMax.Checked = Result.ShareMax;
        _shareVk.Checked = Result.ShareVk;
        _shareOnlyInstalled.Checked = Result.ShareOnlyInstalled;
        _darkTheme.Checked = Result.DarkTheme;

        _fps.Value = Math.Min(60, Math.Max(5, Result.VideoFps));
        _maxMinutes.Value = Math.Min(1440, Math.Max(0, Result.VideoMaxMinutes));
        _qualityCombo.SelectedIndex = Math.Min(2, Math.Max(0, Result.VideoQuality));
        _languageCombo.SelectedIndex = Math.Min(2, Math.Max(0, Result.Language));
        _fontSizeBox.Value = Math.Min(UiFonts.MaxSize, Math.Max(UiFonts.MinSize, Result.UiFontSize));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTitleBarTheme();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_focusFontOnShow && _pages.Count > 0)
        {
            BeginInvoke(new Action(() =>
            {
                _fontSizeBox.Focus();
                _fontSizeBox.Select(0, _fontSizeBox.Text.Length);
            }));
        }

        _ = LoadMicrophonesAsync();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _fontPreviewTimer.Stop();
        _fontPreviewTimer.Dispose();
        base.OnFormClosed(e);
    }

    private async Task LoadMicrophonesAsync()
    {
        _micStatus.Text = Loc.T("Ищу микрофоны…", "Looking for microphones…");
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
            _micStatus.Text = Loc.T("Микрофоны не найдены", "No microphones found");
            return;
        }

        _micStatus.Text = Loc.T("Найдено устройств: ", "Devices found: ") + devices.Count;
        int index = devices.IndexOf(Result.MicrophoneDevice);
        _micCombo.SelectedIndex = index >= 0 ? index : 0;
    }

    private async Task TestMicrophoneAsync()
    {
        string device = _micCombo.SelectedItem?.ToString() ?? "";
        _micTest.Enabled = false;
        _micStatus.Text = Loc.T("Говорите что-нибудь 3 секунды…", "Say something for 3 seconds…");

        double level = await Task.Run(() => VideoRecorder.MeasureMicrophone(device, 3000));

        _micTest.Enabled = true;

        if (double.IsNaN(level))
        {
            _micStatus.Text = Loc.T("Микрофон недоступен", "Microphone unavailable");
            MessageBox.Show(this, Loc.T("Не удалось открыть микрофон. Проверьте, что он подключён и разрешён в Windows.", "Could not open the microphone. Check that it is connected and allowed in Windows."),
                Loc.T("Проверка микрофона", "Microphone test"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _micStatus.Text = Loc.T("Уровень: ", "Level: ") + level.ToString("0") + Loc.T(" дБ", " dB");
        bool ok = level > -45;
        MessageBox.Show(this,
            Loc.T("Уровень сигнала: ", "Signal level: ") + level.ToString("0") + Loc.T(" дБ.\n\n", " dB.\n\n") +
            (ok ? Loc.T("Микрофон слышит звук — запись должна работать.", "The microphone hears sound — recording should work.")
                : Loc.T("Сигнал очень тихий или отсутствует. Проверьте, включён ли микрофон и не на нуле ли его громкость в Windows.", "Signal is very quiet or absent. Check that the microphone is on and its volume in Windows is not zero.")),
            Loc.T("Проверка микрофона", "Microphone test"), MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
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
            MessageBox.Show(this, Loc.T("Одно из сочетаний клавиш записано неверно.\nПример: Control+Shift+1, Alt+A, F9.", "One of the hotkeys is invalid.\nExample: Control+Shift+1, Alt+A, F9."),
                Loc.T("Проверьте горячие клавиши", "Check hotkeys"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        for (int i = 0; i < allKeys.Length; i++)
        {
            for (int j = i + 1; j < allKeys.Length; j++)
            {
                if (!string.IsNullOrEmpty(allKeys[i]) && !string.IsNullOrEmpty(allKeys[j]) && HotkeyParser.Same(allKeys[i], allKeys[j]))
                {
                    MessageBox.Show(this, Loc.T("Одно и то же сочетание назначено двум действиям. Выберите разные.", "The same hotkey is assigned to two actions. Choose different ones."),
                        Loc.T("Проверьте горячие клавиши", "Check hotkeys"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
        }

        CaptureSettingsValues();

        try
        {
            Directory.CreateDirectory(Result.ScreenshotFolder);
            Directory.CreateDirectory(Result.VideoFolder);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, Loc.T("Не удалось создать папку:\n", "Could not create the folder:\n") + ex.Message, Loc.T("Проверьте пути", "Check the paths"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (!SettingsStore.IsPortable)
        {
            AutoStart.Apply(Result.AutoStart);
        }

        SettingsStore.Save(Result);
        DialogResult = DialogResult.OK;
        Close();
    }

    private void CaptureSettingsValues()
    {
        Result.ScreenshotFolder = _shotFolder.Value.Trim();
        Result.VideoFolder = _videoFolder.Value.Trim();
        Result.HotkeyRegion = _hotkeyRegion.Value.Trim();
        Result.HotkeyActiveWindow = _hotkeyActive.Value.Trim();
        Result.HotkeyFullScreen = _hotkeyFull.Value.Trim();
        Result.HotkeyVideo = _hotkeyVideo.Value.Trim();
        Result.CopyToClipboard = _copy.Checked;
        Result.ShowCursorOnScreenshot = _shotCursor.Checked;
        Result.ShowToolbar = _toolbar.Checked;
        Result.PlaySound = _sound.Checked;
        Result.ShowNotifications = _notifications.Checked;
        Result.AutoStart = !SettingsStore.IsPortable && _autoStart.Checked;
        Result.AskSaveLocation = _askLocation.Checked;
        Result.MouseChordShot = _mouseChord.Checked;
        Result.RecordSystemAudio = _systemSound.Checked;
        Result.RecordCursor = _cursor.Checked;
        Result.RecordMicrophone = _mic.Checked;
        Result.AudioCheckBeforeRecord = _audioCheck.Checked;
        Result.ShareTelegram = _shareTelegram.Checked;
        Result.ShareMax = _shareMax.Checked;
        Result.ShareVk = _shareVk.Checked;
        Result.ShareOnlyInstalled = _shareOnlyInstalled.Checked;
        Result.DarkTheme = _darkTheme.Checked;
        Result.VideoFps = (int)_fps.Value;
        Result.VideoMaxMinutes = (int)_maxMinutes.Value;
        Result.VideoQuality = _qualityCombo.SelectedIndex < 0 ? 1 : _qualityCombo.SelectedIndex;
        Result.Language = _languageCombo.SelectedIndex < 0 ? 0 : _languageCombo.SelectedIndex;
        Result.UiFontSize = ReadFontSize();

        if (_micCombo.SelectedItem != null)
        {
            Result.MicrophoneDevice = _micCombo.SelectedItem.ToString() ?? "";
        }
    }
}




