using System.Threading;
using Skrinshoter;
using Skrinshoter.Core;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // Определяем портативный режим и при необходимости переносим старые настройки.
        SettingsStore.Initialize();

        // Язык интерфейса: сначала по системе, затем по сохранённой настройке.
        Loc.Apply(0);
        Loc.Apply(SettingsStore.Load().Language);

        // Масштабирование PerMonitorV2 включается манифестом приложения (app.manifest).
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, args) => Log.Write("ThreadException: " + args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Write("Unhandled: " + args.ExceptionObject);

        using var mutex = new Mutex(true, @"Local\SnapNRecApp", out bool created);
        if (!created)
        {
            return;
        }

        Application.Run(new TrayApp(args));
    }
}



