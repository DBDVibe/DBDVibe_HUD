using System.Threading;

namespace DBDVibeHud.App;

static class Program
{
    // Имя mutex'а и события — фиксированный идентификатор приложения.
    // Mutex: второй запуск не создаёт второй экземпляр (синглтон в трее).
    // Event: второму запуску говорим «покажи окно первого».
    private const string MutexName = @"Local\DBDVibeHud_SingleInstance";
    private const string ShowEventName = @"Local\DBDVibeHud_ShowWindow";

    [STAThread]
    static void Main()
    {
        bool createdNew;
        using (var mutex = new Mutex(true, MutexName, out createdNew))
        {
            if (!createdNew)
            {
                // Уже запущен другой экземпляр — просим его показать окно и выходим.
                using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                show.Set();
                return;
            }

            ApplicationConfiguration.Initialize();
            try
            {
                var cm = typeof(Application).GetMethod("SetColorMode");
                if (cm != null)
                {
                    var et = cm.GetParameters()[0].ParameterType;
                    cm.Invoke(null, new[] { Enum.Parse(et, "Dark") });
                }
            }
            catch { }
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
            {
                var form = new MainForm(show);
                if (form.StartInTray)
                {
                    // Запуск сразу в трей: форму НЕ показываем вообще (ни мерцания, ни окна).
                    form.Hide();
                    Application.Run();
                }
                else
                {
                    Application.Run(form);
                }
            }

            // Mutex освободится при выходе из using.
        }
    }
}