#nullable enable

namespace DBDPerkHud.App;

partial class MainForm
{
    private System.ComponentModel.IContainer? components;

    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(656, 860);
        MinimumSize = new Size(640, 700);
        MaximumSize = new Size(760, 1600);
        AutoScroll = true;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        Text = "DBD Perk HUD";
        ShowInTaskbar = false;
        BackColor = Color.FromArgb(28, 28, 36);
        ForeColor = Color.FromArgb(235, 235, 242);
        Font = new Font("Segoe UI", 10f);
    }
}