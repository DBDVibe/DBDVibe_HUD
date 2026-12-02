# DBD Perk HUD

Оверлей перков союзников для Dead by Daylight (Windows).

Игрок один раз открывает Tab в матче — приложение замечает открытый scoreboard по картинке экрана,
распознаёт портреты и перки союзников и показывает компактную панель поверх игры до конца матча.

## Возможности

- Показ перков всех выживших из scoreboard (Tab).
- Панель с портретами и перками, видна после закрытия Tab.
- Прозрачный click-through оверлей: не крадёт фокус, нет в Alt+Tab, клики проходят сквозь.
- Калибровка по замороженному кадру (три рамки: якорь, портреты, сетка).
- Настройки: позиция, прозрачность, масштаб, хоткеи, автостарт.
- Распознавание перков через dHash + NCC по локальному пак иконок (без ассетов BHVR в exe).

## DBD Color (отдельный продукт, опционально)

Один из двух «цветовых» модулей (второй — ReShade-пресеты через DBDColor):

- **Tier 1 (белый)** — `DBDColor autogamma`: гамма-профиль по карте через `SetDeviceGammaRamp`,
  без инжекта и ввода; восстановление исходных значений.
- **Tier 2 (ReShade)** — `DBDColor reshade-setup` настраивает `ReShade.ini` (маппинг реалмов
  на пресеты один раз, до запуска игры); `DBDColor reshade-watch` наблюдает за загрузкой,
  распознаёт карту и нажимает одну комбинацию. ReShade — инжектор; статус у EAC менялся;
  используйте на свой риск.

## Архитектура и безопасность

Программа **не** использует известных векторов детекта античита:

- нет инжекта DLL;
- нет чтения памяти и хендлов с правами чтения;
- нет хуков клавиатуры и мыши;
- нет модификации файлов игры;
- нет синтетического ввода в ядре;
- нет сети к игре.

Что используется: определение активного окна (`GetForegroundWindow`), захват области экрана
(`BitBlt`), topmost layered-окно (`UpdateLayeredWindow`) и глобальные хоткеи (`RegisterHotKey`).

**Обратите внимание:** официального одобрения Behaviour Interactive нет. Публичных банов за
внешние topmost-окна не задокументировано, но гарантий не даём. Используйте на свой риск.
Проект не affiliated with Behaviour Interactive, Dead by Daylight или их партнёрами.

## Сборка

Требуется .NET 10 SDK (Windows).

```
dotnet build DBDPerkHud.slnx -c Release
```

Результат: `src/DBDPerkHud.App/bin/Release/net10.0-windows/DBDPerkHud.exe`.

Portable-сборка (self-contained single file):

```
dotnet publish src/DBDPerkHud.App/DBDPerkHud.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

## Конфигурация

- `%APPDATA%\DBDPerkHud\config.json` — настройки.
- `%APPDATA%\DBDPerkHud\profiles.json` — профили калибровки.
- `%APPDATA%\DBDPerkHud\icons\` — пак иконок (manifest.json + PNG).
- `%LOCALAPPDATA%\DBDPerkHud\logs\` — логи.

## Горячие клавиши (по умолчанию)

| Клавиша | Действие |
|---|---|
| `Ctrl+Alt+F8` | Мастер калибровки |
| `Ctrl+Alt+F9` | Показать / скрыть панель |
| `Ctrl+Alt+F10` | Очистить панель |

Не используются Tab, WASD и F-клавиши без модификаторов.

## Лицензия

MIT. Иконки и изображения принадлежат Behaviour Interactive; проект некоммерческий.