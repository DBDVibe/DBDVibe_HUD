namespace DBDColor;

/// <summary>
/// DBD Color — отдельный продукт (отдельно от ядра DBD Perk HUD).
/// Автоматическая смена цветового профиля по карте.
///
/// Tier 1 — «белый»: SetDeviceGammaRamp (гамма-LUT), без инжекта и ввода.
/// Tier 2 — ReShade-пресеты, отдельный exe, только для тех, кто уже использует ReShade:
///          маппинг реалмов на пресеты выполняется при установке (до запуска игры),
///          в рантайме — OCR карты + одна виртуальная комбинация клавиш на экране загрузки.
///
/// Использование:
///   DBDColor scan            — единичный OCR карты (вывод в консоль)
///   DBDColor autogamma       — следить за загрузкой и применять гамма по реалму
///   DBDColor reshade-setup   — настроить ReShade.ini (маппинг пресетов на установке)
///   DBDColor reshade-watch   — следить за загрузкой и нажимать комбинацию пресета
/// </summary>
static class Program
{
    static int Main(string[] args)
    {
        try
        {
            string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
            switch (cmd)
            {
                case "scan":
                    return CliCommands.Scan(args);
                case "autogamma":
                    return CliCommands.Autogamma(args);
                case "reshade-setup":
                    return CliCommands.ReShadeSetup(args);
                case "reshade-watch":
                    return CliCommands.ReShadeWatch(args);
                default:
                    Console.WriteLine("DBD Color — смена цветового профиля по карте Dead by Daylight.");
                    Console.WriteLine("Команды: scan | autogamma | reshade-setup | reshade-watch | help");
                    return 0;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Ошибка: " + ex.Message);
            return 1;
        }
    }
}