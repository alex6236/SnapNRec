using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

public sealed class HistoryForm : Form
{
    private readonly AppSettings _settings;
    private readonly ListView _list = new();
    private readonly ImageList _thumbs = new();
    private readonly UiToolTip _tip = new();
    private int _tipIndex = -1;
    private readonly Label _empty = new();
    private readonly Button _tileButton;
    private readonly Button _listButton;
    private readonly FlowLayoutPanel _toolbar;
    private readonly List<Button> _buttons = new();

    private Color _windowBg = Color.FromArgb(32, 32, 32);
    private Color _toolbarBg = Color.FromArgb(44, 44, 44);
    private Color _textColor = Color.White;
    private Color _mutedColor = Color.FromArgb(150, 150, 150);
    private Color _buttonBg = Color.FromArgb(58, 58, 58);
    private Color _buttonBorder = Color.FromArgb(85, 85, 85);
    private Color _thumbBg = Color.FromArgb(48, 48, 48);
    private Color _placeholderColor = Color.FromArgb(200, 200, 200);

    public HistoryForm(AppSettings settings)
    {
        _settings = settings;
        Text = Loc.T("История снимков и записей", "Screenshots and recordings history");
        Icon = AppIcon.Window;
        StartPosition = FormStartPosition.CenterScreen;
        Rectangle work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        int maxW = Math.Max(560, work.Width - 40);
        int maxH = Math.Max(400, work.Height - 60);
        ClientSize = new Size(Math.Min(UiFonts.S(940), maxW), Math.Min(UiFonts.S(620), maxH));
        MinimumSize = new Size(UiFonts.S(560), UiFonts.S(400));
        BackColor = Color.FromArgb(32, 32, 32);
        ForeColor = Color.White;
        Font = UiFonts.Base();

        _toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = UiFonts.S(50),
            WrapContents = false,
            BackColor = Color.FromArgb(44, 44, 44),
            Padding = new Padding(UiFonts.S(10), UiFonts.S(9), 0, 0)
        };
        _toolbar.Controls.Add(MakeButton(Loc.T("Обновить", "Refresh"), (_, _) => Reload()));
        Button shareButton = MakeButton(Loc.T("Поделиться", "Share"), null);
        shareButton.Click += (_, _) => ShareSelected(shareButton);
        _toolbar.Controls.Add(shareButton);
        _toolbar.Controls.Add(MakeButton(Loc.T("Папка скриншотов", "Screenshots folder"), (_, _) => Storage.RevealInExplorer(_settings.ScreenshotFolder)));
        _toolbar.Controls.Add(MakeButton(Loc.T("Папка видео", "Videos folder"), (_, _) => Storage.RevealInExplorer(_settings.VideoFolder)));

        _tileButton = MakeButton(Loc.T("Плитка", "Tiles"), (_, _) => SetView(0));
        _listButton = MakeButton(Loc.T("Список", "List"), (_, _) => SetView(1));
        _tileButton.Margin = new Padding(UiFonts.S(16), 0, UiFonts.S(4), 0);
        _listButton.Margin = new Padding(0, 0, UiFonts.S(4), 0);
        _toolbar.Controls.Add(_tileButton);
        _toolbar.Controls.Add(_listButton);

        _thumbs.ImageSize = new Size(160, 100);
        _thumbs.ColorDepth = ColorDepth.Depth32Bit;

