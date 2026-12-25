using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Windows.Forms;
using Skrinshoter.Core;
using Skrinshoter.Forms;

namespace Skrinshoter;

public sealed class TrayApp : ApplicationContext
{
private const int HotkeyRegion = 1;
    private const int HotkeyActive = 4;
    private const int HotkeyFull = 2;
    private const int HotkeyVideo = 3;

    private readonly NotifyIcon _tray;
    private readonly HotkeyWindow _hotkeys = new();
    private readonly System.Windows.Forms.Timer _recordTimer = new() { Interval = 500 };
    private readonly System.Windows.Forms.Timer _levelTimer = new() { Interval = 50 };

    private AppSettings _settings;
    private VideoRecorder? _recorder;
    private RecordingBar? _bar;
    private RecordingFrame? _frame;
    private HistoryForm? _history;
    private bool _busy;
    private readonly Control _dispatcher = new Control();
    private MouseChord? _mouseChord;
    private readonly string[] _startupArgs = Array.Empty<string>();

    public TrayApp(string[] args)
    {
        _settings = SettingsStore.Load();
        Storage.EnsureFolders(_settings);
        HistoryStore.Migrate(_settings);
        _dispatcher.CreateControl();
        UpdateMouseChord();

        _tray = new NotifyIcon
        {
            Icon = CreateAppIcon(),
            Text = "SnapNRec",
            Visible = true,
            ContextMenuStrip = BuildMenu()
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                TakeRegionShot();
            }
        };

        RegisterHotkeys();

        _recordTimer.Tick += (_, _) =>
        {
            if (_recorder == null)
            {
                return;
            }

            _bar?.UpdateTime(_recorder.Elapsed);
            if (_settings.VideoMaxMinutes > 0 && _recorder.Elapsed >= TimeSpan.FromMinutes(_settings.VideoMaxMinutes))
            {
                Notify("Запись остановлена", "Достигнут лимит времени записи: " + _settings.VideoMaxMinutes + " мин.");
                StopVideo();
                return;
            }

            if (!_recorder.IsRecording)
            {
                StopVideo();
            }
        };

        _levelTimer.Tick += (_, _) =>
        {
            if (_recorder != null)
            {
                _bar?.SetLevels(_recorder.SystemLevel, _recorder.MicrophoneLevel);
            }
        };

        Application.ApplicationExit += (_, _) => Cleanup();

