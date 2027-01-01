using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Skrinshoter.Core;

namespace Skrinshoter.Forms;

/// <summary>
/// Всплывающая подсказка с размером шрифта из настроек. В .NET Framework
/// у стандартного ToolTip нет свойства Font, поэтому подсказка рисуется сама.
/// </summary>
public sealed class UiToolTip : IDisposable
{
    private readonly ToolTip _tip = new() { OwnerDraw = true };
    private readonly Dictionary<Control, string> _texts = new();
    private string _manualText = "";

    public UiToolTip()
    {
        _tip.Popup += OnPopup;
        _tip.Draw += OnDraw;
    }

    public void SetToolTip(Control control, string text)
    {
        _texts[control] = text ?? "";
        _tip.SetToolTip(control, text ?? "");
    }

    public void Show(string text, IWin32Window window, int x, int y, int duration)
    {
        _manualText = text ?? "";
        _tip.Show(_manualText, window, x, y, duration);
    }

    public void Show(string text, IWin32Window window, Point location)
    {
        _manualText = text ?? "";
        _tip.Show(_manualText, window, location);
    }

    public void Hide(IWin32Window window)
    {
        _tip.Hide(window);
    }

    private void OnPopup(object? sender, PopupEventArgs e)
    {
        using Font font = UiFonts.Tooltip();
        string text = e.AssociatedControl != null && _texts.TryGetValue(e.AssociatedControl, out string? mapped)
            ? mapped
            : _manualText;

        Size size = TextRenderer.MeasureText(
            string.IsNullOrEmpty(text) ? " " : text,
            font,
            new Size(UiFonts.S(600), int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        e.ToolTipSize = new Size(size.Width + UiFonts.S(12), size.Height + UiFonts.S(8));
    }

    private void OnDraw(object? sender, DrawToolTipEventArgs e)
    {
        using Font font = UiFonts.Tooltip();
        using (var back = new SolidBrush(SystemColors.Info))
        {
            e.Graphics.FillRectangle(back, e.Bounds);
        }

        using (var border = new Pen(SystemColors.ControlDark))
        {
            e.Graphics.DrawRectangle(border, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
        }

        Rectangle textRect = Rectangle.Inflate(e.Bounds, -UiFonts.S(6), -UiFonts.S(4));
        TextRenderer.DrawText(e.Graphics, e.ToolTipText, font, textRect, SystemColors.InfoText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }

    public void Dispose()
    {
        _tip.Dispose();
    }
}