        _list.Dock = DockStyle.Fill;
        _list.BackColor = Color.FromArgb(32, 32, 32);
        _list.ForeColor = Color.White;
        _list.Font = UiFonts.Base();
        _list.BorderStyle = BorderStyle.None;
        _list.MultiSelect = false;
        _list.FullRowSelect = true;
        // Всплывающую подсказку показываем сами, чтобы её шрифт менялся вместе с интерфейсом.
        _list.ShowItemToolTips = false;
        _list.MouseMove += (_, e) => UpdateToolTip(e.Location);
        _list.MouseLeave += (_, _) => HideToolTip();
        _list.Columns.Add(Loc.T("Имя", "Name"), UiFonts.S(360));
        _list.Columns.Add(Loc.T("Дата", "Date"), UiFonts.S(150));
        _list.Columns.Add(Loc.T("Размер", "Size"), UiFonts.S(110));
        _list.DoubleClick += (_, _) => OpenSelected();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                OpenSelected();
            }
            else if (e.KeyCode == Keys.Delete)
            {
                DeleteSelected();
            }
        };
        _list.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                ListViewItem? item = _list.GetItemAt(e.X, e.Y);
                if (item != null)
                {
                    item.Selected = true;
                    ShowContextMenu(item, e.Location);
                }
            }
        };

        _empty.Text = Loc.T("Пока ничего не сохранено. Сделайте скриншот или запишите видео — файлы появятся здесь.", "Nothing saved yet. Take a screenshot or record a video — files will appear here.");
        _empty.Dock = DockStyle.Fill;
        _empty.TextAlign = ContentAlignment.MiddleCenter;
        _empty.ForeColor = Color.FromArgb(150, 150, 150);
        _empty.Visible = false;

        Controls.Add(_list);
        Controls.Add(_empty);
        Controls.Add(_toolbar);

        ApplyTheme();
        ApplyView(Math.Max(0, Math.Min(1, _settings.HistoryView)));
        Reload();
    }

    /// <summary>Применяет светлую или тёмную тему в зависимости от настройки.</summary>
    private void ApplyTheme()
    {
        bool light = !_settings.DarkTheme;
        _windowBg = light ? Color.FromArgb(245, 245, 245) : Color.FromArgb(32, 32, 32);
        _toolbarBg = light ? Color.FromArgb(230, 230, 230) : Color.FromArgb(44, 44, 44);
        _textColor = light ? Color.FromArgb(25, 25, 25) : Color.White;
        _mutedColor = light ? Color.FromArgb(105, 105, 105) : Color.FromArgb(150, 150, 150);
        _buttonBg = light ? Color.FromArgb(222, 222, 222) : Color.FromArgb(58, 58, 58);
        _buttonBorder = light ? Color.FromArgb(180, 180, 180) : Color.FromArgb(85, 85, 85);
        _thumbBg = light ? Color.FromArgb(220, 220, 220) : Color.FromArgb(48, 48, 48);
        _placeholderColor = light ? Color.FromArgb(100, 100, 100) : Color.FromArgb(200, 200, 200);

        BackColor = _windowBg;
        ForeColor = _textColor;
        _toolbar.BackColor = _toolbarBg;
        _list.BackColor = _windowBg;
        _list.ForeColor = _textColor;
        _empty.ForeColor = _mutedColor;

        foreach (Button button in _buttons)
        {
            button.BackColor = _buttonBg;
            button.ForeColor = _textColor;
            button.FlatAppearance.BorderColor = _buttonBorder;
        }

        ApplyView(Math.Max(0, Math.Min(1, _settings.HistoryView)));
    }

    private void SetView(int view)
    {
        if (_settings.HistoryView == view)
        {
            return;
        }

        _settings.HistoryView = view;
        ApplyView(view);
        SettingsStore.Save(_settings);
    }

    private void ApplyView(int view)
    {
        if (view == 1)
        {
            _list.LargeImageList = null;
            _list.View = View.Details;
        }
        else
        {
            _list.View = View.LargeIcon;
            _list.LargeImageList = _thumbs;
        }

        _tileButton.BackColor = view == 0 ? Color.FromArgb(10, 107, 208) : _buttonBg;
        _tileButton.ForeColor = view == 0 ? Color.White : _textColor;
        _listButton.BackColor = view == 1 ? Color.FromArgb(10, 107, 208) : _buttonBg;
        _listButton.ForeColor = view == 1 ? Color.White : _textColor;
    }

    private void UpdateToolTip(Point location)
    {
        ListViewItem? item = _list.GetItemAt(location.X, location.Y);
        if (item == null || string.IsNullOrEmpty(item.ToolTipText))
        {
            HideToolTip();
            return;
        }

        if (item.Index == _tipIndex)
        {
            return;
        }

        _tipIndex = item.Index;
        _tip.Show(item.ToolTipText, _list, new Point(location.X + UiFonts.S(14), location.Y + UiFonts.S(18)));
    }

    private void HideToolTip()
    {
        if (_tipIndex == -1)
        {
            return;
        }

        _tipIndex = -1;
        _tip.Hide(_list);
    }

    private Button MakeButton(string caption, EventHandler? onClick)
    {
        var button = new Button
        {
            Text = caption,
            AutoSize = true,
            Height = UiFonts.S(32),
            Font = UiFonts.Base(),
            Margin = new Padding(0, 0, UiFonts.S(8), 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = _buttonBg,
            ForeColor = _textColor
        };
        button.FlatAppearance.BorderColor = _buttonBorder;
        if (onClick != null)
        {
            button.Click += onClick;
        }

        _buttons.Add(button);
        return button;
    }

    public void Reload()
    {
        ApplyTheme();
        HideToolTip();
        Cursor = Cursors.WaitCursor;
        _list.BeginUpdate();
        _list.Items.Clear();
        _thumbs.Images.Clear();

        HistoryStore.Migrate(_settings);

        var files = new List<FileInfo>();
        try
        {
            foreach (HistoryEntry entry in HistoryStore.List())
            {
                try
                {
                    var info = new FileInfo(entry.Path);
                    if (info.Exists)
                    {
                        files.Add(info);
                    }
                }
                catch
                {
                }
            }
        }
        catch
        {
        }

        foreach (FileInfo file in files.Take(300))
        {
            Image thumb = BuildThumbnail(file);
            _thumbs.Images.Add(thumb);
            var item = new ListViewItem(file.Name)
            {
                ImageIndex = _thumbs.Images.Count - 1,
                Tag = file.FullName,
                ToolTipText = file.FullName + "\n" + file.LastWriteTime.ToString("dd.MM.yyyy HH:mm") + "\n" +
                              (file.Length / 1024.0 / 1024.0).ToString("0.0") + Loc.T(" МБ", " MB")
            };
            item.SubItems.Add(file.LastWriteTime.ToString("dd.MM.yyyy HH:mm"));
            item.SubItems.Add((file.Length / 1024.0 / 1024.0).ToString("0.0") + Loc.T(" МБ", " MB"));
            _list.Items.Add(item);
        }

        _list.EndUpdate();
        _empty.Visible = _list.Items.Count == 0;
        if (_empty.Visible)
        {
            _empty.BringToFront();
        }

        Cursor = Cursors.Default;
    }

    private Image BuildThumbnail(FileInfo file)
    {
        var canvas = new Bitmap(160, 100);
        using (Graphics g = Graphics.FromImage(canvas))
        {
            g.Clear(_thumbBg);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            string ext = file.Extension.ToLowerInvariant();
            if (ext is ".png" or ".jpg" or ".jpeg")
            {
                try
                {
                    using var source = Image.FromFile(file.FullName);
                    DrawFitted(g, source);
                    return canvas;
                }
                catch
                {
                }
            }
            else if (ext is ".mp4" or ".mov" or ".avi" or ".mkv" or ".webm")
            {
                try
                {
                    using Bitmap? frame = VideoThumbnails.TryGetFrame(file.FullName, 156, 96);
                    if (frame != null)
                    {
                        DrawFitted(g, frame);
                        return canvas;
                    }
                }
                catch
                {
                }
            }

            Color labelColor = _placeholderColor;
            Color triangleColor = _settings.DarkTheme ? Color.FromArgb(210, 210, 210) : Color.FromArgb(150, 150, 150);
            using (var brush = new SolidBrush(triangleColor))
            {
                Point[] triangle =
                {
                    new(64, 30), new(64, 74), new(102, 52)
                };
                g.FillPolygon(brush, triangle);
            }

            using var font = UiFonts.Font(10f, FontStyle.Bold);
            TextRenderer.DrawText(g, ext.TrimStart('.').ToUpperInvariant(), font, new Point(8, 78), labelColor);
        }

        return canvas;
    }

    private static void DrawFitted(Graphics g, Image image)
    {
        float scale = Math.Min(156f / image.Width, 96f / image.Height);
        int w = Math.Max(1, (int)(image.Width * scale));
        int h = Math.Max(1, (int)(image.Height * scale));
        g.DrawImage(image, new Rectangle((160 - w) / 2, (100 - h) / 2, w, h));
    }

    private string? SelectedPath()
    {
        return _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as string : null;
    }

    private void OpenSelected()
    {
        string? path = SelectedPath();
        if (path == null)
        {
            return;
        }

        if (!File.Exists(path))
        {
            HistoryStore.Remove(path);
            Reload();
            MessageBox.Show(this, Loc.T("Файла больше нет — он убран из истории.", "The file no longer exists — removed from history."),
                Loc.T("Файл не найден", "File not found"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Loc.T("Не удалось открыть файл", "Could not open the file"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        PruneMissing();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _tip.Dispose();
        base.OnFormClosed(e);
    }

    /// <summary>Убирает из списка и из истории записи об уже удалённых файлах.</summary>
    private void PruneMissing()
    {
        bool changed = false;
        _list.BeginUpdate();
        for (int i = _list.Items.Count - 1; i >= 0; i--)
        {
            if (_list.Items[i].Tag is string path && !File.Exists(path))
            {
                _list.Items.RemoveAt(i);
                HistoryStore.Remove(path);
                changed = true;
            }
        }

        _list.EndUpdate();

        if (changed)
        {
            _empty.Visible = _list.Items.Count == 0;
            if (_empty.Visible)
            {
                _empty.BringToFront();
            }
        }
    }

    private void ShowContextMenu(ListViewItem item, Point location)
    {
        var menu = new ContextMenuStrip { Font = UiFonts.Base() };
        menu.Items.Add(Loc.T("Открыть", "Open"), null, (_, _) => OpenSelected());
        if (item.Tag is string path && Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg")
        {
            menu.Items.Add(Loc.T("Копировать изображение", "Copy image"), null, (_, _) => CopyImage(path));
        }

        if (item.Tag is string sharePath && File.Exists(sharePath))
        {
            menu.Items.Add(ShareService.CreateMenuItem(_settings, sharePath, this));
        }

        menu.Items.Add(Loc.T("Показать в папке", "Show in folder"), null, (_, _) =>
        {
            if (item.Tag is string p)
            {
                Storage.RevealInExplorer(p);
            }
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Loc.T("Удалить", "Delete"), null, (_, _) => DeleteSelected());
        menu.Show(_list, location);
    }

    private void ShareSelected(Control anchor)
    {
        string? path = SelectedPath();
        if (path == null || !File.Exists(path))
        {
            return;
        }

        // Меню не освобождаем в событии Closed: у WinForms это приводит к
        // ObjectDisposedException в ToolStripManager при следующем клике мышью.
        ContextMenuStrip menu = ShareService.CreateMenu(_settings, path, this);
        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private void CopyImage(string path)
    {
        try
        {
            using Image image = Image.FromFile(path);
            using var bitmap = new Bitmap(image);
            Clipboard.SetImage(bitmap);
            MessageBox.Show(this, Loc.T("Изображение скопировано в буфер обмена.", "Image copied to the clipboard."), Loc.T("Готово", "Done"),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Loc.T("Не удалось скопировать", "Could not copy"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void DeleteSelected()
    {
        string? path = SelectedPath();
        if (path == null)
        {
            return;
        }

        DialogResult confirm = MessageBox.Show(this, Loc.T("Удалить файл?\n", "Delete file?\n") + Path.GetFileName(path), Loc.T("Удаление", "Deletion"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
        {
            return;
        }

        try
        {
            File.Delete(path);
            HistoryStore.Remove(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Loc.T("Не удалось удалить файл", "Could not delete the file"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Reload();
    }
}

