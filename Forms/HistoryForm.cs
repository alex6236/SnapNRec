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
    private readonly Label _empty = new();

    public HistoryForm(AppSettings settings)
    {
        _settings = settings;
        Text = Loc.T("История снимков и записей", "Screenshots and recordings history");
        Icon = AppIcon.Window;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(940, 620);
        MinimumSize = new Size(560, 400);
        BackColor = Color.FromArgb(32, 32, 32);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9f);

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 50,
            WrapContents = false,
            BackColor = Color.FromArgb(44, 44, 44),
            Padding = new Padding(10, 9, 0, 0)
        };
        toolbar.Controls.Add(MakeButton(Loc.T("Обновить", "Refresh"), (_, _) => Reload()));
        toolbar.Controls.Add(MakeButton(Loc.T("Папка скриншотов", "Screenshots folder"), (_, _) => Storage.RevealInExplorer(_settings.ScreenshotFolder)));
        toolbar.Controls.Add(MakeButton(Loc.T("Папка видео", "Videos folder"), (_, _) => Storage.RevealInExplorer(_settings.VideoFolder)));

        _thumbs.ImageSize = new Size(160, 100);
        _thumbs.ColorDepth = ColorDepth.Depth32Bit;

        _list.Dock = DockStyle.Fill;
        _list.View = View.LargeIcon;
        _list.LargeImageList = _thumbs;
        _list.BackColor = Color.FromArgb(32, 32, 32);
        _list.ForeColor = Color.White;
        _list.BorderStyle = BorderStyle.None;
        _list.MultiSelect = false;
        _list.ShowItemToolTips = true;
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
        Controls.Add(toolbar);

        Reload();
    }

    private Button MakeButton(string caption, EventHandler onClick)
    {
        var button = new Button
        {
            Text = caption,
            AutoSize = true,
            Height = 32,
            Margin = new Padding(0, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(58, 58, 58),
            ForeColor = Color.White
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 85);
        button.Click += onClick;
        return button;
    }

    public void Reload()
    {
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
            g.Clear(Color.FromArgb(48, 48, 48));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            string ext = file.Extension.ToLowerInvariant();
            if (ext is ".png" or ".jpg" or ".jpeg")
            {
                try
                {
                    using var source = Image.FromFile(file.FullName);
                    float scale = Math.Min(156f / source.Width, 96f / source.Height);
                    int w = Math.Max(1, (int)(source.Width * scale));
                    int h = Math.Max(1, (int)(source.Height * scale));
                    g.DrawImage(source, new Rectangle((160 - w) / 2, (100 - h) / 2, w, h));
                    return canvas;
                }
                catch
                {
                }
            }

            using (var brush = new SolidBrush(Color.FromArgb(120, 210, 210, 210)))
            {
                Point[] triangle =
                {
                    new(64, 30), new(64, 74), new(102, 52)
                };
                g.FillPolygon(brush, triangle);
            }

            using var font = new Font("Segoe UI", 10f, FontStyle.Bold);
            TextRenderer.DrawText(g, ext.TrimStart('.').ToUpperInvariant(), font, new Point(8, 78), Color.FromArgb(200, 200, 200));
        }

        return canvas;
    }

    private string? SelectedPath()
    {
        return _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as string : null;
    }

    private void OpenSelected()
    {
        string? path = SelectedPath();
        if (path != null && File.Exists(path))
        {
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Loc.T("Не удалось открыть файл", "Could not open the file"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private void ShowContextMenu(ListViewItem item, Point location)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(Loc.T("Открыть", "Open"), null, (_, _) => OpenSelected());
        if (item.Tag is string path && Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg")
        {
            menu.Items.Add(Loc.T("Копировать изображение", "Copy image"), null, (_, _) => CopyImage(path));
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

