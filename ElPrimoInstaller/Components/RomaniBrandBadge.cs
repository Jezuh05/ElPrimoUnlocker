using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ElPrimoInstaller.Components;

/// <summary>
/// Custom-painted badge displaying the Romani flag (sky blue, earth green, and 16-spoke red chakra wheel).
/// </summary>
internal sealed class RomaniBrandBadge : Control
{
    private static readonly Color SkyBlue = Color.FromArgb(0x00, 0x78, 0xD7);
    private static readonly Color EarthGreen = Color.FromArgb(0x00, 0x9B, 0x3A);
    private static readonly Color ChakraRed = Color.FromArgb(0xDA, 0x12, 0x1A);

    private const int FlagWidth = 30;
    private const int FlagHeight = 19;

    internal RomaniBrandBadge()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        TabStop = false;
        Size = new Size(FlagWidth + 4, 22);
    }

    internal void UpdateBadgeText() => Invalidate();

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        bool dark = Program.DarkModeEnabled;

        Color bg = Parent?.BackColor ?? (dark ? Color.FromArgb(0x1E, 0x1E, 0x1E) : SystemColors.Control);
        using (SolidBrush clearBrush = new(bg))
            g.FillRectangle(clearBrush, ClientRectangle);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        int flagX = (Width - FlagWidth) / 2;
        int flagY = (Height - FlagHeight) / 2;
        RectangleF topBand = new(flagX, flagY, FlagWidth, FlagHeight / 2f + 0.5f);
        RectangleF bottomBand = new(flagX, flagY + FlagHeight / 2f, FlagWidth, FlagHeight / 2f);

        using (SolidBrush blueBrush = new(SkyBlue))
            g.FillRectangle(blueBrush, topBand);
        using (SolidBrush greenBrush = new(EarthGreen))
            g.FillRectangle(greenBrush, bottomBand);

        // 16-spoke red chakra cartwheel at the center of the flag
        float cx = flagX + FlagWidth / 2f;
        float cy = flagY + FlagHeight / 2f;
        float radius = 5.8f;

        using (Pen spokePen = new(ChakraRed, 0.9f))
        {
            for (int i = 0; i < 8; i++)
            {
                double angle = i * Math.PI / 8.0;
                float dx = (float)(Math.Cos(angle) * radius);
                float dy = (float)(Math.Sin(angle) * radius);
                g.DrawLine(spokePen, cx - dx, cy - dy, cx + dx, cy + dy);
            }
        }

        using (Pen rimPen = new(ChakraRed, 1.4f))
            g.DrawEllipse(rimPen, cx - radius, cy - radius, radius * 2f, radius * 2f);

        using (SolidBrush hubBrush = new(ChakraRed))
            g.FillEllipse(hubBrush, cx - 1.5f, cy - 1.5f, 3.0f, 3.0f);

        Color borderColor = dark ? Color.FromArgb(0x5A, 0x5A, 0x5E) : Color.FromArgb(0x9A, 0x9A, 0x9A);
        using (Pen borderPen = new(borderColor, 1f))
            g.DrawRectangle(borderPen, flagX, flagY, FlagWidth, FlagHeight);
    }
}
