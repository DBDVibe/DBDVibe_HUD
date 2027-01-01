using System.Drawing;
using System.Windows.Forms;

namespace DBDVibeHud.App;

/// <summary>Единый вид числовых полей: скруглённая рамка, свой спиннер ▲/▼,
/// родные стрелки NumericUpDown скрыты (в тёмной теме они рисуются светлым квадратом).</summary>
public static class FieldSkin
{
    private static readonly Color InputBg = Color.FromArgb(26, 26, 36);
    private static readonly Color BorderColor = Color.FromArgb(58, 58, 74);

    public static void Host(Control input, Panel host)
    {
        input.Margin = new Padding(0);
        input.Dock = DockStyle.Fill;
        host.Controls.Add(input);
    }

    public static void ApplyNumeric(NumericUpDown nud)
    {
        nud.BorderStyle = BorderStyle.None;
        nud.BackColor = InputBg;
        nud.ForeColor = Color.FromArgb(243, 243, 247);
        nud.TextAlign = HorizontalAlignment.Left;
        HideNativeSpinner(nud);
    }

    /// <summary>Прячет родные UpDownButtons: их нельзя перекрасить, они всегда светлые.</summary>
    private static void HideNativeSpinner(NumericUpDown nud)
    {
        void Apply()
        {
            foreach (Control ch in nud.Controls)
            {
                if (ch is TextBoxBase edit)
                {
                    edit.BackColor = InputBg;
                    edit.ForeColor = Color.FromArgb(243, 243, 247);
                }
                else
                {
                    ch.Visible = false;
                    ch.Width = 0;
                    ch.Height = 0;
                }
            }
        }

        Apply();
        nud.HandleCreated += (_, _) => Apply();
        nud.SizeChanged += (_, _) => Apply();
    }

    /// <summary>Скруглённая «коробка» вокруг поля: фон, рамка и спиннер ▲/▼ у числовых полей.</summary>
    public static Panel Wrap(Control input)
    {
        // NeonCombo рисует свою скруглённую рамку сам — обёртка дала бы двойной контур.
        if (input is NeonCombo)
        {
            var comboHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = InputBg,
                Margin = new Padding(12, 3, 0, 3),
                Padding = new Padding(0),
            };
            input.Dock = DockStyle.Fill;
            comboHost.Controls.Add(input);
            return comboHost;
        }

        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = InputBg,
            Margin = new Padding(12, 3, 0, 3),
            Padding = new Padding(8, 3, 8, 3),
        };
        host.Paint += (_, e) =>
        {
            if (host.Width <= 0 || host.Height <= 0) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Theme.FillRectExact(g, host.Parent?.BackColor ?? Color.FromArgb(20, 20, 28), host.ClientRectangle);
            using var path = NeonButton.RoundPath(host.Width, host.Height, 6);
            using var ring = NeonButton.RingPath(host.Width, host.Height, 6);
            using (var fill = new SolidBrush(InputBg))
                g.FillPath(fill, path);
            using var bp = new SolidBrush(BorderColor);
            g.FillPath(bp, ring);
        };

        if (input is NumericUpDown nud)
        {
            ApplyNumeric(nud);
            nud.AutoSize = false;
            nud.Dock = DockStyle.None;

            var spin = new NeonStepSpinner { Width = 18 };
            spin.Up += (_, _) => nud.Value = Math.Min(nud.Maximum, nud.Value + SafeIncrement(nud));
            spin.Down += (_, _) => nud.Value = Math.Max(nud.Minimum, nud.Value - SafeIncrement(nud));
            host.Controls.Add(nud);
            host.Controls.Add(spin);
            // Спиннер рисуется ПОВЕРХ родных кнопок NumericUpDown: их нельзя перекрасить,
            // поэтому просто закрываем их своим контролом.
            spin.BringToFront();

            void Layout()
            {
                int right = host.ClientSize.Width - 4;
                int nudW = Math.Max(24, right - host.Padding.Left);
                nud.SetBounds(host.Padding.Left,
                    Math.Max(0, (host.ClientSize.Height - nud.Height) / 2), nudW, nud.Height);
                // Спиннер перекрывает всю высоту поля (от 2 до H-2), а не только 4..H-4:
                // верхняя/нижняя полосы над стрелками тоже перерисовываются его кистью.
                spin.SetBounds(right - spin.Width, 2, spin.Width, Math.Max(14, host.ClientSize.Height - 4));
                spin.BringToFront();
            }

            host.Resize += (_, _) => Layout();
            host.Layout += (_, _) => Layout();
            Layout();
            return host;
        }

        if (input is TextBoxBase tb) tb.BorderStyle = BorderStyle.None;
        Host(input, host);
        return host;
    }

    private static decimal SafeIncrement(NumericUpDown nud) =>
        nud.Increment > 0 ? nud.Increment : 1m;
}
