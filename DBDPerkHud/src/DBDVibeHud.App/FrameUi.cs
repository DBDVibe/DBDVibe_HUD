using System.Drawing;
using System.Windows.Forms;

namespace DBDVibeHud.App;

/// <summary>
/// UI-контейнер секции «Рамка» в редакторе: чекбоксы, поля, кнопки цвета.
/// Держит ссылки на контролы и умеет загружать/применять FrameStyle.
/// </summary>
public sealed class FrameUi
{
    // Цвета темы редактора (дублируются из LayoutEditorForm.Theme, чтобы FrameUi был отдельным
    // файлом и не зависел от вложенного private-класса).
    private static readonly Color TText = Color.FromArgb(235, 235, 242);
    private static readonly Color TDim = Color.FromArgb(160, 160, 180);
    private static readonly Color TAccent = Color.FromArgb(110, 145, 255);
    private static readonly Color TInputBg = Color.FromArgb(46, 46, 60);

    public readonly TableLayoutPanel Root = new()
    {
        ColumnCount = 2,
        RowCount = 0,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Width = 548,
        Margin = new Padding(0, 2, 0, 2),
    };

    // Подложка.
    public readonly CheckBox BackdropEnabled = new() { Text = "", AutoSize = true };
    public readonly Button BackdropColorBtn = SmallButton("", primary: false);
    public readonly FocusWheel BackdropAlpha = NewWheel(0, 100, 1);
    public readonly FocusWheel Padding = NewWheel(0, 200, 1);
    public readonly FocusWheel CornerRadius = NewWheel(0, 300, 1);

    // Обводка.
    public readonly CheckBox BorderEnabled = new() { Text = "", AutoSize = true };
    public readonly WheelBox BorderStyle = new();
    public readonly FocusWheel BorderWidth = NewWheel(1, 60, 1);
    public readonly Button BorderColorBtn = SmallButton("", primary: false);
    public readonly FocusWheel BorderAlpha = NewWheel(0, 100, 1);
    public readonly FocusWheel BorderOutset = NewWheel(0, 200, 1);

    // Тень.
    public readonly CheckBox ShadowEnabled = new() { Text = "", AutoSize = true };
    public readonly Button ShadowColorBtn = SmallButton("", primary: false);
    public readonly FocusWheel ShadowAlpha = NewWheel(0, 100, 1);
    public readonly FocusWheel ShadowOffsetX = NewWheel(-300, 300, 1);
    public readonly FocusWheel ShadowOffsetY = NewWheel(-300, 300, 1);
    public readonly FocusWheel ShadowBlur = NewWheel(0, 200, 1);

    // Наложение.
    public readonly WheelBox Blend = new();

    public FrameUi()
    {
        BorderStyle.Items.AddRange(DBDVibeHud.App.BorderStyleKind.Names.Select(n => (object)Loc.T(n)).ToArray());
        Blend.Items.AddRange(DBDVibeHud.App.BlendKind.Names.Select(n => (object)Loc.T(n)).ToArray());
        Wire();
    }

    // Флаг на время Load: иначе установка значений контролов из модели
    // стреляла бы OnChanged и записывала промежуточные значения обратно в объект.
    private bool _loading;

    /// <summary>Подписывает ВСЕ поля секции на OnChanged. Без этого правки в модели
    /// не сохранялись: значения оставались только в контролах и «сбрасывались» при переключении.</summary>
    private void Wire()
    {
        foreach (var c in new Control[]
                 {
                     BackdropEnabled, BackdropAlpha, Padding, CornerRadius,
                     BorderEnabled, BorderStyle, BorderWidth, BorderAlpha, BorderOutset,
                     ShadowEnabled, ShadowAlpha, ShadowOffsetX, ShadowOffsetY, ShadowBlur,
                     Blend,
                 })
        {
            switch (c)
            {
                case CheckBox ch:
                    ch.CheckedChanged += (_, _) => RaiseChanged();
                    break;
                case NumericUpDown num:
                    num.ValueChanged += (_, _) => RaiseChanged();
                    break;
                case ComboBox cb:
                    cb.SelectedIndexChanged += (_, _) => RaiseChanged();
                    break;
            }
        }
    }

    private void RaiseChanged()
    {
        if (!_loading)
            OnChanged?.Invoke();
    }

