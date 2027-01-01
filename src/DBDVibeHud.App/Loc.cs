namespace DBDVibeHud.App;

/// <summary>
/// Простая локализация интерфейса: русский — исходные строки, английский — по словарю.
/// Неизвестная строка остаётся русской (безопасный fallback).
/// </summary>
public static class Loc
{
    public static string Lang { get; set; } = "ru";

    public static bool IsEn => string.Equals(Lang, "en", StringComparison.OrdinalIgnoreCase);

    public static string T(string ru) =>
        IsEn && Map.TryGetValue(ru, out var en) ? en : ru;

    public static string F(string ru, params object[] args) => string.Format(T(ru), args);

    private static readonly Dictionary<string, string> Map = new()
    {
        // --- общие
        ["Сохранить"] = "Save",
        ["Отмена"] = "Cancel",
        ["Удалить"] = "Delete",

        // --- бренд
        ["Твоя игра. Твой экран. Твой вайб."] = "Your game. Your screen. Your vibe.",

        // --- AnimKind
        ["Нет (мгновенно)"] = "None (instant)",
        ["Звёзды"] = "Stars",
        ["Искры"] = "Sparks",
        ["Дым"] = "Smoke",

        ["Без инжектов: в игре откройте таблицу счёта и удерживайте {0} — снимок снимется сам. {1} покажет перки, предметы и имена сверху экрана."] =
            "No injections: in game open the scoreboard and hold {0} — the snapshot is taken automatically. {1} shows perks, items and names atop the screen.",
        ["Без инжектов: в игре откройте таблицу счёта (Tab) и нажмите {0} — программа вырежет перки, предметы и имена. {1} покажет их сверху экрана."] =
            "No injections: in game open the scoreboard (Tab) and press {0} — the program cuts perks, items and names. {1} shows them atop the screen.",
        ["Клавиша снимка недоступна:\n" +
         "в способе «Зажатие» снимок делается сам —\n" +
         "удержанием клавиши меню.\n\n" +
         "Переключите «Способ» на «Ручной»,\n" +
         "чтобы назначить клавишу снимка."] =
            "Capture key is unavailable:\n" +
            "in Hold mode the snapshot is taken automatically —\n" +
            "by holding the menu key.\n\n" +
            "Switch Mode to Manual to assign the capture key.",
        ["Клавиша меню недоступна:\n" +
         "при регистрации «Глобальная» удержание клавиши\n" +
         "невозможно — его нельзя перехватывать во всей\n" +
         "системе, оно работает только в игре.\n\n" +
         "Выберите «Только в игре» или способ «Ручной»."] =
            "Menu key is unavailable:\n" +
            "with Global registration a key hold cannot be\n" +
            "captured system-wide — it works only in game.\n\n" +
            "Choose In game only or Manual mode.",
        ["Клавиша меню недоступна:\n" +
         "она используется только в способе «Зажатие» —\n" +
         "удержанием клавиши меню снимается снимок.\n\n" +
         "Переключите «Способ» на «Зажатие»,\n" +
         "чтобы её изменить."] =
            "Menu key is unavailable:\n" +
            "it is used only in Hold mode — holding the menu key\n" +
            "takes the snapshot.\n\n" +
            "Switch Mode to Hold to change it.",
        ["Клавиша снимка — мышь:\n" +
         "она работает только при регистрации «Только в игре».\n\n" +
         "Выберите «Только в игре» или назначьте клавишу\n" +
         "клавиатуры — поле само примет только клавиатуру."] =
            "Capture key is a mouse button:\n" +
            "it works only with In game only registration.\n\n" +
            "Choose In game only or assign a keyboard key —\n" +
            "the field accepts keyboard only in Global mode.",
        ["Клавиша снимка ({0}) — мышь работает только при регистрации «Только в игре»; выберите её или смените клавишу."] =
            "Capture key ({0}) — mouse works only with In game only registration; choose it or change the key.",
        ["Клавиша показа ({0}) — мышь работает только при регистрации «Только в игре»; выберите её или смените клавишу."] =
            "Show key ({0}) — mouse works only with In game only registration; choose it or change the key.",

        // --- мышь (подписи комбинаций)
        ["ЛКМ"] = "LMB",
        ["ПКМ"] = "RMB",
        ["СКМ"] = "MMB",
        ["Мышь 4"] = "Mouse 4",
        ["Мышь 5"] = "Mouse 5",
        ["Колесо вверх"] = "Wheel up",
        ["Колесо вниз"] = "Wheel down",
        ["Наклон влево"] = "Tilt left",
        ["Наклон вправо"] = "Tilt right",
        ["Плей/пауза"] = "Play/Pause",
        ["Стоп"] = "Stop",
        ["Следующий трек"] = "Next track",
        ["Предыдущий трек"] = "Previous track",
        ["Громкость +"] = "Volume +",
        ["Громкость −"] = "Volume −",
        ["Без звука"] = "Mute",

        // --- настройки
        ["Настройки DBDVibe HUD"] = "DBDVibe HUD Settings",
        ["Захват"] = "Capture",
        ["Без инжектов. Работает так: в редакторе «Координатор» задайте область строк и предметов,\n" +
         "в игре откройте таблицу счёта (Tab) и нажмите{0} — программа вырежет перки, предметы,\n" +
         "подношения, ники и имена.{1} покажет их сверху экрана на заданное время."] =
            "No injections. How it works: in the „Coordinator“ editor set the rows/items area,\n" +
            "in game open the scoreboard (Tab) and press{0} — the program cuts perks, items,\n" +
            "offerings, nicknames and names.{1} shows them atop the screen for a set time.",
        ["В игре: откройте счёт (Tab), нажмите{0} — распознавание.{1} Воспроизвести."] =
            "In game: open the scoreboard (Tab), press{0} — recognition.{1} Playback.",
        ["Без инжектов. Работает так: в редакторе «Координатор» задайте область строк и предметов,\n" +
         "в игре нажмите и удерживайте{0} — снимок снимется сам, пока открыта таблица счёта.\n" +
         "{1} покажет перки, предметы, подношения, ники и имена сверху экрана."] =
            "No injections. How it works: in the „Coordinator“ editor set the rows/items area,\n" +
            "in game press and hold{0} — the snapshot is taken automatically while the scoreboard is open.\n" +
            "{1} shows perks, items, offerings, nicknames and names atop the screen.",
        ["В игре: зажмите{0} при открытии меню — снимок.{1} Воспроизвести."] =
            "In game: hold{0} while opening the menu — snapshot.{1} Playback.",
        ["Режим:"] = "Mode:",
        ["Зажатие"] = "Hold",
        ["Клавиша меню Tab"] = "Menu key Tab",
        ["Ручной"] = "Manual",
        ["Нажмите и удерживайте клавишу меню в игре — снимок снимет себя сам; отпустили раньше — отмена."] =
            "Press and hold the in-game menu key — the snapshot takes itself; early release cancels.",
        ["мс задержка"] = "ms delay",
        ["Сколько держать клавишу меню, чтобы снимок снялся (150–1500 мс)."] =
            "How long to hold the menu key for the snapshot (150–1500 ms).",
        ["Снимок снимается только по вашей клавише захвата."] =
            "The snapshot is captured only by your capture hotkey.",
        ["Клавиша меню в игре: при её нажатии снимок снимается сам (по умолчанию Tab)."] =
            "In-game menu key: pressing it captures the snapshot automatically (Tab by default).",
        ["Изменения сохранены"] = "Changes saved",
        ["Горячие клавиши"] = "Hotkeys",
        ["Открыть Координатор…"] = "Open Coordinator…",
        ["Текущий профиль: {0}"] = "Current profile: {0}",
        ["Язык / Language"] = "Language",
        ["Интерфейс:"] = "Interface:",
        ["Эта клавиша не подходит — нажмите другую"] = "This key is not supported — press another one",
        ["Очистить хоткей (Delete)"] = "Clear hotkey (Delete)",
        ["Русский"] = "Russian",
        ["Поведение"] = "Behavior",
        ["Запускать свёрнутым в трей"] = "Start minimized to tray",
        ["Регистрация клавиш:"] = "Hotkey registration:",
        ["Глобальная"] = "Global",
        ["Только в игре"] = "In game only",
        ["Клавиши срабатывают в любой программе (системный RegisterHotKey)."] =
            "Keys fire in any program (system RegisterHotKey).",
        ["Клавиши срабатывают только в игре (крючок Windows); в других программах остаются свободными."] =
            "Keys fire only in game (Windows hook); in other apps they stay free.",
        ["Срабатывают в любой программе. Сейчас: захват {0}, показ {1}."] =
            "Fire in any program. Now: capture {0}, show {1}.",
        ["Срабатывают только в игре. Сейчас: захват {0}, показ {1}."] =
            "Fire only in game. Now: capture {0}, show {1}.",
        ["Только в игре ({0}/{1} свободны в других приложениях)"] =
            "In game only ({0}/{1} stay free in other apps)",
        ["Во всей системе ({0}/{1} регистрируются всегда)"] =
            "System-wide ({0}/{1} are always registered)",
        ["Клавиши регистрируются через низкоуровневый крючок Windows (WH_KEYBOARD_LL) — " +
         "это функция системы, а не перехват. Срабатывание происходит, только когда активно " +
         "окно Dead by Daylight; в других программах {0} и {1} остаются доступными."] =
            "Keys are registered via a Windows low-level keyboard hook (WH_KEYBOARD_LL) — " +
            "a system feature, not an interception. They fire only while Dead by Daylight is " +
            "the active window; in other apps {0} and {1} stay available.",
        ["Клавиши регистрируются через системный механизм RegisterHotKey — это функция Windows. " +
         "{0} и {1} срабатывают в любой активной программе, поэтому могут конфликтовать " +
         "с другими приложениями."] =
            "Keys are registered via the system RegisterHotKey mechanism — a Windows feature. " +
            "{0} and {1} fire in whichever app is active, so such combos may conflict with other programs.",
        ["Режим регистрации клавиш. Сейчас: захват {0}, показ {1}."] =
            "Hotkey registration mode. Now: capture {0}, show {1}.",
        ["Скрывать панель от записи (OBS, стрим)"] = "Hide overlay from capture (OBS, stream)",
        ["Запись и память"] = "Recording and memory",
        ["Нажмите клавишу…  (Esc — отмена)"] = "Press a key…  (Esc to cancel)",
        ["не задано — нажмите"] = "not set — click",

        // --- редактор
        ["Координатор"] = "Coordinator",
        ["Профиль"] = "Profile",
        ["Снимок"] = "Snapshot",
        ["Снять экран"] = "Capture screen",
        ["Открыть PNG…"] = "Open PNG…",
        ["Области снимка"] = "Snapshot areas",
        ["Области и объекты"] = "Areas and objects",
        ["Выделить область выживших"] = "Select survivors area",
        ["Выделить область подношения"] = "Select offering area",
        ["Объекты"] = "Objects",
        ["Выбранный объект"] = "Selected object",
        ["Появление:"] = "Appear:",
        ["Исчезание:"] = "Disappear:",
        ["Slide из:"] = "Slide from:",
        ["Масштаб, %:"] = "Scale, %:",
        ["Ширина, px:"] = "Width, px:",
        ["Высота, px:"] = "Height, px:",
        ["Позиция X:"] = "X pos:",
        ["Позиция Y:"] = "Y pos:",
        ["Длит., мс:"] = "Dur., ms:",
        ["Скорость:"] = "Speed:",
        ["Сохранить как…"] = "Save as…",
        ["Создать новый"] = "Create new",
        ["Создать новый профиль"] = "Create new profile",
        ["Переименовать профиль"] = "Rename profile",
        ["Панели"] = "Panels",
        ["Фигуры"] = "Figures",
        ["Режим областей"] = "Area mode",
        ["Панели — область выживших нарезается автоматически, Фигуры — свои области вручную."] = "Panels — the survivors area is split automatically; Figures — your own areas by hand.",
        ["Авто"] = "Auto",
        ["Ручное"] = "Manual",
        ["Автоматически резать область выживших на панели игроков"] = "Automatically split the survivors area into player panels",
        ["Создавать свои области вручную (для любых разрешений и задач)"] = "Create your own areas manually (for any resolution and task)",
        ["Создать"] = "Create",
        ["Создать зону"] = "Create zone",
        ["Переименовать зону"] = "Rename zone",
        ["Удалить зону"] = "Delete zone",
        ["Удалить зону?"] = "Delete zone?",
        ["Имя зоны:"] = "Zone name:",
        ["Зона выживших:"] = "Survivors zone:",
        ["Показывать рамку зоны на холсте (не влияет на показ в игре)"] = "Show the zone frame on the canvas (does not affect in-game display)",
        ["Профиль с таким именем уже существует."] = "A profile with that name already exists.",
        ["Профиль переименован в «{0}»."] = "Profile renamed to «{0}».",
        ["«{0}» — базовый профиль, его нельзя переименовать."] = "«{0}» is the base profile and cannot be renamed.",
        ["«{0}» — базовый профиль, его нельзя удалить."] = "«{0}» is the base profile and cannot be deleted.",
        ["«{0}» — базовый профиль, сохранить его нельзя.\nСоздать профиль «{1}» и сохранить правки в него?"] =
            "«{0}» is the base profile and cannot be saved.\nCreate profile «{1}» and save changes to it?",
        ["сверху"] = "top",
        ["снизу"] = "bottom",
        ["слева"] = "left",
        ["справа"] = "right",
        ["скрыт"] = "hidden",
        ["Пользователь"] = "User",
        ["Игрок 2"] = "Player 2",
        ["Игрок 3"] = "Player 3",
        ["Игрок 4"] = "Player 4",
        ["Область всех выживших"] = "All survivors area",
        ["Область подношения киллера"] = "Killer offering area",
        ["Подношение киллера"] = "Killer offering",
        ["ничего не выбрано"] = "nothing selected",
        ["Отображение"] = "Display",
        ["Непрозрачность (0 = прозрачно):"] = "Opacity (0 = transparent):",
        ["Показ на экране, сек (0 = всегда):"] = "Show on screen, sec (0 = always):",
        ["Скорость анимации:"] = "Animation speed:",
        ["100% — без анимации"] = "100% — no animation",
        ["{0}% — быстрая"] = "{0}% — fast",
        ["{0}% — средняя"] = "{0}% — medium",
        ["{0}% — медленная"] = "{0}% — slow",
        ["Включено: зона {0:0.0}% × {1:0.0}% экрана."] = "Enabled: area {0:0.0}% × {1:0.0}% of screen.",
        ["Выключено: подношение не считывается."] = "Disabled: offering is not captured.",
        ["позиция: X {0:0} px ({1:0.0}%) · Y {2:0} px ({3:0.0}%)"] =
            "position: X {0:0} px ({1:0.0}%) · Y {2:0} px ({3:0.0}%)",
        ["зона: X {0:0} px ({1:0.0}%) · Y {2:0} px ({3:0.0}%) · {4:0}×{5:0} px"] =
            "area: X {0:0} px ({1:0.0}%) · Y {2:0} px ({3:0.0}%) · {4:0}×{5:0} px",
        ["Клик по объекту — выбрать. Стрелки — сдвиг на 1 px (Shift — 10 px). Угловой маркер — масштаб панели или размер области."] =
            "Click an object to select. Arrows move by 1 px (Shift — 10 px). Corner handle — panel scale or area size.",
        ["Режим области: зажмите и растяните рамку."] = "Area mode: drag a rectangle on the snapshot.",
        ["Обведите область на снимке… (Esc)"] = "Draw the area on the snapshot… (Esc)",
        ["Область задана."] = "Area set.",
        ["Область не изменена."] = "Area unchanged.",
        ["Слишком маленькая область — обведите ещё раз."] = "Area is too small — draw it again.",
        ["Режим области отменён."] = "Area mode cancelled.",
        ["Загружен сохранённый снимок."] = "Saved snapshot loaded.",
        ["Загружен последний PNG."] = "Last PNG loaded.",
        ["Нет снимка: нажмите «Снять экран» или «Открыть PNG…»."] =
            "No snapshot: press «Capture screen» or «Open PNG…».",
        ["Снимок загружен."] = "Snapshot loaded.",
        ["Экран снят. Выделите область выживших и (при необходимости) подношения."] =
            "Screen captured. Select the survivors area and, if needed, the offering area.",
        ["Не удалось снять экран."] = "Failed to capture the screen.",
        ["Ошибка захвата: "] = "Capture error: ",
        ["Сначала выделите область всех выживших: «Выделить область выживших»."] =
            "Select the survivors area first: «Select survivors area».",
        ["Профиль «{0}» загружен."] = "Profile «{0}» loaded.",
        ["Профиль «{0}» сохранён."] = "Profile «{0}» saved.",
        ["Удалить профиль «{0}»?"] = "Delete profile «{0}»?",
        ["Название профиля"] = "Profile name",
        ["Сохранить раскладку как"] = "Save layout as",
        ["Не сохранён"] = "not saved",
        ["▶ Воспроизвести"] = "▶ Play",
        ["Снимок не найден — сделайте захват или откройте PNG в редакторе."] =
            "Snapshot not found — capture the screen or open a PNG in the editor.",
        ["Сначала выберите снимок (Снять экран / Открыть PNG…)."] =
            "Choose a snapshot first (Capture screen / Open PNG…).",
        ["Остановить"] = "Stop",
        ["Демонстрация: анимация по снимку и областям."] =
            "Demo: animation from the snapshot and areas.",

        // --- трей и подсказки
        ["DBDVibe HUD"] = "DBDVibe HUD",
        ["Захват Tab (F4)"] = "Capture Tab (F4)",
        ["Показать панель (F2)"] = "Show overlay (F2)",
        ["Захват меню ({0})"] = "Capture menu ({0})",
        ["Захват ({0})"] = "Capture ({0})",
        ["Показать панель ({0})"] = "Show overlay ({0})",
        ["Скрыть панель"] = "Hide overlay",
        ["Координатор…"] = "Coordinator…",
        ["Настройки"] = "Settings",
        ["Выход"] = "Exit",
        ["Все файлы"] = "All files",
        ["Открыть скриншот с открытым Tab"] = "Open a screenshot with Tab open",
        ["Нормализовать окно программы"] = "Normalize app window",
        ["Свернуть в трей"] = "Minimize to tray",
        ["Сбросить настройки"] = "Reset settings",
        ["Сбросить все настройки и раскладку к значениям по умолчанию? Профиль «{0}» будет восстановлен."] =
            "Reset all settings and layout to defaults? Profile «{0}» will be restored.",
        ["Координатор — редактор раскладки захвата: положение и размер областей вырезки\n" +
         "(строки игроков, подношения), анимация показа/скрытия, скорость и длительность."] =
            "Coordinator — the capture-layout editor: position and size of the cut areas\n" +
            "(player rows, offerings), show/hide animation, speed and duration.",
        ["Профиль «{0}» возвращён к сохранённому."] = "Profile «{0}» restored to the saved state.",
        ["Захват (Tab открыт, F4):"] = "Capture (Tab open, F4):",
        ["Показ (F2):"] = "Show (F2):",
        ["Появление"] = "Appear",
        ["Исчезание"] = "Disappear",
        ["Тип:"] = "Type:",
        ["Управление редактором"] = "Editor controls",
        ["ЛКМ — выбрать объект и перетащить"] = "LMB — select and drag",
        ["Повторный клик в ту же точку — следующий слой под курсором"] =
            "Click the same point again — next layer under cursor",
        ["Рамка — тянет за углы: размер"] = "Handle — drag corners: resize",
        ["Квадратик в правом нижнем углу — размер/масштаб (тянуть)"] =
            "Bottom-right square — resize/scale (drag)",
        ["ЛКМ+Shift — тянуть за грань"] = "LMB+Shift — drag a face",
        ["Стрелки ←↑→↓ — смещение на 1 px"] = "Arrows ←↑→↓ — move by 1 px",
        ["Shift+стрелки — смещение на 10 px"] = "Shift+arrows — move by 10 px",
        ["Ctrl+колесо — зум снимка"] = "Ctrl+wheel — zoom",
        ["Ctrl+Z / Ctrl+Shift+Z — отмена/возврат"] = "Ctrl+Z / Ctrl+Shift+Z — undo/redo",
        ["ПКМ — отменить выделение области"] = "RMB — cancel drawing an area",
        ["Нажмите «Снять экран» или «Открыть PNG…»"] = "Press «Capture screen» or «Open PNG…»",
        ["· скрыт"] = "· hidden",
        ["Область всех выживших"] = "Survivors area",
        ["Подношение киллера"] = "Killer offering",
        ["Ваше подношение"] = "Your offering",
        ["Карта"] = "Map",
        ["Область карты"] = "Map area",
        ["Выделить область карты"] = "Select map area",
        ["Выделить область подношения убийцы"] = "Select killer offering area",
        ["Выделить область вашего подношения"] = "Select your offering area",
        ["Переименовать"] = "Rename",
        ["Переименование всех профилей, кроме «{0}» — кнопкой или двойным кликом."] =
            "Rename any profile except «{0}» — with the button or by double-click.",
        ["Профиль «{0}» создан."] = "Profile «{0}» created.",
        ["Отменить"] = "Undo",
        ["Вернуть"] = "Redo",
        ["Область подношения убийцы"] = "Killer offering area",
        ["Область вашего подношения"] = "Your offering area",
        ["Создать новый профиль"] = "Create new profile",
        ["Профиль N"] = "Profile N",
        ["Профиль {0}"] = "Profile {0}",
        ["Эффект"] = "Effect",
        ["Эффект {0}"] = "Effect {0}",
        ["Направление:"] = "Direction:",
        ["Сила, %:"] = "Strength, %:",
        ["Копировать"] = "Copy",
        ["Вставить"] = "Paste",
        ["Позиция и масштаб"] = "Position and scale",
        ["Секция скопирована."] = "Section copied.",
        ["Секция вставлена."] = "Section pasted.",
        ["Сначала скопируйте секцию."] = "Copy a section first.",
        ["Сбросить зум"] = "Reset zoom",
        ["Снимок {0}"] = "Snapshot {0}",
        ["Снимок хранится здесь: {0}"] = "Snapshot is stored at: {0}",
        ["Очистить снимок"] = "Clear snapshot",
        ["Очистить снимок в активном слоте и удалить сохранённый файл?"] =
            "Clear the snapshot in the active slot and delete the saved file?",
        ["Открыть папку, где хранится снимок (layout_source.png)"] =
            "Open the folder where the snapshot is stored (layout_source.png)",
        ["Снимок в активном слоте очищен."] = "Snapshot in the active slot is cleared.",
        ["Слот 0 — вшитый базовый снимок (записывать/удалять нельзя)"] =
            "Slot 0 — embedded base snapshot (cannot be overwritten or deleted)",
        ["Слот {0} — свой снимок или файл"] =
            "Slot {0} — your own snapshot or file",
        ["Базовый слот нельзя удалить."] =
            "The base slot cannot be deleted.",
        ["Снимки загружены."] = "Snapshots loaded.",
        ["Слот {0} пуст."] = "Slot {0} is empty.",
        ["0 — выкл"] = "0 — off",
        ["рамка"] = "frame",
        ["Показывать рамку зоны на холсте (не влияет на показ в игре)"] =
            "Show the zone frame on the canvas (does not affect the in-game display)",
        ["Снять текущий экран (игра с открытым Tab) в активный слот"] =
            "Capture the current screen (game with Tab open) into the active slot",
        ["Открыть свой скриншот Tab в активный слот"] =
            "Open your own Tab screenshot into the active slot",
        ["Заменить текущий снимок на новый?"] =
            "Replace the current snapshot with a new one?",
        ["Показать/скрыть справку по управлению"] = "Show/hide editor help",
        ["Скопировать настройки выбранного объекта (кроме позиции)"] =
            "Copy selected object settings (except position)",
        ["Вставить скопированные настройки в выбранный объект"] =
            "Paste copied settings into the selected object",
        ["Скопировать раздел: "] = "Copy section: ",
        ["Вставить раздел: "] = "Paste section: ",
        ["Снять текущий экран (игра с открытым Tab)"] = "Capture the current screen (game with Tab open)",
        ["Открыть свой скриншот Tab"] = "Open your own Tab screenshot",
        ["Вписать снимок в окно"] = "Fit snapshot into window",
        ["Показать/скрыть пиксельную сетку"] = "Show/hide pixel grid",
        ["Показать превью анимации объектов по снимку"] =
            "Preview object animation from the snapshot",
        ["Создать новый профиль раскладки"] = "Create a new layout profile",
        ["Переименовать текущий профиль"] = "Rename the current profile",
        ["Сохранить изменения профиля"] = "Save profile changes",
        ["Удалить текущий профиль"] = "Delete the current profile",
        ["Отменить несохранённые изменения"] = "Undo unsaved changes",
        ["Отменить последнее действие (Ctrl+Z)"] = "Undo last action (Ctrl+Z)",
        ["Вернуть отменённое действие (Ctrl+Shift+Z)"] = "Redo undone action (Ctrl+Shift+Z)",
        ["Обвести область со списком выживших на снимке"] =
            "Draw the survivors list area on the snapshot",
        ["Обвести область подношения киллера"] = "Draw the killer offering area",
        ["Обвести область вашего подношения"] = "Draw your offering area",
        ["Обвести область карты (название локации)"] = "Draw the map area (location name)",
        ["Добавить дополнительный эффект (затем блок под кнопкой)"] =
            "Add an extra effect (block appears below)",
        ["Удалить этот эффект"] = "Delete this effect",
        ["Настройки не скопированы."] = "No settings copied.",
        ["Настройки скопированы."] = "Settings copied.",
        ["Настройки вставлены."] = "Settings pasted.",
        ["Настройки объекта скопированы."] = "Object settings copied.",
        ["Настройки объекта вставлены."] = "Object settings pasted.",
        ["Копировать можно только настройки игрока или подношения."] =
            "You can copy only a player's or offering's settings.",
        ["Выберите объект для вставки настроек."] = "Select an object to paste settings into.",
        ["Сначала скопируйте настройки объекта."] = "Copy an object's settings first.",
        ["Откройте Tab и нажмите F4 — захват. F2 — показать."] =
            "Open Tab and press F4 to capture. F2 to show.",
        ["Tab захвачен (F4). F2 — показать."] = "Tab captured (F4). F2 to show.",
        ["Снимок обновлён."] = "Snapshot updated.",
        ["Захват экрана перков {0}, Показ {1}."] =
            "Capture perks on screen with {0}, Show with {1}.",
        ["Сначала захватите снимок ({0}) с открытым Tab в игре."] =
            "Capture a snapshot first ({0}) with Tab open in game.",
        ["Не удалось вырезать строки по шаблону. Откройте Tab в игре и повторите F4."] =
            "Failed to cut rows by the template. Open Tab in game and press F4 again.",
        ["Все панели скрыты. Включите хотя бы одного игрока или подношение в редакторе раскладки."] =
            "All panels are hidden. Enable at least one player or the offering in the capture editor.",
        ["Сначала захватите Tab (F4) с открытым Tab в игре."] =
            "Capture Tab first (F4) with Tab open in game.",
        ["Хоткей {0} ({1}) занят другой программой — откройте Настройки и смените."] =
            "Hotkey {0} ({1}) is taken by another app — open Settings and change it.",
        ["Фиксация (F4)"] = "Capture (F4)",
        ["Показать (F2)"] = "Show (F2)",
        ["Фиксация ({0})"] = "Capture ({0})",
        ["Показать ({0})"] = "Show ({0})",
        ["(пустая)"] = "(empty)",

        // --- стили обводки, наложение, анимации (динамические списки)
        ["Нет"] = "None",
        ["Сплошная"] = "Solid",
        ["Пунктир"] = "Dash",
        ["Точки"] = "Dots",
        ["Двойная"] = "Double",
        ["Поверх"] = "Over",
        ["Умножение"] = "Multiply",
        ["Нет (мгновенно)"] = "None (instant)",
        ["Звёзды"] = "Stars",
        ["Искры"] = "Sparks",
        ["Дым"] = "Smoke",
        ["Вращение"] = "Spin",
        ["Импульс"] = "Impulse",
        ["Блик"] = "Shine",
        ["Разворот"] = "Flip",
        ["Тряска"] = "Shake",
        ["скрыт"] = "hidden",

        // --- главный экран и редактор раскладки (дополнено)
        ["?"] = "?",
        ["CAS"] = "CAS",
        ["Lanczos"] = "Lanczos",
        ["Unsharp"] = "Unsharp",
        ["Switch UI to English"] = "Switch UI to English",
        ["X:"] = "X:",
        ["Y:"] = "Y:",
        ["Бикубик"] = "Bicubic",
        ["Бикубик: мягче и быстрее. Lanczos: резче и детальнее, но чуть дороже — считается один раз на захват, не на кадр."] =
            "Bicubic: softer and faster. Lanczos: sharper and more detailed, slightly more expensive — computed once per capture, not per frame.",
        ["Unsharp — обычная резкость (может давать ореолы). CAS — адаптивная: усиливает края без ореолов, лучше для мелких иконок."] =
            "Unsharp — regular sharpening (may produce halos). CAS — adaptive: sharpens edges without halos, better for small icons.",
        ["Буфер вывода пуст."] = "The output buffer is empty.",
        ["Буфер захвата пуст."] = "The capture buffer is empty.",
        ["В профиле есть несохранённые изменения. Сохранить их перед закрытием?"] =
            "The profile has unsaved changes. Save them before closing?",
        ["В, px:"] = "H, px:",
        ["Ш, px:"] = "W, px:",
        ["Вернуть все настройки и раскладку к значениям по умолчанию."] =
            "Reset all settings and the layout to defaults.",
        ["Воспроизведение"] = "Playback",
        ["Воспроизведение: слот 0 — вшитый базовый снимок"] =
            "Playback: slot 0 — built-in base snapshot",
        ["Воспроизведение: слот {0} — снимок в редакторе и Play"] =
            "Playback: slot {0} — snapshot in the editor and Play",
        ["Воспроизведение: снимок {0}."] = "Playback: snapshot {0}.",
        ["Вставить параметры вывода из буфера"] = "Paste output parameters from the clipboard",
        ["Вставить параметры захвата из буфера"] = "Paste capture parameters from the clipboard",
        ["Выберите кроп или вывод ручной зоны."] = "Select a crop or output of a manual zone.",
        ["Вывод"] = "Output",
        ["Вывод скопирован в буфер ({0})."] = "Output copied to the clipboard ({0}).",
        ["Демонстрация: снимок {0}, анимация по областям."] =
            "Demo: snapshot {0}, animation by zones.",
        ["Захват скопирован в буфер ({0})."] = "Capture copied to the clipboard ({0}).",
        ["Захват:"] = "Capture:",
        ["Захват: источник содержимого — снимок {0}."] =
            "Capture: content source — snapshot {0}.",
        ["Захват: слот 0 — вшитый базовый снимок (источник содержимого)"] =
            "Capture: slot 0 — built-in base snapshot (content source)",
        ["Захват: слот {0} — источник содержимого областей"] =
            "Capture: slot {0} — content source for zones",
        ["Звук при запуске"] = "Startup sound",
        ["Клавиша меню {0}"] = "Menu key {0}",
        ["Уведомления Windows (всплывающие)"] = "Windows notifications (pop-ups)",
        ["Показывать всплывающие уведомления Windows о захвате и ошибках. Снимите галочку, чтобы отключить их полностью."] =
            "Show Windows pop-up notifications about capture and errors. Uncheck to disable them completely.",
        ["Квадрат"] = "Square",
        ["Круг"] = "Circle",
        ["Ромб"] = "Rhombus",
        ["Шестиугольник"] = "Hexagon",
        ["Прямоугольник"] = "Rectangle",
        ["Клик по объекту — выбрать объект и перетащить"] =
            "Click an object to select and drag it",
        ["Копировать параметры вывода (позиция, масштаб, ширина, высота)"] =
            "Copy output parameters (position, scale, width, height)",
        ["Копировать параметры захвата (X, Y, ширина, высота, масштаб)"] =
            "Copy capture parameters (X, Y, width, height, scale)",
        ["Масштабирование:"] = "Scaling:",
        ["Метод резкости:"] = "Sharpen method:",
        ["Наложение:"] = "Blend:",
        ["Наложение"] = "Blend",
        ["Подложка"] = "Backdrop",
        ["Обводка"] = "Border",
        ["Тень"] = "Shadow",
        ["Включить:"] = "Enabled:",
        ["Цвет:"] = "Color:",
        ["Не показывать в записи OBS/стрима (Windows Display Affinity)."] =
            "Hide from OBS/stream recording (Windows Display Affinity).",
        ["Не удалось открыть файл: "] = "Could not open the file: ",
        ["Не удалось открыть папку со снимком."] = "Could not open the snapshot folder.",
        ["Непрозрачность, %:"] = "Opacity, %:",
        ["Обводка:"] = "Border:",
        ["Открыть редактор раскладки: области вырезки, перки, подношения, анимации."] =
            "Open the layout editor: crop zones, perks, offerings, animations.",
        ["Отступ рамки:"] = "Frame inset:",
        ["Отступ:"] = "Padding:",
        ["Очистить снимок в активном слоте (с подтверждением)"] =
            "Clear the snapshot in the active slot (with confirmation)",
        ["Параметры вывода вставлены."] = "Output parameters pasted.",
        ["Параметры захвата вставлены."] = "Capture parameters pasted.",
        ["Переключить интерфейс на русский"] = "Switch UI to Russian",
        ["Подложка:"] = "Backdrop:",
        ["Показ:"] = "Show:",
        ["Показывать логотип при запуске"] = "Show logo at startup",
        ["Показывать логотип при запуске (короткая вспышка по центру)."] =
            "Show the logo at startup (a short flash in the center).",
        ["Показывать панель вывода"] = "Show the output panel",
        ["При запуске не показывать окно — программа живёт в трее."] =
            "Do not show the window at startup — the app lives in the tray.",
        ["Применить рамку ко всем элементам профиля"] =
            "Apply the frame to all profile elements",
        ["Проигрывать короткий звук при запуске программы."] =
            "Play a short sound when the app starts.",
        ["Профиль «{0}» создан и сохранён."] = "Profile \"{0}\" created and saved.",
        ["Размытие:"] = "Blur:",
        ["Рамка"] = "Frame",
        ["Рамка применена ко всем."] = "Frame applied to all.",
        ["Резкость (0–100):"] = "Sharpness (0–100):",
        ["Сбросить зум и вписать снимок в окно"] =
            "Reset zoom and fit the snapshot to the window",
        ["Свернуть окно в трей (программа продолжит работать)."] =
            "Minimize the window to the tray (the app keeps running).",
        ["Скопировано: {0}."] = "Copied: {0}.",
        ["Скругление:"] = "Corner radius:",
        ["Смещение X:"] = "Offset X:",
        ["Смещение Y:"] = "Offset Y:",
        ["Создать зону-ряд: N фигур в ряд из колонок кропа"] =
            "Create a zone row: N shapes per row from crop columns",
        ["Создать ряд"] = "Create row",
        ["Сохранить как новый профиль"] = "Save as a new profile",
        ["Стиль:"] = "Style:",
        ["Считывать область (кроп)"] = "Read the area (crop)",
        ["Тень:"] = "Shadow:",
        ["Толщина:"] = "Thickness:",
        ["Удалить выбранные объекты ({0})?"] = "Delete the selected objects ({0})?",
        ["Хоткей захвата: откройте Tab в игре и нажмите эту клавишу (снимок и вырезка)."] =
            "Capture hotkey: open Tab in game and press this key (snapshot and crop).",
        ["Хоткей показа: показать запомненный снимок сверху экрана на заданное время."] =
            "Show hotkey: display the stored snapshot at the top of the screen for the set time.",
        ["Цвет обводки:"] = "Border color:",
        ["Цвет подложки:"] = "Backdrop color:",
        ["Цвет тени:"] = "Shadow color:",
        ["Зона"] = "Zone",
        ["Игрок"] = "Player",
        ["Пользователь"] = "User",
        ["Подношение убийцы"] = "Killer offering",
        // --- новый главный экран
        ["Оверлей таблицы захвата"] = "Scoreboard crop overlay",
        ["Способ"] = "Method",
        ["Клавиша снимка"] = "Snapshot key",
        ["Клавиша меню"] = "Menu key",
        ["Задержка"] = "Delay",
        ["мс"] = "ms",
        ["Клавиша показа"] = "Show key",
        ["Регистрация"] = "Registration",
        ["Очищать снимок после показа"] = "Clear the snapshot after showing",
        ["Уведомления Windows"] = "Windows notifications",
        ["Нажмите клавишу…"] = "Press a key…",
        ["Язык интерфейса"] = "Interface language",
        ["Открыть координатор  →"] = "Open coordinator  →",
        ["Снимок сохранён — {0} покажет его поверх игры"] = "Snapshot saved — {0} shows it over the game",
        ["Снимка нет — в игре откройте таблицу и удерживайте {0}"] = "No snapshot — open the scoreboard in game and hold {0}",
        ["Снимка нет — в игре откройте таблицу и нажмите {0}"] = "No snapshot — open the scoreboard in game and press {0}",
        ["Клавиши работают только в окне Dead by Daylight, в других программах {0} и {1} остаются свободными."] =
            "Keys work only in the Dead by Daylight window; in other apps {0} and {1} stay free.",
        ["Клавиши работают в любой программе и могут конфликтовать с другими приложениями. Сейчас: {0} и {1}."] =
            "Keys work in any app and may conflict with other software. Now: {0} and {1}.",
        ["Очистка снимка при включённом переключателе\n" +
         "«Очищать снимок после показа».\n\n" +
         "• Показов — лимит показов:\n" +
         "  0 — без лимита, N — очистка после N показов.\n" +
         "• Таймер — очистка по времени, в минутах:\n" +
         "  0 — без таймера, N — очистка через N минут\n" +
         "  после захвата."] =
            "Snapshot clearing when the toggle is on:\n" +
            "«Clear the snapshot after showing».\n\n" +
            "• Shows — show limit:\n" +
            "  0 — no limit, N — clear after N shows.\n" +
            "• Timer — time-based clearing, in minutes:\n" +
            "  0 — no timer, N — clear N minutes after capture.",
        ["Сколько раз показать снимок до очистки. 0 — без лимита."] =
            "How many times to show the snapshot before clearing. 0 — no limit.",
        ["Через сколько минут после захвата очистить снимок. 0 — без таймера."] =
            "How many minutes after capture to clear the snapshot. 0 — no timer.",
        ["Снимок очистится по лимиту показов и по таймеру (в минутах) ниже."] =
            "The snapshot clears by the show limit and the timer (in minutes) below.",
        ["Показов"] = "Shows",
        ["Таймер"] = "Timer",
        ["мин"] = "min",
        ["Профиль раскладки: выбор сразу загружает его зоны и форму «Панели/Фигуры»."] =
            "Layout profile: choosing one loads its areas and the Panels/Figures form right away.",
        ["Воспроизвести: показать панели по сохранённому снимку."] =
            "Play: show the panels from the saved snapshot.",
        ["демо"] = "demo",
        ["Всплывающие уведомления Windows о захвате и ошибках."] =
            "Windows balloon notifications about capture and errors.",
        ["Редактор раскладки: области вырезки, перки, подношения, анимации."] =
            "Layout editor: crop areas, perks, offerings, animations.",
        ["Клавиша меню в игре: при её удержании снимок снимается сам (по умолчанию Tab)."] =
            "In-game menu key: holding it takes the snapshot automatically (Tab by default).",
        ["Хоткей захвата: откройте Tab в игре и нажмите эту клавишу."] =
            "Capture hotkey: open Tab in game and press this key.",
        ["Хоткей показа: показать запомненный снимок сверху экрана."] =
            "Show hotkey: display the stored snapshot at the top of the screen.",
        ["Нажмите и удерживайте клавишу меню в игре — снимок снимет себя сам."] =
            "Press and hold the in-game menu key — the snapshot takes itself.",
        ["Сколько показов до очистки снимка. 0 — без ограничения."] =
            "Shows before the snapshot is cleared. 0 — unlimited.",
        // --- секция «Области» на главном экране
        ["Области"] = "Areas",
        ["Форма"] = "Form",
        ["Режим"] = "Mode",
        ["Область выживших автоматически режется на панели игроков."] =
            "The survivors area is split into player panels automatically.",
        ["Свои области задаются вручную — их рисуют в координаторе."] =
            "Your own areas are set by hand — draw them in the coordinator.",
        ["Способ разметки областей: панели или фигуры."] =
            "How areas are defined: panels or figures.",
        ["Фигуры: свои области рисуются вручную в координаторе."] =
            "Figures: draw your own areas by hand in the coordinator.",
        ["Панели: область выживших автоматически делится на панели игроков."] =
            "Panels: the survivors area is split into player panels automatically.",
        ["Форма — как раскладывается снимок таблицы.\n\n" +
         "• Панели: таблица режется на панели игроков.\n" +
         "  Подходит для обычного счёта из 4 строк.\n" +
         "• Фигуры: области рисуете сами — ромб, круг,\n" +
         "  шестиугольник, квадрат, прямоугольник.\n" +
         "  Каждая фигура показывает свой кроп на своём месте.\n\n" +
         "Выбор сохраняется в профиль и применяется сразу."] =
            "Form — how the scoreboard snapshot is laid out.\n\n" +
            "• Panels: the table is cut into player panels.\n" +
            "  Works for a standard 4-row scoreboard.\n" +
            "• Figures: you draw the areas yourself — rhombus, circle,\n" +
            "  hexagon, square, rectangle.\n" +
            "  Each figure shows its own crop in its place.\n\n" +
            "The choice is saved to the profile and applied right away.",
        ["Регистрация — как программа ловит ваши клавиши.\n\n" +
         "• Только в игре: клавиши работают, только когда\n" +
         "  открыто окно Dead by Daylight. В других\n" +
         "  программах они свободны.\n" +
         "• Глобальная: клавиши работают в любой программе,\n" +
         "  даже вне игры. Возможны конфликты, если\n" +
         "  комбинацию заняла другая программа.\n\n" +
         "Совет: если клавиша занята — включите «Только в игре»\n" +
         "или смените комбинацию."] =
            "Registration — how the program catches your keys.\n\n" +
            "• In game only: the keys work only while the\n" +
            "  Dead by Daylight window is active. In other\n" +
            "  apps they stay free.\n" +
            "• Global: the keys work in any app, even outside\n" +
            "  the game. Conflicts are possible if another\n" +
            "  program has taken the combo.\n\n" +
            "Tip: if a key is taken — switch to In game only\n" +
            "or change the combo.",
        ["Способ — как снимается снимок таблицы.\n\n" +
         "• Зажатие: откройте таблицу счёта и держите\n" +
         "  клавишу меню (по умолчанию Tab) заданное\n" +
         "  время (150–1500 мс). Снимок снимется сам,\n" +
         "  когда таблица отрисуется.\n" +
         "  Отпустили раньше — снимка не будет.\n" +
         "• Ручной: откройте таблицу и нажмите клавишу\n" +
         "  снимка — программа вырежет панели.\n" +
         "  Больше контроля над моментом снятия.\n\n" +
         "В обоих способах клавиша показа показывает\n" +
         "запомненный снимок сверху экрана."] =
            "Method — how the scoreboard snapshot is captured.\n\n" +
            "• Hold: open the scoreboard and hold the menu\n" +
            "  key (Tab by default) for the set time\n" +
            "  (150–1500 ms). The snapshot is taken by itself\n" +
            "  as soon as the scoreboard is drawn.\n" +
            "  Released early — nothing is taken.\n" +
            "• Manual: open the scoreboard and press the\n" +
            "  capture key — the program cuts the panels.\n" +
            "  More control over when to capture.\n\n" +
            "In both methods the show key displays the saved\n" +
            "snapshot over the game.",
    };
}
