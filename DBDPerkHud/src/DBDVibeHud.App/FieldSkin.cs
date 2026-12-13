using System.Drawing;
using System.Windows.Forms;

namespace DBDVibeHud.App;

/// <summary>Единый вид числовых полей: без родных стрелок, по центру скруглённой рамки.</summary>
public static class FieldSkin
{
    public static void Host(Control input, Panel host)
    {
        input.Margin = new Padding(0);
        if (input is NumericUpDown nud)
        {
            host.MinimumSize = new Size(0, 30);
            host.MaximumSize = new Size(0, 34);
            ApplyNumeric(nud);
            nud.BackColor = host.BackColor;
            nud.AutoSize = false;
            nud.Dock = DockStyle.None;
            // Родные стрелки NumericUpDown в тёмной теме рисуются белым квадратом — закрываем их.
            var cover = new Panel { BackColor = host.BackColor, TabStop = false };
            void Center()
            {
                int w = Math.Max(20, host.ClientSize.Width - host.Padding.Horizontal);
                int h = Math.Max(12, nud.Height - 2);
                int y = Math.Max(0, (host.ClientSize.Height - h) / 2);
                nud.SetBounds(host.Padding.Left, Math.Max(0, (host.ClientSize.Height - nud.Height) / 2), w, nud.Height);
                cover.SetBounds(host.Padding.Left + w - 16, y, 16, h);
                cover.BringToFront();
            }
            host.Resize += (_, _) => Center();
            host.Layout += (_, _) => Center();
            host.Controls.Add(cover);
            host.Controls.Add(nud);
            Center();
            return;
        }
        input.Dock = DockStyle.Fill;
        host.Controls.Add(input);
    }

    public static void ApplyNumeric(NumericUpDown nud)
    {
        nud.BorderStyle = BorderStyle.None;
        nud.BackColor = Color.FromArgb(26, 26, 36);
        nud.ForeColor = Color.FromArgb(243, 243, 247);
        nud.TextAlign = HorizontalAlignment.Left;

        void HideButtons()
        {
            foreach (Control ch in nud.Controls)
            {
                // Всё, кроме самого поля ввода (UpDownEdit), — родные стрелки: убираем.
                if (ch is not TextBoxBase)
                {
                    ch.Visible = false;
                    ch.Width = 0;
                    ch.Height = 0;
                }
            }
        }

        HideButtons();
        nud.HandleCreated += (_, _) => HideButtons();
    }
}