    /// <summary>Альфа 0..255 → проценты 0..100 (255 — полностью непрозрачно).</summary>
    private static int AlphaToPercent(int a) => Math.Clamp((int)Math.Round(a * 100f / 255f), 0, 100);

    /// <summary>Проценты 0..100 → альфа 0..255.</summary>
    private static int PercentToAlpha(int p) => Math.Clamp((int)Math.Round(p * 255f / 100f), 0, 255);

    /// <summary>Строит секцию (панель) в переданный родительский контейнер. Вызывается один раз.
    /// Параметры раскладываются в 2 столбца (по два поля в ряду), а не единым списком.</summary>
    public void Build()
    {
        Root.Controls.Clear();
        Root.ColumnStyles.Clear();
        Root.RowStyles.Clear();
        Root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        Root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        AddCell(0, FieldRow(Loc.T("Подложка:"), Toggle(BackdropEnabled)));
        AddCell(1, ColorRow(Loc.T("Цвет подложки:"), BackdropColorBtn, BackdropEnabled));
        AddCell(2, FieldRow(Loc.T("Непрозрачность, %:"), BackdropAlpha));
        AddCell(3, FieldRow(Loc.T("Отступ:"), Padding));
        AddCell(4, FieldRow(Loc.T("Скругление:"), CornerRadius));

        AddCell(5, FieldRow(Loc.T("Обводка:"), Toggle(BorderEnabled)));
        AddCell(6, ColorRow(Loc.T("Цвет обводки:"), BorderColorBtn, BorderEnabled));
        AddCell(7, FieldRow(Loc.T("Стиль:"), BorderStyle));
        AddCell(8, FieldRow(Loc.T("Толщина:"), BorderWidth));
        AddCell(9, FieldRow(Loc.T("Непрозрачность, %:"), BorderAlpha));
        AddCell(10, FieldRow(Loc.T("Отступ рамки:"), BorderOutset));

        AddCell(11, FieldRow(Loc.T("Тень:"), Toggle(ShadowEnabled)));
        AddCell(12, ColorRow(Loc.T("Цвет тени:"), ShadowColorBtn, ShadowEnabled));
        AddCell(13, FieldRow(Loc.T("Непрозрачность, %:"), ShadowAlpha));
        AddCell(14, FieldRow(Loc.T("Смещение X:"), ShadowOffsetX));
        AddCell(15, FieldRow(Loc.T("Смещение Y:"), ShadowOffsetY));
        AddCell(16, FieldRow(Loc.T("Размытие:"), ShadowBlur));

        AddCell(17, FieldRow(Loc.T("Наложение:"), Blend));
    }

    /// <summary>Кладёт ячейку в таблицу по порядковому индексу (колонка = i % 2, строка = i / 2).</summary>
    private void AddCell(int index, Control cell)
    {
        int r = index / 2;
        int c = index % 2;
        while (Root.RowStyles.Count <= r)
            Root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        Root.RowCount = Math.Max(Root.RowCount, r + 1);
        Root.Controls.Add(cell, c, r);
    }

