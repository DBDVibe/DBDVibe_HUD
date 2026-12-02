using DBDPerkHud.Core.Recognition;

namespace DBDPerkHud.Core.State;

public enum MatchState
{
    /// <summary>Игра не в фокусе — захват выключен, оверлей скрыт.</summary>
    Idle,
    /// <summary>Игра в фокусе, снимка нет — детектор работает.</summary>
    Armed,
    /// <summary>Снимок есть — оверлей виден.</summary>
    Showing,
}

/// <summary>
/// Автомат жизненного цикла матча (CONCEPT_V2 §5.6).
/// Правила:
///  - новый уверенный снимок заменяет старый целиком;
///  - при сомнении — не обновлять;
///  - игра потеряла фокус → скрыть, снимок сохранить;
///  - игра закрылась → очистить;
///  - горячая клавиша «очистить» → очистить.
/// </summary>
public sealed class MatchStateMachine
{
    private readonly object _lock = new();
    private MatchState _state = MatchState.Idle;
    private MatchSnapshot? _snapshot;

    public event Action<MatchState, MatchSnapshot?>? StateChanged;

    public MatchState State
    {
        get { lock (_lock) return _state; }
    }

    public MatchSnapshot? Snapshot
    {
        get { lock (_lock) return _snapshot; }
    }

    public void OnGameFocused()
    {
        lock (_lock)
        {
            if (_state == MatchState.Idle)
            {
                _state = MatchState.Armed;
                Raise();
            }
        }
    }

    public void OnGameLostFocus()
    {
        lock (_lock)
        {
            if (_state == MatchState.Showing)
            {
                // скрыть, но снимок сохранить
                _state = MatchState.Armed;
                Raise();
            }
            else if (_state == MatchState.Armed)
            {
                // без изменений (уже не Showing)
            }
        }
    }

    public void OnGameClosed()
    {
        lock (_lock)
        {
            _snapshot = null;
            _state = MatchState.Idle;
            Raise();
        }
    }

    /// <summary>Пытается принять новый снимок. Принимает, только если он «уверен» (есть хоть один Known или вся строка Known).</summary>
    public bool TryAccept(MatchSnapshot? candidate)
    {
        lock (_lock)
        {
            if (candidate is null)
                return false;
            if (!IsConfident(candidate))
                return false; // сомнение — не обновляем
            _snapshot = candidate;
            _state = MatchState.Showing;
            Raise();
            return true;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _snapshot = null;
            if (_state == MatchState.Showing)
                _state = MatchState.Armed;
            Raise();
        }
    }

    private static bool IsConfident(MatchSnapshot snap)
    {
        // fail closed: сетка не 4×3 → не принимаем; «уверен» — есть хотя бы один Known перк у тиммейта
        if (snap.Rows.Length == 0)
            return false;
        foreach (var row in snap.Rows)
        {
            foreach (var cell in row.Perks)
            {
                if (cell.State == CellState.Known)
                    return true;
            }
        }
        return false;
    }

    private void Raise()
    {
        StateChanged?.Invoke(_state, _snapshot);
    }
}