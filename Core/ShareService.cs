using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Skrinshoter.Core;

/// <summary>Куда можно отправить снимок или видео.</summary>
public enum ShareNetwork
{
    Telegram,
    Max,
    Vk
}

/// <summary>Одна соцсеть в меню «Поделиться»: что нашли на компьютере и какой сайт открыть, если приложения нет.</summary>
public sealed class ShareTarget
{
    public ShareNetwork Network { get; set; }
    public string Name { get; set; } = "";
    public string WebUrl { get; set; } = "";
    public string? AppPath { get; set; }
    public bool Installed => !string.IsNullOrEmpty(AppPath);

    public string Title => Installed ? Name : Name + Loc.T(" (через сайт)", " (via website)");
}

/// <summary>
/// Кнопка «Поделиться»: кладёт файл в буфер обмена и открывает выбранную сеть.
/// Сама ничего не отправляет — пользователь вставляет файл в чат (Ctrl+V) и жмёт «Отправить».
/// </summary>
public static class ShareService
{
    public static ShareTarget Detect(ShareNetwork network)
    {
        switch (network)
        {
            case ShareNetwork.Telegram:
                return new ShareTarget
                {
                    Network = network,
                    Name = "Telegram",
                    WebUrl = "https://web.telegram.org/",
                    AppPath = FindTelegram()
                };
            case ShareNetwork.Max:
                return new ShareTarget
                {
                    Network = network,
                    Name = "MAX",
                    WebUrl = "https://max.ru/",
                    AppPath = FindMax()
                };
            default:
                return new ShareTarget
                {
                    Network = network,
                    Name = Loc.T("ВКонтакте", "VKontakte"),
                    WebUrl = "https://vk.com/im",
                    AppPath = FindVk()
                };
        }
    }

    /// <summary>Сети, которые сейчас показывать в меню, с учётом настроек.</summary>
    public static List<ShareTarget> GetTargets(AppSettings settings)
    {
        var all = new List<ShareTarget>();
        if (settings.ShareTelegram)
        {
            all.Add(Detect(ShareNetwork.Telegram));
        }

        if (settings.ShareMax)
        {
            all.Add(Detect(ShareNetwork.Max));
        }

        if (settings.ShareVk)
        {
            all.Add(Detect(ShareNetwork.Vk));
        }

        if (settings.ShareOnlyInstalled)
        {
            List<ShareTarget> installed = all.FindAll(t => t.Installed);
            if (installed.Count > 0)
            {
                return installed;
            }
        }

        return all;
    }

    /// <summary>Подпись для подсказки в настройках: какие приложения нашлись на этом компьютере.</summary>
    public static string DescribeInstalled()
    {
        var found = new List<string>();
        foreach (ShareTarget target in new[]
                 {
                     Detect(ShareNetwork.Telegram),
                     Detect(ShareNetwork.Max),
                     Detect(ShareNetwork.Vk)
                 })
        {
            if (target.Installed)
            {
                found.Add(target.Name);
            }
        }

        return found.Count > 0 ? string.Join(", ", found) : Loc.T("ничего не найдено", "none found");
    }

    /// <summary>
    /// Кладёт файл в буфер обмена (фото — картинкой, видео и остальное — файлом) и открывает сеть.
    /// Вызывать из потока интерфейса: буфер обмена доступен только ему.
    /// </summary>
    public static bool TryShare(string path, ShareNetwork network, out string error)
    {
        error = "";
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            error = Loc.T("Файл не найден: ", "File not found: ") + path;
            return false;
        }

        if (!TryCopyToClipboard(path, out error))
        {
            return false;
        }

        ShareTarget target = Detect(network);
        try
        {
            string start = target.Installed && target.AppPath != null ? target.AppPath : target.WebUrl;
            Process.Start(new ProcessStartInfo(start) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            error = Loc.T("Не удалось открыть ", "Could not open ") + target.Name + ": " + ex.Message;
            return false;
        }
    }

