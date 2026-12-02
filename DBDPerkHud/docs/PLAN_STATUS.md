# Статус реализации против CONCEPT_V2

> Дата: 2026-12-01. Сопоставление фактически собранного кода с планом CONCEPT_V2.md.
> Цель — честно зафиксировать, что сделано (MVP/каркас), что требует реальных кадров/паков,
> а что осталось за рамками текущей итерации.

## Итог: решение собрано и работает

Все 7 проектов собираются (Debug и Release), 0 ошибок, 0 предупреждений.
Проверено запуском всех исполняемых файлов (smoke-тесты) и функциональными тестами распознавания.

## Что реализовано (по разделам V2)

### Ядро (CONCEPT_V2 §4–5)
| Элемент | Статус | Комментарий |
|---|---|---|
| `.NET 10 LTS + WinForms` | ✅ | SDK 10.0.404, WinForms, ReadyToRun-публикация |
| `GameWatcher` через SetWinEventHook | ✅ | `Watcher/GameWatcher.cs`: фокус/утеря/закрытие игры, без таймеров |
| `Capture` BitBlt ROI | ✅ | `Capture/ScreenCapture.cs`: постоянный DIB, монитор целиком (MVP) |
| `Calibration` 3 рамки + snap | ✅ | `Calibration/`: профиль, snap по проекциям, мастер `CalibrationWizardForm` |
| `Detector` якорь + плотность + гистерезис | ✅ | `Detector/ScoreboardDetector.cs`: NCC якоря, плотность 16 ячеек, 2 кадра |
| `Recognizer` dHash + NCC top-16 + порог/margin | ✅ | `Recognition/PerkRecognizer.cs`; margin считается между перками |
| `SnapshotStore` / автомат состояний | ✅ | `State/MatchStateMachine.cs`: Idle/Armed/Showing, правила очистки |
| `Overlay` layered-окно | ✅ | `Overlay/OverlayWindow.cs`: WS_EX_LAYERED\|TRANSPARENT\|NOACTIVATE\|TOOLWINDOW, UpdateLayeredWindow, свой поток |
| `LayerRenderer` PARGB | ✅ | `Overlay/LayerRenderer.cs`: GDI+ 32bppPArgb, скруглённый фон |
| Живой цикл | ✅ (каркас) | `Live/LiveSession.cs`: таймер 250 мс, снимок монитора, отдача в автомат |
| Настройки/трей/хоткеи | ✅ | `AppSettings`, `SettingsForm`, `HotKeyManager` (RegisterHotKey), автозапуск |
| Пак иконок: манифест + SHA-256 + подпись | ✅ | `Icons/IconPackVerifier`, `IconPackBuilder` (RSA подпись) |

### DBD Color (CONCEPT_V2 §6)
| Элемент | Статус | Комментарий |
|---|---|---|
| Tier 0 — ручной | ✅ (по умолчанию) | — |
| Tier 1 — гамма | ✅ (MVP) | `GammaTier1`: SetDeviceGammaRamp, сохранение/восстановление |
| Tier 2 — ReShade | ✅ (MVP) | `ReShadeTier2`: маппинг пресетов на установке, одна комбинация на загрузке |
| Определение карты | ⚠️ MVP-эвристика | `MapReader`: эвристика по плотности текста, без полноценного OCR |
| NVAPI | ⚠️ пробел | Есть гамма; NVAPI-профиль не реализован (план V2 §6.2 отмечает риск) |

### Метрики (CONCEPT_V2 §10)
| Метрика | Цель | Факт (синтетика) |
|---|---|---|
| top-1 на принятых слотах | ≥ 99% | **100%** (синтетика 4×3; требует перегенерации под 4×4) |
| missing (unknown/empty) | < 5% | 4,17% (намеренный `?` в тесте) |
| ложное принятие | < 0,5% | 0% |
| ложное срабатывание детектора | < 0,1/час | не замерено (нет реального матча) |
| p99 frametime | < +0,5 мс | не замерено |
| idle CPU | < 0,5% | не замерено (таймер спит вне игры) |
| RAM | < 100 МБ | не замерено |
| старт | < 1 с | smoke-тест: процесс жив сразу |

## Известные пробелы / что осталось

1. **Реальные кадры scoreboard.** Все метрики получены на синтетических PNG. Пороги
   (НСС 0.90, margin 0.05, плотность ячеек) надо перекалибровать на реальных кадрах DBD.
2. **Пак иконок.** Нужен реальный пак от сообщества (в exe ассетов нет, манифест+подпись готовы).
3. **Full OCR карты** (Windows.Media.Ocr / Tesseract) — сейчас эвристика; для Tier 2 это слабое
   место (уже отмечено в REVIEW R16).
4. **NVAPI-профиль** — не реализован (в плане — риск R6 таблицы).
5. **ROI вместо полного монитора** — снимаем целиком монитор (MVP); оптимизация ROI осталась.
6. **Live-проверка с реальным матчем** — не выполнялась (нужна игра и пак).
7. **WinEventHook GameClosed** — реализован и подключён (код есть, вызов события на destroy).

## Что важно для «белого» статуса (сверка с REVIEW)

- Нет инжекта, чтения памяти, хуков клавиатуры/мыши, модификации файлов игры в ядре ✅
- Синтетический ввод — только в отдельном DBDColor Tier 2 (ReShade), на экране загрузки ✅
- `RegisterHotKey` вместо low-level hook; Tab/WASD/F без модификаторов не используются ✅
- Калибровка вместо хардкод-координат; fail closed на не-4×4 ✅
- Пак иконок вне exe; подписанный манифест; загрузка вручную без фонового скачивания ✅
- WDA_EXCLUDEFROMCAPTURE — по умолчанию OFF ✅

## Как запустить

```
# ядро (портативная сборка)
dist\DBDPerkHud.exe

# оценка распознавания на синтетике
tools\EvalHarness\bin\x64\Debug\net10.0-windows\EvalHarness.exe --dir data\eval --icons data\eval_icons

# сборка пака иконок
tools\IconPackBuilder\bin\x64\Debug\net10.0-windows\IconPackBuilder.exe --in <png> --out <pack> [--sign-key key.pem]

# цвет (отдельный продукт)
DBDColor\bin\x64\Debug\net10.0-windows\DBDColor.exe help
```