    /// <summary>Заполняет контролы из стиля.</summary>
    public void Load(FrameStyle s)
    {
        _loading = true;
        try
        {
            BackdropEnabled.Checked = s.BackdropEnabled;
            BackdropColorBtn.BackColor = s.BackdropColor;
            BackdropAlpha.Value = AlphaToPercent(s.BackdropAlpha);
            Padding.Value = s.Padding;
            CornerRadius.Value = s.CornerRadius;

            BorderEnabled.Checked = s.BorderEnabled;
            BorderColorBtn.BackColor = s.BorderColor;
            BorderStyle.SelectedIndex = Math.Clamp(s.BorderStyle, 0, DBDVibeHud.App.BorderStyleKind.Names.Length - 1);
            BorderWidth.Value = Math.Clamp(s.BorderWidth, 1, 60);
            BorderAlpha.Value = AlphaToPercent(s.BorderAlpha);
            BorderOutset.Value = s.BorderOutset;

            ShadowEnabled.Checked = s.ShadowEnabled;
            ShadowColorBtn.BackColor = s.ShadowColor;
            ShadowAlpha.Value = AlphaToPercent(s.ShadowAlpha);
            ShadowOffsetX.Value = s.ShadowOffsetX;
            ShadowOffsetY.Value = s.ShadowOffsetY;
            ShadowBlur.Value = s.ShadowBlur;

            Blend.SelectedIndex = s.Blend == DBDVibeHud.App.BlendKind.Multiply ? 1 : 0;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Применяет значения контролов к стилю.</summary>
    public void Apply(FrameStyle s)
    {
        s.BackdropEnabled = BackdropEnabled.Checked;
        s.BackdropColorArgb = BackdropColorBtn.BackColor.ToArgb();
        s.BackdropAlpha = PercentToAlpha((int)BackdropAlpha.Value);
        s.Padding = (int)Padding.Value;
        s.CornerRadius = (int)CornerRadius.Value;

        s.BorderEnabled = BorderEnabled.Checked;
        s.BorderColorArgb = BorderColorBtn.BackColor.ToArgb();
        s.BorderStyle = Math.Max(0, BorderStyle.SelectedIndex);
        s.BorderWidth = (int)BorderWidth.Value;
        s.BorderAlpha = PercentToAlpha((int)BorderAlpha.Value);
        s.BorderOutset = (int)BorderOutset.Value;

        s.ShadowEnabled = ShadowEnabled.Checked;
        s.ShadowColorArgb = ShadowColorBtn.BackColor.ToArgb();
        s.ShadowAlpha = PercentToAlpha((int)ShadowAlpha.Value);
        s.ShadowOffsetX = (int)ShadowOffsetX.Value;
        s.ShadowOffsetY = (int)ShadowOffsetY.Value;
        s.ShadowBlur = (int)ShadowBlur.Value;

        s.Blend = Blend.SelectedIndex == 1 ? DBDVibeHud.App.BlendKind.Multiply : DBDVibeHud.App.BlendKind.SourceOver;
    }

    private static CheckBox Toggle(CheckBox c)
    {
        c.Text = "";
        c.Width = 40;
        c.CheckAlign = ContentAlignment.MiddleLeft;
        return c;
    }

    private Control ColorRow(string label, Button btn, CheckBox enable)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Height = 34,
            Width = 264,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(2, 2, 2, 2),
            Dock = DockStyle.Fill,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(new Label
        {
            Text = label,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = TText,
            Margin = new Padding(0),
        }, 0, 0);
        btn.Width = 60;
        btn.Height = 28;
        btn.Text = "";
        btn.Cursor = Cursors.Hand;
        btn.FlatStyle = FlatStyle.Flat;
        btn.Margin = new Padding(0, 1, 4, 0);
        btn.Dock = DockStyle.Fill;
        btn.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { Color = btn.BackColor, FullOpen = true };
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                btn.BackColor = dlg.Color;
                OnChanged?.Invoke();
            }
        };
        row.Controls.Add(btn, 1, 0);
        var lbl = new Label
        {
            Text = enable?.Checked == true ? "●" : "○",
            AutoSize = true,
            ForeColor = TDim,
            Margin = new Padding(0, 6, 0, 0),
            Anchor = AnchorStyles.Left,
        };
        if (enable != null)
        {
            enable.CheckedChanged += (_, _) => lbl.Text = enable.Checked ? "●" : "○";
        }
        row.Controls.Add(lbl, 2, 0);
        return row;
    }

    private static TableLayoutPanel FieldRow(string label, Control input)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Height = 34,
            Width = 264,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(2, 2, 2, 2),
            Dock = DockStyle.Fill,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(new Label
        {
            Text = label,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = TText,
            Margin = new Padding(0),
        }, 0, 0);
        input.Dock = DockStyle.Left;
        input.Anchor = AnchorStyles.Left;
        row.Controls.Add(input, 1, 0);
        return row;
    }

    private static Button SmallButton(string text, bool primary)
    {
        var b = new Button
        {
            Text = text,
            Height = 34,
            AutoSize = false,
            Width = primary ? 150 : 130,
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? TAccent : TInputBg,
            ForeColor = primary ? Color.White : TText,
            Margin = new Padding(0, 0, 6, 4),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = primary ? TAccent : Color.FromArgb(70, 70, 90);
        return b;
    }

    private static FocusWheel NewWheel(int min, int max, int inc)
    {
        var w = new FocusWheel { Minimum = min, Maximum = max, Increment = inc, Width = 90, Height = 28 };
        w.BackColor = TInputBg;
        w.ForeColor = TText;
        return w;
    }

    /// <summary>Событие изменения любого контрола секции.</summary>
    public event Action? OnChanged;
}