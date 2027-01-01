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
    private static readonly Color TText = Color.FromArgb(243, 243, 247);
    private static readonly Color TDim = Color.FromArgb(140, 140, 156);
    private static readonly Color TAccent = Color.FromArgb(224, 58, 58);
    private static readonly Color TInputBg = Color.FromArgb(28, 28, 38);

    public readonly TableLayoutPanel Root = new()
    {
        ColumnCount = 2,
        RowCount = 0,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        // Два столбца по 290 (ячейка 286 + отступы 2+2): 580 = внутренняя ширина карточки.
        Width = 580,
        Margin = new Padding(0, 2, 0, 2),
    };

    // Подложка.
    public readonly CheckBox BackdropEnabled = new NeonCheckBox();
    public readonly Button BackdropColorBtn = new NeonButton();
    public readonly FocusWheel BackdropAlpha = NewWheel(0, 100, 1);
    public readonly FocusWheel Padding = NewWheel(0, 200, 1);
    public readonly FocusWheel CornerRadius = NewWheel(0, 300, 1);

    // Обводка.
    public readonly CheckBox BorderEnabled = new NeonCheckBox();
    public readonly WheelBox BorderStyle = new();
    public readonly FocusWheel BorderWidth = NewWheel(1, 60, 1);
    public readonly Button BorderColorBtn = new NeonButton();
    public readonly FocusWheel BorderAlpha = NewWheel(0, 100, 1);
    public readonly FocusWheel BorderOutset = NewWheel(0, 200, 1);

    // Тень.
    public readonly CheckBox ShadowEnabled = new NeonCheckBox();
    public readonly Button ShadowColorBtn = new NeonButton();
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
    /// Настройки сгруппированы по смыслу: каждый блок («Подложка», «Обводка», «Тень»,
    /// «Наложение») начинается заголовком на всю ширину, а его поля идут парами по столбцам
    /// (включение + цвет, размеры, прозрачность и т.д.). Раньше 18 ячеек шли одним потоком
    /// на два столбца, и поля разных блоков перемешивались — непонятно, что к чему относится.</summary>
    public void Build()
    {
        Root.Controls.Clear();
        Root.ColumnStyles.Clear();
        Root.RowStyles.Clear();
        Root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        Root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        int row = 0;
        void Group(string title)
        {
            var lbl = new Label
            {
                Text = title,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.BottomLeft,
                ForeColor = TAccent,
                Font = new Font("Segoe UI Semibold", 9.75f),
                Margin = new Padding(2, row == 0 ? 0 : 10, 2, 2),
            };
            AddRow(row, row == 0 ? 26 : 36);
            Root.Controls.Add(lbl, 0, row);
            Root.SetColumnSpan(lbl, 2);
            row++;
        }
        void Pair(Control? left, Control? right)
        {
            AddRow(row, 38);
            if (left != null) Root.Controls.Add(left, 0, row);
            if (right != null) Root.Controls.Add(right, 1, row);
            row++;
        }

        // --- Подложка
        Group(Loc.T("Подложка"));
        Pair(FieldRow(Loc.T("Включить:"), Toggle(BackdropEnabled)),
             ColorRow(Loc.T("Цвет:"), BackdropColorBtn, BackdropEnabled));
        Pair(FieldRow(Loc.T("Непрозрачность, %:"), BackdropAlpha),
             FieldRow(Loc.T("Отступ:"), Padding));
        Pair(FieldRow(Loc.T("Скругление:"), CornerRadius), null);

        // --- Обводка
        Group(Loc.T("Обводка"));
        Pair(FieldRow(Loc.T("Включить:"), Toggle(BorderEnabled)),
             ColorRow(Loc.T("Цвет:"), BorderColorBtn, BorderEnabled));
        Pair(FieldRow(Loc.T("Стиль:"), BorderStyle),
             FieldRow(Loc.T("Толщина:"), BorderWidth));
        Pair(FieldRow(Loc.T("Непрозрачность, %:"), BorderAlpha),
             FieldRow(Loc.T("Отступ рамки:"), BorderOutset));

        // --- Тень
        Group(Loc.T("Тень"));
        Pair(FieldRow(Loc.T("Включить:"), Toggle(ShadowEnabled)),
             ColorRow(Loc.T("Цвет:"), ShadowColorBtn, ShadowEnabled));
        Pair(FieldRow(Loc.T("Непрозрачность, %:"), ShadowAlpha),
             FieldRow(Loc.T("Размытие:"), ShadowBlur));
        Pair(FieldRow(Loc.T("Смещение X:"), ShadowOffsetX),
             FieldRow(Loc.T("Смещение Y:"), ShadowOffsetY));

        // --- Наложение
        Group(Loc.T("Наложение"));
        Pair(FieldRow(Loc.T("Режим:"), Blend), null);
    }

    /// <summary>Строка таблицы заданной высоты (индекс = строка Root).</summary>
    private void AddRow(int row, int height)
    {
        while (Root.RowStyles.Count <= row)
            Root.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        Root.RowStyles[row] = new RowStyle(SizeType.Absolute, height);
        Root.RowCount = Math.Max(Root.RowCount, row + 1);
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
        // Настоящий чекбокс (квадрат 16×16 у левого края колонки полей), без обёртки-поля:
        // раньше он попадал в FieldSkin.Wrap и выглядел как пустое поле ввода с крошечной галочкой.
        c.Text = "";
        c.AutoSize = false;
        c.Width = 44;
        c.Height = 30;
        c.CheckAlign = ContentAlignment.MiddleLeft;
        c.Anchor = AnchorStyles.Left;
        c.Margin = new Padding(12, 2, 0, 2);
        return c;
    }

    /// <summary>Строка цвета: подпись + цветной образец (кнопка 60×28). Отдельной точки-индикатора
    /// ●/○ больше нет — состояние группы показывает чекбокс «Включить:» в её первой строке;
    /// выключенная группа приглушает образец полупрозрачным затемнением.</summary>
    private Control ColorRow(string label, Button btn, CheckBox enable)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Height = 34,
            Width = 286,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(2, 2, 2, 2),
            Dock = DockStyle.Fill,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136));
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
        // Цветной образец выровнен по левому краю полей ввода (FieldSkin.Wrap даёт margin 12).
        btn.Margin = new Padding(12, 3, 0, 3);
        btn.Dock = DockStyle.None;
        btn.Anchor = AnchorStyles.Left;
        if (btn is NeonButton nb)
        {
            // Видимая рамка образца независимо от цвета заливки.
            nb.BorderColor = Color.FromArgb(70, 70, 90);
            nb.PaintOverlay = g =>
            {
                if (enable is { Checked: false })
                    using (var dim = new SolidBrush(Color.FromArgb(150, 20, 20, 28)))
                        g.FillRectangle(dim, 0, 0, nb.Width, nb.Height);
            };
        }
        btn.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { Color = btn.BackColor, FullOpen = true };
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                btn.BackColor = dlg.Color;
                OnChanged?.Invoke();
            }
        };
        if (enable != null)
            enable.CheckedChanged += (_, _) => btn.Invalidate();
        row.Controls.Add(btn, 1, 0);
        return row;
    }

    private static TableLayoutPanel FieldRow(string label, Control input)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = false,
            Height = 34,
            Width = 286,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(2, 2, 2, 2),
            Dock = DockStyle.Fill,
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136));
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
        // Чекбокс-переключатель рисуем как есть (без скруглённой обёртки поля ввода).
        row.Controls.Add(input is CheckBox ? input : FieldSkin.Wrap(input), 1, 0);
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