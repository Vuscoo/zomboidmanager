using DesignStandards;

namespace ZomboidManager;

public static class AppTheme
{
    public static readonly Color BackgroundDark = AppColors.BackgroundDark;
    public static readonly Color BackgroundPanel = AppColors.BackgroundPanel;
    public static readonly Color BackgroundInput = AppColors.BackgroundInput;
    public static readonly Color AccentPurple = AppColors.Accent;
    public static readonly Color AccentPurpleHover = AppColors.AccentHover;
    public static readonly Color AccentPurpleDark = AppColors.AccentDark;
    public static readonly Color TextPrimary = AppColors.TextPrimary;
    public static readonly Color TextSecondary = AppColors.TextSecondary;
    public static readonly Color SuccessGreen = AppColors.Success;
    public static readonly Color ErrorRed = AppColors.Error;
    public static readonly Color WarningYellow = AppColors.Warning;
    public static readonly Color BorderColor = AppColors.BorderColor;

    private static readonly Font UiFont = new("Segoe UI", 9.5f);
    private static readonly Font UiFontBold = new("Segoe UI", 9.5f, FontStyle.Bold);

    public static void StyleButton(Button btn)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.BackColor = AccentPurple;
        btn.ForeColor = TextPrimary;
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = AccentPurpleHover;
        btn.FlatAppearance.MouseDownBackColor = AccentPurpleDark;
        btn.Font = UiFont;
        btn.Cursor = Cursors.Hand;

        btn.MouseEnter -= OnButtonMouseEnter;
        btn.MouseLeave -= OnButtonMouseLeave;
        btn.MouseEnter += OnButtonMouseEnter;
        btn.MouseLeave += OnButtonMouseLeave;
    }

    public static void StyleTextBox(TextBox tb)
    {
        tb.BackColor = BackgroundInput;
        tb.ForeColor = TextPrimary;
        tb.BorderStyle = BorderStyle.FixedSingle;
        tb.Font = UiFont;
    }

    public static void StyleGroupBox(GroupBox gb)
    {
        gb.ForeColor = TextPrimary;
        gb.Font = UiFontBold;
    }

    public static void StyleLabel(Label lbl, bool secondary = false)
    {
        lbl.ForeColor = secondary ? TextSecondary : TextPrimary;
        lbl.Font = UiFont;
    }

    private static void OnButtonMouseEnter(object? sender, EventArgs e)
    {
        if (sender is Button btn)
            btn.BackColor = AccentPurpleHover;
    }

    private static void OnButtonMouseLeave(object? sender, EventArgs e)
    {
        if (sender is Button btn)
            btn.BackColor = AccentPurple;
    }
}
