using System;
using System.Drawing;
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
    private string? _lastSavedPath;

    public TrayApp(string[] args)
    {
        _settings = SettingsStore.Load();
        UiFonts.Configure(_settings.UiFontSize);
        if (!SettingsStore.IsPortable)
        {
            // Обновляем запись автозапуска при каждом старте: в ней хранится полный путь к exe,
            // и после переименования (Skrinshoter.exe → SnapNRec.exe) старый путь мог бы устареть.
            AutoStart.Apply(_settings.AutoStart);
        }

        Storage.EnsureFolders(_settings);
        HistoryStore.Migrate(_settings);
        _dispatcher.CreateControl();
        UpdateMouseChord();

        _tray = new NotifyIcon
        {
            Icon = AppIcon.Tray,
            Text = "SnapNRec " + AppVersion,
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
                Notify(Loc.T("Запись остановлена", "Recording stopped"), Loc.T("Достигнут лимит времени записи: ", "Recording time limit reached: ") + _settings.VideoMaxMinutes + Loc.T(" мин.", " min."));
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
        var menu = new ContextMenuStrip { Font = UiFonts.Base() };
menu.Items.Add(new ToolStripMenuItem(Loc.T("Скриншот области   (", "Screenshot of area   (") + DescribeHotkey(_settings.HotkeyRegion) + ")", null, (_, _) => TakeRegionShot())
        {
            Font = new Font(menu.Font, FontStyle.Bold)
        });
        menu.Items.Add(new ToolStripMenuItem(Loc.T("Скриншот активного окна   (", "Screenshot of active window   (") + DescribeHotkey(_settings.HotkeyActiveWindow) + ")", null, (_, _) => TakeActiveWindowShot()));
        menu.Items.Add(new ToolStripMenuItem(Loc.T("Скриншот всего экрана   (", "Screenshot of full screen   (") + DescribeHotkey(_settings.HotkeyFullScreen) + ")", null, (_, _) => TakeFullShot()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(Loc.T("Записать видео области   (", "Record area video   (") + DescribeHotkey(_settings.HotkeyVideo) + ")", null, (_, _) => StartVideo(false)));
        menu.Items.Add(new ToolStripMenuItem(Loc.T("Записать видео всего экрана", "Record full screen video"), null, (_, _) => StartVideo(true)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(Loc.T("История", "History"), null, (_, _) => OpenHistory()));
        menu.Items.Add(_lastSavedPath != null && File.Exists(_lastSavedPath)
            ? ShareService.CreateMenuItem(_settings, _lastSavedPath)
            : new ToolStripMenuItem(Loc.T("Поделиться", "Share")) { Enabled = false });
        menu.Items.Add(new ToolStripMenuItem(Loc.T("Папка со скриншотами", "Screenshots folder"), null, (_, _) => Storage.RevealInExplorer(_settings.ScreenshotFolder)));
        menu.Items.Add(new ToolStripMenuItem(Loc.T("Папка с видео", "Videos folder"), null, (_, _) => Storage.RevealInExplorer(_settings.VideoFolder)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(Loc.T("Настройки…", "Settings…"), null, (_, _) => OpenSettings()));
        menu.Items.Add(new ToolStripMenuItem(Loc.T("О программе SnapNRec ", "About SnapNRec ") + AppVersion + "…", null, (_, _) => ShowAbout()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem(Loc.T("Выход", "Exit"), null, (_, _) =>
        {
            Cleanup();
            ExitThread();
        }));

        return menu;
    }

    private static string AppVersion
    {
        get
        {
            Version? v = typeof(TrayApp).Assembly.GetName().Version;
            return v != null && v.Build >= 0 ? $"{v.Major}.{v.Minor}.{v.Build}" : "";
        }
    }

    private void ShowAbout()
    {
        string mode = SettingsStore.IsPortable
            ? Loc.T("Режим: портативный (данные в папке Data рядом с программой)", "Mode: portable (data in the Data folder next to the app)")
            : Loc.T("Режим: обычный (данные в %APPDATA%\\SnapNRec)", "Mode: standard (data in %APPDATA%\\SnapNRec)");
        string text =
            Loc.T("SnapNRec — скриншоты с разметкой, офлайн-распознавание текста (OCR), запись экрана со звуком.",
                "SnapNRec — screenshots with annotations, offline OCR and screen recording with audio.") + "\n\n" +
            Loc.T("Версия: ", "Version: ") + AppVersion + "\n" +
            Loc.T("Лицензия: MIT (открытый код)", "License: MIT (open source)") + "\n" +
            Loc.T("Автор: Alex (alex6236)", "Author: Alex (alex6236)") + "\n" +
            Loc.T("Сайт: ", "Website: ") + "https://github.com/alex6236/SnapNRec" + "\n" +
            Loc.T("Платформа: Windows 10/11, .NET Framework 4.8", "Platform: Windows 10/11, .NET Framework 4.8") + "\n" +
            mode;
        MessageBox.Show(text, Loc.T("О программе SnapNRec", "About SnapNRec"), MessageBoxButtons.OK, MessageBoxIcon.Information);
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
Notify(Loc.T("Горячие клавиши", "Hotkeys"), Loc.T("Некоторые сочетания были заняты, я подобрал свободные: ", "Some hotkeys were taken, so free ones were picked: ") +
                                      DescribeHotkey(_settings.HotkeyRegion) + ", " +
                                      DescribeHotkey(_settings.HotkeyActiveWindow) + ", " +
                                      DescribeHotkey(_settings.HotkeyFullScreen) + ", " +
                                      DescribeHotkey(_settings.HotkeyVideo));
        }

        if (failed)
        {
            Notify(Loc.T("Горячие клавиши", "Hotkeys"), Loc.T("Не удалось занять одно из сочетаний. Задайте другое в настройках.", "Could not register a hotkey. Please choose another in settings."));
        }
    }

    private static string DescribeHotkey(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? Loc.T("выключено", "off") : value;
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
            Notify(Loc.T("Скриншот активного окна", "Screenshot of active window"), Loc.T("Не удалось найти активное окно — снимаю весь экран.", "Could not find the active window — capturing the full screen."));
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
        using ScreenCapture.CursorSnapshot? cursor = _settings.ShowCursorOnScreenshot ? ScreenCapture.CaptureCursor() : null;
        try
        {
            Rectangle bounds = ScreenCapture.VirtualBounds;
            screen = ScreenCapture.Capture(bounds);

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
                    DrawCursorOn(crop, a.Location, cursor);
                    SaveAndNotify(crop);
                    return;
                }

                var localPreselect = new Rectangle(a.X - bounds.X, a.Y - bounds.Y, a.Width, a.Height);
                using var overlay = new CaptureOverlay(screen, bounds, CaptureMode.Screenshot, _settings, localPreselect, cursor);
                overlay.ShowDialog();
                FinishOverlay(overlay, screen, bounds, cursor);
            }
            else
            {
                using var overlay = new CaptureOverlay(screen, bounds, CaptureMode.Screenshot, _settings, null, cursor);
                overlay.ShowDialog();
                FinishOverlay(overlay, screen, bounds, cursor);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.T("Не удалось сделать скриншот:\n", "Could not take a screenshot:\n") + ex.Message, Loc.T("Ошибка", "Error"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            screen?.Dispose();
            _busy = false;
        }
    }

    private static void DrawCursorOn(Bitmap bitmap, Point origin, ScreenCapture.CursorSnapshot? cursor)
    {
        if (cursor == null)
        {
            return;
        }

        using Graphics g = Graphics.FromImage(bitmap);
        cursor.Draw(g, origin);
    }

    private void FinishOverlay(CaptureOverlay overlay, Bitmap screen, Rectangle bounds, ScreenCapture.CursorSnapshot? cursor)
    {
        if (overlay.Confirmed && _settings.PlaySound)
        {
            SystemSounds.Asterisk.Play();
        }

        if (!string.IsNullOrEmpty(overlay.SavedPath))
        {
            _lastSavedPath = overlay.SavedPath;
            RebuildMenu();
            Notify(Loc.T("Скриншот сохранён", "Screenshot saved"), overlay.SavedPath!);
        }
        else if (overlay.CopiedOnly)
        {
            Notify(Loc.T("Скриншот скопирован", "Screenshot copied"), Loc.T("Изображение в буфере обмена. Файл не сохранялся.", "Image is in the clipboard. The file was not saved."));
        }
        else if (overlay.Confirmed && overlay.SelectedRegion.Width > 0)
        {
            using Bitmap crop = ScreenCapture.Crop(screen, bounds, overlay.SelectedRegion);
            DrawCursorOn(crop, overlay.SelectedRegion.Location, cursor);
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
                    Title = Loc.T(Loc.T("Куда сохранить скриншот", "Where to save the screenshot"), "Where to save the screenshot"),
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

            _lastSavedPath = path;
            RebuildMenu();

            string text = path;
            if (_settings.CopyToClipboard && Storage.TryCopyToClipboard(bitmap))
            {
                text = path + Loc.T("\nТакже скопировано в буфер обмена.", "\nAlso copied to the clipboard.");
            }

            Notify(Loc.T("Скриншот сохранён", "Screenshot saved"), text);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.T("Не удалось сохранить скриншот:\n", "Could not save the screenshot:\n") + ex.Message, Loc.T("Ошибка", "Error"),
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
                MessageBox.Show(Loc.T("Не удалось выбрать область записи:\n", "Could not select the recording area:\n") + ex.Message, Loc.T("Ошибка", "Error"),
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
                Title = Loc.T("Куда сохранить видео", "Where to save the video"),
                Filter = Loc.T("Видео MP4|*.mp4", "MP4 video|*.mp4"),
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
            // Показываем рамку вокруг выбранной области ещё до проверки звука,
            // чтобы было видно, какая область будет записана.
            ShowRecordingFrame(area);
            using var check = new AudioCheckForm(_settings);
            check.ShowDialog();
            if (!check.StartRequested)
            {
                CloseRecordingFrame();
                return;
            }

            System.Threading.Thread.Sleep(100);
        }

        var recorder = new VideoRecorder();
        if (!recorder.Start(area, _settings, out string error, requestedPath))
        {
            CloseRecordingFrame();
            MessageBox.Show(error, Loc.T("Запись видео", "Video recording"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            recorder.Dispose();
            return;
        }

        _recorder = recorder;
        ShowRecordingFrame(area);

        _bar = new RecordingBar(!_settings.DarkTheme);
        _bar.StopRequested += StopVideo;
        _bar.CancelRequested += CancelVideo;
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
            string what = recorder.MicrophoneFailed ? Loc.T("микрофон", "microphone") : Loc.T("звук компьютера", "system sound");
            Notify(Loc.T("Часть звука не записывается", "Some audio is not being recorded"), Loc.T("Не удалось включить ", "Could not enable ") + what + Loc.T(". Запись идёт без этой дорожки.", ". Recording continues without this track."));
        }
        else
        {
            Notify(Loc.T("Запись началась", "Recording started"), Loc.T("Нажмите ту же горячую клавишу ещё раз или кнопку «Стоп», чтобы закончить.", "Press the same hotkey again or click Stop to finish."));
        }
    }

    /// <summary>Показывает рамку вокруг области записи (один раз за запись).</summary>
    private void ShowRecordingFrame(Rectangle area)
    {
        if (_frame is { IsDisposed: false })
        {
            return;
        }

        _frame = new RecordingFrame(area);
        _frame.Show();
    }

    private void CloseRecordingFrame()
    {
        try
        {
            _frame?.Close();
            _frame?.Dispose();
        }
        catch
        {
        }

        _frame = null;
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

        CloseRecordingFrame();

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
            _lastSavedPath = path;
            RebuildMenu();
            var info = new FileInfo(path);
            Notify(Loc.T("Видео сохранено", "Video saved"), path + Loc.T("\nРазмер: ", "\nSize: ") + (info.Length / 1024.0 / 1024.0).ToString("0.0") + Loc.T(" МБ", " MB"));
            if (micSilent)
            {
                Notify(Loc.T("Микрофон записал тишину", "Microphone recorded silence"), Loc.T("Проверьте, что микрофон включён и уровень его громкости в Windows не на нуле.", "Make sure the microphone is on and its volume in Windows is not zero."));
            }
        }
        else
        {
            MessageBox.Show(Loc.T("Запись завершилась без файла.\n", "Recording finished without a file.\n") + Trim(error), Loc.T("Ошибка записи", "Recording error"),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void CancelVideo()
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
        CloseRecordingFrame();

        if (_recorder == null)
        {
            return;
        }

        _recorder.Cancel();
        _recorder.Dispose();
        _recorder = null;
    }

    private static string Trim(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Loc.T("Программа записи не сообщила подробностей.", "The recorder did not provide details.");
        }

        return text.Length > 900 ? text.Substring(text.Length - 900) : text;
    }

    private void RebuildMenu()
    {
        ContextMenuStrip? old = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = null;
        old?.Dispose();
        _tray.ContextMenuStrip = BuildMenu();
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
        AppSettings working = _settings;
        int startPage = 0;
        bool focusFont = false;

        while (true)
        {
            using var form = new SettingsForm(working, startPage, focusFont);
            form.TopMost = true;
            form.Shown += (_, _) => form.Activate();
            DialogResult dialogResult = form.ShowDialog();

            if (form.PreviewRequested)
            {
                // Живой предпросмотр размера шрифта: пересоздаём окно настроек
                // с тем же набором изменений, но уже в новом размере.
                working = form.Result;
                UiFonts.Configure(working.UiFontSize);
                startPage = form.CurrentPage;
                focusFont = true;
                continue;
            }

            if (dialogResult == DialogResult.OK)
            {
                _settings = form.Result;
                SettingsStore.Save(_settings);
                Storage.EnsureFolders(_settings);
                Loc.Apply(_settings.Language);
                UiFonts.Configure(_settings.UiFontSize);
                _tray.ContextMenuStrip?.Dispose();
                _tray.ContextMenuStrip = BuildMenu();
                RegisterHotkeys();
                UpdateMouseChord();
                if (_history is { IsDisposed: false })
                {
                    // Размер шрифта применяется при создании окна, поэтому окно истории
                    // пересоздаём — иначе в нём остался бы старый размер.
                    _history.Close();
                    _history = null;
                    OpenHistory();
                }

                Notify(Loc.T("Настройки сохранены", "Settings saved"), Loc.T("Новые параметры уже действуют.", "The new settings are now in effect."));
            }
            else
            {
                // Отмена после предпросмотра — возвращаем прежний размер шрифта.
                UiFonts.Configure(_settings.UiFontSize);
            }

            break;
        }
    }

    private void Notify(string title, string text)
    {
        if (!_settings.ShowNotifications)
        {
            return;
        }

        try
        {
            _tray.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
        }
        catch
        {
        }
    }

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
















