using DBDPerkHud.Core.Calibration;
using DBDPerkHud.Core.Capture;
using DBDPerkHud.Core.Detector;
using DBDPerkHud.Core.Recognition;
using DBDPerkHud.Core.State;

namespace DBDPerkHud.Core.Live;

/// <summary>
/// Фоновый цикл: пока есть профиль, периодически снимает монитор целиком (минимальная версия),
/// детектит открытый scoreboard по ROI, распознаёт перки и отдаёт снимок в MatchStateMachine.
/// Оверлеем не владеет — только кладёт снимки; слушатель (App) рисует панель.
///
/// Упрощение MVP: снимаем весь монитор, ридер работает в абсолютных координатах профиля.
/// Оптимизация «ROI только для детектора» оставлена на будущее (v2).
/// </summary>
public sealed class LiveSession : IDisposable
{
    private readonly object _lock = new();
    private readonly CalibrationProfile _profile;
    private readonly MatchStateMachine _machine;
    private readonly ScoreboardDetector _detector;
    private readonly ScoreboardReader _reader;
    private readonly int _intervalMs;
    private readonly string _monitorDevice;
    private readonly int _screenW, _screenH;

    private ScreenCapture? _capture;
    private System.Threading.Timer? _timer;
    private bool _disposed;

    /// <summary>Снимок распознан и принят автоматом.</summary>
    public event Action<MatchSnapshot>? SnapshotAccepted;
    /// <summary>Состояние автомата изменилось.</summary>
    public event Action<MatchState, MatchSnapshot?>? StateChanged;

    public CalibrationProfile Profile => _profile;

    public LiveSession(CalibrationProfile profile, string monitorDevice, int screenW, int screenH,
        MatchStateMachine machine, IconGallery gallery,
        ScoreboardDetector? detector = null, ScoreboardReader? reader = null,
        int intervalMs = 250)
    {
        _profile = profile;
        _monitorDevice = monitorDevice;
        _screenW = screenW;
        _screenH = screenH;
        _machine = machine;
        _intervalMs = intervalMs;

        _detector = detector ?? new ScoreboardDetector(_profile);
        _reader = reader ?? new ScoreboardReader(_profile, new PerkRecognizer(gallery));

        _machine.StateChanged += OnStateChanged;
    }

    /// <summary>Запускает цикл. Безопасно вызывать повторно.</summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_timer != null) return;
            try
            {
                // Снимаем монитор целиком (MVP); ридер работает в абсолютных координатах профиля.
                _capture = new ScreenCapture(0, 0, _screenW, _screenH, _monitorDevice);
            }
            catch (Exception)
            {
                _capture = null;
            }
            _timer = new System.Threading.Timer(OnTick, null, 0, _intervalMs);
        }
    }

    public void Stop()
    {
        lock (_lock)
        {
            _timer?.Dispose();
            _timer = null;
            _capture?.Dispose();
            _capture = null;
        }
    }

    private void OnTick(object? state)
    {
        if (_disposed) return;
        ScreenCapture? capture;
        lock (_lock) capture = _capture;
        if (capture == null) return;

        byte[]? bgra = capture.Grab();
        if (bgra == null) return;

        int w = capture.Width, h = capture.Height;
        var det = _detector.Check(bgra, w, h);
        if (!det.IsOpen)
            return;

        // Гистерезис в детекторе уже даёт «дважды подряд открыт» → читаем снимок.
        var snap = _reader.Read(bgra, w, h);
        if (snap is null)
            return; // fail closed: сетка не сошлась — не обновляем

        if (_machine.TryAccept(snap))
            SnapshotAccepted?.Invoke(snap);
    }

    private void OnStateChanged(MatchState s, MatchSnapshot? snap)
    {
        StateChanged?.Invoke(s, snap);
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }
}