        _startupArgs = args;
        if (args.Length > 0)
        {
            var startup = new System.Windows.Forms.Timer { Interval = 500 };
            startup.Tick += (_, _) =>
            {
                startup.Stop();
                startup.Dispose();
                foreach (string arg in _startupArgs)
                {
                    if (arg is "--history" or "-h" or "/history")
                    {
                        OpenHistory();
                    }
                    else if (arg is "--settings" or "-s" or "/settings")
                    {
                        OpenSettings();
                    }
                    else if (arg is "--shot" or "-sh" or "/shot")
                    {
                        TakeRegionShot();
                    }
                }
            };
            startup.Start();
        }
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip();
menu.Items.Add(new ToolStripMenuItem("Скриншот области   (" + DescribeHotkey(_settings.HotkeyRegion) + ")", null, (_, _) => TakeRegionShot())
        {
            Font = new Font(menu.Font, FontStyle.Bold)
        });
        menu.Items.Add(new ToolStripMenuItem("Скриншот активного окна   (" + DescribeHotkey(_settings.HotkeyActiveWindow) + ")", null, (_, _) => TakeActiveWindowShot()));
        menu.Items.Add(new ToolStripMenuItem("Скриншот всего экрана   (" + DescribeHotkey(_settings.HotkeyFullScreen) + ")", null, (_, _) => TakeFullShot()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Записать видео области   (" + DescribeHotkey(_settings.HotkeyVideo) + ")", null, (_, _) => StartVideo(false)));
        menu.Items.Add(new ToolStripMenuItem("Записать видео всего экрана", null, (_, _) => StartVideo(true)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("История", null, (_, _) => OpenHistory()));
        menu.Items.Add(new ToolStripMenuItem("Папка со скриншотами", null, (_, _) => Storage.RevealInExplorer(_settings.ScreenshotFolder)));
        menu.Items.Add(new ToolStripMenuItem("Папка с видео", null, (_, _) => Storage.RevealInExplorer(_settings.VideoFolder)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Настройки…", null, (_, _) => OpenSettings()));
        menu.Items.Add(new ToolStripMenuItem("Выход", null, (_, _) =>
        {
            Cleanup();
            ExitThread();
        }));

        return menu;
    }

    private void UpdateMouseChord()
    {
        if (_settings.MouseChordShot && _mouseChord == null)
        {
            _mouseChord = new MouseChord();
            _mouseChord.ChordPressed += () =>
            {
                try
                {
                    _dispatcher.BeginInvoke((Action)TakeRegionShot);
                }
                catch
                {
                }
            };
        }
        else if (!_settings.MouseChordShot && _mouseChord != null)
        {
            _mouseChord.Dispose();
            _mouseChord = null;
        }
    }

    private void RegisterHotkeys()
    {
        _hotkeys.UnregisterAll();

        bool failed = false;
        bool changed = false;

failed |= RegisterAction(HotkeyRegion, _settings.HotkeyRegion,
            new[] { "Alt+Shift+1", "Alt+Shift+A", "Control+Shift+F9" }, TakeRegionShot,
            value => { _settings.HotkeyRegion = value; changed = true; });

        failed |= RegisterAction(HotkeyActive, _settings.HotkeyActiveWindow,
            new[] { "Alt+Shift+4", "Alt+Shift+W", "Control+Shift+F12" }, TakeActiveWindowShot,
            value => { _settings.HotkeyActiveWindow = value; changed = true; });

        failed |= RegisterAction(HotkeyFull, _settings.HotkeyFullScreen,
            new[] { "Alt+Shift+2", "Alt+Shift+F", "Control+Shift+F10" }, TakeFullShot,
            value => { _settings.HotkeyFullScreen = value; changed = true; });

        failed |= RegisterAction(HotkeyVideo, _settings.HotkeyVideo,
            new[] { "Alt+Shift+3", "Alt+Shift+V", "Control+Shift+F11" }, () => StartVideo(false),
            value => { _settings.HotkeyVideo = value; changed = true; });

        if (changed)
        {
            SettingsStore.Save(_settings);
            _tray.ContextMenuStrip = BuildMenu();
Notify("Горячие клавиши", "Некоторые сочетания были заняты, я подобрал свободные: " +
                                      DescribeHotkey(_settings.HotkeyRegion) + ", " +
                                      DescribeHotkey(_settings.HotkeyActiveWindow) + ", " +
                                      DescribeHotkey(_settings.HotkeyFullScreen) + ", " +
                                      DescribeHotkey(_settings.HotkeyVideo));
        }

        if (failed)
        {
            Notify("Горячие клавиши", "Не удалось занять одно из сочетаний. Задайте другое в настройках.");
        }
    }

    private static string DescribeHotkey(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "выключено" : value;
    }

    private bool RegisterAction(int id, string preferred, string[] fallbacks, Action action, Action<string> assign)
    {
        if (string.IsNullOrWhiteSpace(preferred))
        {
            return false;
        }

        if (_hotkeys.Register(id, preferred, action))
        {
            return false;
        }

        foreach (string candidate in fallbacks)
        {
            if (candidate == preferred)
            {
                continue;
            }

            if (_hotkeys.Register(id, candidate, action))
            {
                assign(candidate);
                return false;
            }
        }

        return true;
    }
    private void TakeRegionShot()
    {
        RunScreenshotOverlay(false);
    }

private void TakeActiveWindowShot()
    {
        if (_busy)
        {
            return;
        }

        Rectangle area = ScreenCapture.GetForegroundWindowBounds();
        if (area.IsEmpty)
        {
            Notify("Скриншот активного окна", "Не удалось найти активное окно — снимаю весь экран.");
            TakeFullShot();
            return;
        }

        RunScreenshotOverlay(false, area);
    }

    private void TakeFullShot()
    {
        RunScreenshotOverlay(true);
    }

    private void RunScreenshotOverlay(bool fullScreen, Rectangle? preselectArea = null)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        Bitmap? screen = null;
        try
        {
            Rectangle bounds = ScreenCapture.VirtualBounds;
            screen = ScreenCapture.Capture(bounds, _settings.ShowCursorOnScreenshot);

            Rectangle? area = preselectArea;
            if (fullScreen)
            {
                area = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }

            if (area.HasValue)
            {
                Rectangle a = area.Value;
                a.Intersect(bounds);
                if (a.Width < 5 || a.Height < 5)
                {
                    a = bounds;
                }

                if (!_settings.ShowToolbar)
                {
                    using Bitmap crop = ScreenCapture.Crop(screen, bounds, a);
                    SaveAndNotify(crop);
                    return;
                }

                var localPreselect = new Rectangle(a.X - bounds.X, a.Y - bounds.Y, a.Width, a.Height);
                using var overlay = new CaptureOverlay(screen, bounds, CaptureMode.Screenshot, _settings, localPreselect);
                overlay.ShowDialog();
                FinishOverlay(overlay, screen, bounds);
            }
            else
            {
                using var overlay = new CaptureOverlay(screen, bounds, CaptureMode.Screenshot, _settings, null);
                overlay.ShowDialog();
                FinishOverlay(overlay, screen, bounds);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось сделать скриншот:\n" + ex.Message, "Ошибка",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            screen?.Dispose();
            _busy = false;
        }
    }

    private void FinishOverlay(CaptureOverlay overlay, Bitmap screen, Rectangle bounds)
    {
        if (overlay.Confirmed && _settings.PlaySound)
        {
            SystemSounds.Asterisk.Play();
        }

        if (!string.IsNullOrEmpty(overlay.SavedPath))
        {
            Notify("Скриншот сохранён", overlay.SavedPath!);
        }
        else if (overlay.CopiedOnly)
        {
            Notify("Скриншот скопирован", "Изображение в буфере обмена. Файл не сохранялся.");
        }
        else if (overlay.Confirmed && overlay.SelectedRegion.Width > 0)
        {
            using Bitmap crop = ScreenCapture.Crop(screen, bounds, overlay.SelectedRegion);
            SaveAndNotify(crop);
        }
    }

    private void SaveAndNotify(Bitmap bitmap)
    {
        try
        {
            string path;
            if (_settings.AskSaveLocation)
            {
                using var dialog = new SaveFileDialog
                {
                    Title = "Куда сохранить скриншот",
                    Filter = "PNG|*.png",
                    FileName = Path.GetFileName(Storage.BuildScreenshotPath(_settings)),
                    InitialDirectory = _settings.ScreenshotFolder
                };

                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                path = dialog.FileName;
                string? directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && directory != _settings.ScreenshotFolder)
                {
                    _settings.ScreenshotFolder = directory;
                    SettingsStore.Save(_settings);
                }

                bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                HistoryStore.Add(path);
            }
            else
            {
                path = Storage.SaveScreenshot(bitmap, _settings);
            }

            string text = path;
            if (_settings.CopyToClipboard && Storage.TryCopyToClipboard(bitmap))
            {
                text = path + "\nТакже скопировано в буфер обмена.";
            }

            Notify("Скриншот сохранён", text);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось сохранить скриншот:\n" + ex.Message, "Ошибка",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void StartVideo(bool fullScreen)
    {
        if (_recorder is { IsRecording: true })
        {
            StopVideo();
            return;
        }

        if (_busy)
        {
            return;
        }

        Rectangle area;
        if (fullScreen)
        {
            Rectangle virtualBounds = ScreenCapture.VirtualBounds;
            area = virtualBounds.X < 0 || virtualBounds.Y < 0
                ? (Screen.PrimaryScreen?.Bounds ?? virtualBounds)
                : virtualBounds;
        }
        else
        {
            _busy = true;
            try
            {
                Rectangle bounds = ScreenCapture.VirtualBounds;
                using Bitmap screen = ScreenCapture.Capture(bounds);
                using var overlay = new CaptureOverlay(screen, bounds, CaptureMode.Video, _settings);
                overlay.ShowDialog();
                if (!overlay.Confirmed)
                {
                    return;
                }

                area = overlay.SelectedRegion;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось выбрать область записи:\n" + ex.Message, "Ошибка",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            finally
            {
                _busy = false;
            }
        }

        string? requestedPath = null;
        if (_settings.AskSaveLocation)
        {
            using var dialog = new SaveFileDialog
            {
                Title = "Куда сохранить видео",
                Filter = "Видео MP4|*.mp4",
                FileName = Path.GetFileName(Storage.BuildVideoPath(_settings)),
                InitialDirectory = _settings.VideoFolder
            };

            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            requestedPath = dialog.FileName;
            string? directory = Path.GetDirectoryName(requestedPath);
            if (!string.IsNullOrEmpty(directory) && directory != _settings.VideoFolder)
            {
                _settings.VideoFolder = directory;
                SettingsStore.Save(_settings);
            }
        }

        if (_settings.AudioCheckBeforeRecord && (_settings.RecordSystemAudio || _settings.RecordMicrophone))
        {
            using var check = new AudioCheckForm(_settings);
            check.ShowDialog();
            if (!check.StartRequested)
            {
                return;
            }

            System.Threading.Thread.Sleep(100);
        }

        var recorder = new VideoRecorder();
        if (!recorder.Start(area, _settings, out string error, requestedPath))
        {
            MessageBox.Show(error, "Запись видео", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            recorder.Dispose();
            return;
        }

        _recorder = recorder;
        _frame = new RecordingFrame(area);
        _frame.Show();

        _bar = new RecordingBar();
        _bar.StopRequested += StopVideo;
        _bar.SetLevelStates(
            _settings.RecordSystemAudio,
            _settings.RecordMicrophone,
            !recorder.SystemAudioFailed,
            !recorder.MicrophoneFailed,
            false);
        _bar.Show();

        _recordTimer.Start();
        _levelTimer.Start();
        if (recorder.MicrophoneFailed || recorder.SystemAudioFailed)
        {
            string what = recorder.MicrophoneFailed ? "микрофон" : "звук компьютера";
            Notify("Часть звука не записывается", "Не удалось включить " + what + ". Запись идёт без этой дорожки.");
        }
        else
        {
            Notify("Запись началась", "Нажмите ту же горячую клавишу ещё раз или кнопку «Стоп», чтобы закончить.");
        }
    }

    private void StopVideo()
    {
        _recordTimer.Stop();
        _levelTimer.Stop();

        try
        {
            _bar?.Close();
            _bar?.Dispose();
        }
        catch
        {
        }

        _bar = null;

        try
        {
            _frame?.Close();
            _frame?.Dispose();
        }
        catch
        {
        }

        _frame = null;

        if (_recorder == null)
        {
            return;
        }

        _recorder.Stop();
        string path = _recorder.OutputPath;
        string error = _recorder.LastError;
        bool micSilent = _recorder.MicrophoneSilent;
        _recorder.Dispose();
        _recorder = null;

        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            var info = new FileInfo(path);
            Notify("Видео сохранено", path + "\nРазмер: " + (info.Length / 1024.0 / 1024.0).ToString("0.0") + " МБ");
            if (micSilent)
            {
                Notify("Микрофон записал тишину", "Проверьте, что микрофон включён и уровень его громкости в Windows не на нуле.");
            }
        }
        else
        {
            MessageBox.Show("Запись завершилась без файла.\n" + Trim(error), "Ошибка записи",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string Trim(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "Программа записи не сообщила подробностей.";
        }

        return text.Length > 900 ? text.Substring(text.Length - 900) : text;
    }

    private void OpenHistory()
    {
        if (_history is { IsDisposed: false })
        {
            _history.Reload();
            _history.Activate();
            if (_history.WindowState == FormWindowState.Minimized)
            {
                _history.WindowState = FormWindowState.Normal;
            }

            return;
        }

        _history = new HistoryForm(_settings);
        _history.FormClosed += (_, _) => _history = null;
        _history.Show();
        _history.TopMost = true;
        _history.TopMost = false;
        _history.Activate();
    }

    private void OpenSettings()
    {
        using var form = new SettingsForm(_settings);
        form.TopMost = true;
        form.Shown += (_, _) => form.Activate();
        if (form.ShowDialog() == DialogResult.OK)
        {
            _settings = form.Result;
            SettingsStore.Save(_settings);
            Storage.EnsureFolders(_settings);
            _tray.ContextMenuStrip = BuildMenu();
            RegisterHotkeys();
            UpdateMouseChord();
            Notify("Настройки сохранены", "Новые параметры уже действуют.");
        }
    }

    private void Notify(string title, string text)
    {
        try
        {
            _tray.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
        }
        catch
        {
        }
    }

    private static Icon CreateAppIcon()
    {
        using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var circle = new SolidBrush(Color.FromArgb(0, 120, 215)))
            {
                g.FillEllipse(circle, 0, 0, 31, 31);
            }

            using var pen = new Pen(Color.White, 2.6f) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(pen, 8, 9, 16, 14);
            using var dot = new SolidBrush(Color.FromArgb(255, 90, 90));
            g.FillEllipse(dot, 13, 13, 6, 6);
        }

        IntPtr handle = bitmap.GetHicon();
        try
        {
            using Icon temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    private void Cleanup()
    {
        _recordTimer.Stop();
        _levelTimer.Stop();
        try
        {
            if (_recorder is { IsRecording: true })
            {
                _recorder.Stop();
            }
        }
        catch
        {
        }

        _mouseChord?.Dispose();
        _mouseChord = null;
        _hotkeys.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
    }
}
















