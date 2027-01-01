using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace DBDVibeHud.App;

/// <summary>Числовое поле без родного спиннера: в тёмной теме стрелки NumericUpDown
/// рисуются светлым квадратом и портят вид. Ввод — только цифры, шаг — стрелками ↑/↓.</summary>
public sealed class NeonNumberBox : TextBox
{
    private int _value;
    private bool _syncing;

    public NeonNumberBox()
    {
        BorderStyle = BorderStyle.None;
        TextAlign = HorizontalAlignment.Left;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public int Minimum { get; set; } = int.MinValue;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public int Maximum { get; set; } = int.MaxValue;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public int Increment { get; set; } = 1;

    public event EventHandler? ValueChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [Browsable(false)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, Minimum, Maximum);
            if (clamped == _value && Text == clamped.ToString())
                return;
            _value = clamped;
            _syncing = true;
            Text = clamped.ToString();
            _syncing = false;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
            e.Handled = true;
        base.OnKeyPress(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Up)
        {
            Value = _value + Increment;
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Down)
        {
            Value = _value - Increment;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        if (_syncing)
            return;
        if (int.TryParse(Text, out int parsed) && parsed >= Minimum && parsed <= Maximum && parsed != _value)
        {
            _value = parsed;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnLeave(EventArgs e)
    {
        if (!int.TryParse(Text, out int parsed) || parsed < Minimum || parsed > Maximum)
        {
            _syncing = true;
            Text = _value.ToString();
            _syncing = false;
        }
        base.OnLeave(e);
    }
}
