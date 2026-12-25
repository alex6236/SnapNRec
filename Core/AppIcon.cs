using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Skrinshoter.Core;

/// <summary>Значок приложения из встроенного ресурса app.ico (набор размеров 16–256 px).</summary>
public static class AppIcon
{
    private const string ResourceName = "Skrinshoter.app.ico";
    private static Icon? _small;
    private static Icon? _window;

    /// <summary>Значок для трея — размер системного значка (16/20/24 px в зависимости от DPI).</summary>
    public static Icon Tray => _small ??= Load(SystemInformation.SmallIconSize);

    /// <summary>Значок окна (заголовок окна настроек и истории).</summary>
    public static Icon Window => _window ??= Load(new Size(32, 32));

    private static Icon Load(Size size)
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        if (stream == null)
        {
            return (Icon)SystemIcons.Application.Clone();
        }

        return new Icon(stream, size);
    }
}