    private static bool TryCopyToClipboard(string path, out string error)
    {
        error = "";
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif")
            {
                using Image source = Image.FromFile(path);
                using var copy = new Bitmap(source);
                Clipboard.SetImage(copy);
            }
            else
            {
                var files = new StringCollection();
                files.Add(path);
                Clipboard.SetFileDropList(files);
            }

            return true;
        }
        catch (Exception ex)
        {
            error = Loc.T("Не удалось положить файл в буфер обмена: ", "Could not put the file into the clipboard: ") + ex.Message;
            return false;
        }
    }

    /// <summary>Пункт «Поделиться» с подменю сетей — для контекстных меню истории и трея.</summary>
    public static ToolStripMenuItem CreateMenuItem(AppSettings settings, string path, IWin32Window? owner = null)
    {
        var root = new ToolStripMenuItem(Loc.T("Поделиться", "Share"));
        root.DropDown.Font = UiFonts.Base();
        FillItems(root.DropDownItems, settings, path, owner);
        return root;
    }

    /// <summary>Готовое меню из сетей — например, для кнопки на панели.</summary>
    public static ContextMenuStrip CreateMenu(AppSettings settings, string path, IWin32Window? owner = null)
    {
        var menu = new ContextMenuStrip { Font = UiFonts.Base() };
        FillItems(menu.Items, settings, path, owner);
        return menu;
    }

    private static void FillItems(ToolStripItemCollection items, AppSettings settings, string path, IWin32Window? owner)
    {
        List<ShareTarget> targets = GetTargets(settings);
        if (targets.Count == 0)
        {
            items.Add(new ToolStripMenuItem(Loc.T("Сети не выбраны", "No networks selected")) { Enabled = false });
            return;
        }

        foreach (ShareTarget target in targets)
        {
            ShareNetwork network = target.Network;
            items.Add(target.Title, null, (_, _) =>
            {
                if (TryShare(path, network, out string error))
                {
                    return;
                }

                if (owner != null)
                {
                    MessageBox.Show(owner, error, Loc.T("Поделиться", "Share"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    MessageBox.Show(error, Loc.T("Поделиться", "Share"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            });
        }
    }

    // ---------- поиск установленных приложений ----------

    private static string? FindTelegram()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return FindByProtocol("tg")
               ?? ExistingPath(Path.Combine(appData, "Telegram Desktop", "Telegram.exe"))
               ?? FindByUninstall(name => name.ToLowerInvariant().Contains("telegram"));
    }

    private static string? FindMax()
    {
        string? byProtocol = FindByProtocol("max");
        if (byProtocol != null)
        {
            return byProtocol;
        }

        string? byUninstall = FindByUninstall(name =>
        {
            string lower = name.ToLowerInvariant();
            if (lower.Contains("3ds") || lower.Contains("maxon") || lower.Contains("maxthon") ||
                lower.Contains("autodesk") || lower.Contains("cinema"))
            {
                return false;
            }

            return lower == "max" || lower.StartsWith("max ") || lower.StartsWith("max-") ||
                   lower.StartsWith("max мессенджер") || lower.StartsWith("max messenger") ||
                   lower.Contains("мессенджер max") || lower.Contains("messenger max");
        });
        if (byUninstall != null)
        {
            return byUninstall;
        }

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return ExistingPath(
            Path.Combine(local, "Programs", "MAX", "MAX.exe"),
            Path.Combine(local, "MAX", "MAX.exe"),
            Path.Combine(appData, "MAX", "MAX.exe"),
            Path.Combine(programFiles, "MAX", "MAX.exe"),
            Path.Combine(programFilesX86, "MAX", "MAX.exe"));
    }

    private static string? FindVk()
    {
        string? byProtocol = FindByProtocol("vk", "vkme");
        if (byProtocol != null)
        {
            return byProtocol;
        }

        string? byUninstall = FindByUninstall(name =>
        {
            string lower = name.ToLowerInvariant();
            if (lower.Contains("teams") || lower.Contains("play") || lower.Contains("music") ||
                lower.Contains("клипы") || lower.Contains("video"))
            {
                return false;
            }

            return lower.Contains("vk мессенджер") || lower.Contains("vk messenger") || lower.Contains("vkmessenger");
        });
        if (byUninstall != null)
        {
            return byUninstall;
        }

        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return ExistingPath(
            Path.Combine(local, "Programs", "VK", "VK.exe"),
            Path.Combine(local, "VK", "VK.exe"),
            Path.Combine(programFiles, "VK", "VK.exe"),
            Path.Combine(programFilesX86, "VK", "VK.exe"));
    }

    private static string? ExistingPath(params string[] candidates)
    {
        foreach (string candidate in candidates)
        {
            if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Смотрим, какой программой Windows открывает ссылки вида tg://, max://, vk://.</summary>
    private static string? FindByProtocol(params string[] protocols)
    {
        foreach (string protocol in protocols)
        {
            foreach (RegistryKey hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using RegistryKey? command = hive.OpenSubKey(@"Software\Classes\" + protocol + @"\shell\open\command");
                    if (command?.GetValue(null) is string raw)
                    {
                        string? exe = ExtractExecutable(raw);
                        if (exe != null && File.Exists(exe))
                        {
                            return exe;
                        }
                    }
                }
                catch
                {
                    // реестр может быть недоступен для чтения — просто идём дальше
                }
            }
        }

        return null;
    }

    private static string? ExtractExecutable(string command)
    {
        string text = command.Trim();
        if (text.StartsWith("\"", StringComparison.Ordinal))
        {
            int end = text.IndexOf('"', 1);
            return end > 1 ? text.Substring(1, end - 1) : null;
        }

        int exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe >= 0)
        {
            return text.Substring(0, exe + 4);
        }

        int space = text.IndexOf(' ');
        return space > 0 ? text.Substring(0, space) : text;
    }

    /// <summary>Ищем программу по списку установленных приложений Windows.</summary>
    private static string? FindByUninstall(Func<string, bool> matches)
    {
        string[] roots =
        {
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall",
            @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        };

        foreach (RegistryKey hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            foreach (string rootPath in roots)
            {
                try
                {
                    using RegistryKey? root = hive.OpenSubKey(rootPath);
                    if (root == null)
                    {
                        continue;
                    }

                    foreach (string sub in root.GetSubKeyNames())
                    {
                        try
                        {
                            using RegistryKey? key = root.OpenSubKey(sub);
                            if (key == null)
                            {
                                continue;
                            }

                            if (key.GetValue("DisplayName") is not string displayName || !matches(displayName))
                            {
                                continue;
                            }

                            string? exe = ExeFromUninstallEntry(key);
                            if (exe != null)
                            {
                                return exe;
                            }
                        }
                        catch
                        {
                            // одна битая запись не должна мешать поиску остальных
                        }
                    }
                }
                catch
                {
                }
            }
        }

        return null;
    }

    private static string? ExeFromUninstallEntry(RegistryKey key)
    {
        if (key.GetValue("DisplayIcon") is string icon)
        {
            string path = icon.Trim().Trim('"');
            int comma = path.IndexOf(',');
            if (comma >= 0)
            {
                path = path.Substring(0, comma).Trim().Trim('"');
            }

            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                return path;
            }
        }

        if (key.GetValue("InstallLocation") is string location && Directory.Exists(location))
        {
            try
            {
                string? exe = Directory.GetFiles(location, "*.exe")
                    .Where(f =>
                    {
                        string name = Path.GetFileName(f).ToLowerInvariant();
                        return !name.StartsWith("unins") && !name.StartsWith("uninstall") && !name.StartsWith("setup");
                    })
                    .OrderBy(f => f.Length)
                    .FirstOrDefault();
                if (exe != null)
                {
                    return exe;
                }
            }
            catch
            {
            }
        }

        return null;
    }
}
