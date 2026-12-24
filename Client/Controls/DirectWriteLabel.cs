using System;
using System.Drawing;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Numerics;
using Vortice.Mathematics;
using Color = System.Drawing.Color;
using Size = System.Drawing.Size;
using D2D = Vortice.Direct2D1;
using DW = Vortice.DirectWrite;
using WIC = Vortice.WIC;

namespace Client.Controls
{
    // Labels are built on the UI thread. Share only device-independent factories.
    internal static class DirectWriteLabel
    {
        private static DW.IDWriteFactory write;
        private static D2D.ID2D1Factory draw;
        private static WIC.IWICImagingFactory imaging;
        private static bool unavailable;

        // Only the first two fields of the 60-byte Win32 TEXTMETRICW are needed.
        [StructLayout(LayoutKind.Sequential, Size = 60)]
        private struct TextMetrics
        {
            public int Height;
            public int Ascent;
        }

        [DllImport("gdi32.dll", ExactSpelling = true)]
        private static extern bool GetTextMetricsW(IntPtr dc, out TextMetrics metrics);

        private static readonly Dictionary<(string, float, FontStyle, byte), TextMetrics> lineMetrics = new();

        private static TextMetrics GetOriginalMetrics(Font font)
        {
            var key = (font.Name, font.Size, font.Style, font.GdiCharSet);
            if (lineMetrics.TryGetValue(key, out var metrics)) return metrics;

            // Match the memory DC used by TextRenderer, once per pixel font.
            using var bitmap = new Bitmap(1, 1);
            using var graphics = Graphics.FromImage(bitmap);
            IntPtr dc = graphics.GetHdc();
            try
            {
                // WinForms rounds the pixel em size up when creating its HFONT.
                using var pixelFont = new Font(font.FontFamily, MathF.Ceiling(font.Size), font.Style,
                    GraphicsUnit.Pixel, font.GdiCharSet, font.GdiVerticalFont);
                IntPtr handle = pixelFont.ToHfont();
                try
                {
                    IntPtr old = TargetForm.SelectObject(dc, handle);
                    if (old == IntPtr.Zero) return default;
                    try
                    {
                        if (GetTextMetricsW(dc, out metrics))
                            lineMetrics[key] = metrics;
                    }
                    finally { TargetForm.SelectObject(dc, old); }
                }
                finally { TargetForm.DeleteObject(handle); }
            }
            finally { graphics.ReleaseHdc(dc); }
            return metrics;
        }

        internal static void Shutdown()
        {
            lineMetrics.Clear();
            imaging?.Dispose();
            draw?.Dispose();
            write?.Dispose();
            imaging = null;
            draw = null;
            write = null;
        }

        private static Color4 Colour(Color c) =>
            new(c.R / 255F, c.G / 255F, c.B / 255F, c.A / 255F);

        private static DW.IDWriteTextLayout Layout(string text, Font font, float width, float height, TextFormatFlags flags)
        {
            write ??= DW.DWrite.DWriteCreateFactory<DW.IDWriteFactory>();
            using var format = write.CreateTextFormat(font.Name,
                font.Bold ? DW.FontWeight.Bold : DW.FontWeight.Normal,
                font.Italic ? DW.FontStyle.Italic : DW.FontStyle.Normal, DW.FontStretch.Normal, font.Size);
            format.WordWrapping = flags.HasFlag(TextFormatFlags.WordBreak) && !flags.HasFlag(TextFormatFlags.SingleLine)
                ? DW.WordWrapping.Wrap : DW.WordWrapping.NoWrap;
            format.TextAlignment = flags.HasFlag(TextFormatFlags.Right) ? DW.TextAlignment.Trailing :
                flags.HasFlag(TextFormatFlags.HorizontalCenter) ? DW.TextAlignment.Center : DW.TextAlignment.Leading;
            var metrics = GetOriginalMetrics(font);
            if (metrics.Height > 0)
                format.SetLineSpacing(DW.LineSpacingMethod.Uniform, metrics.Height, metrics.Ascent);
            if ((flags & (TextFormatFlags.WordEllipsis | TextFormatFlags.EndEllipsis)) != 0)
            {
                using var ellipsis = write.CreateEllipsisTrimmingSign(format);
                format.SetTrimming(new DW.Trimming { Granularity = DW.TrimmingGranularity.Character }, ellipsis);
            }
            var layout = write.CreateTextLayout(text, format, Math.Max(1, width), Math.Max(1, height));
            var range = new DW.TextRange(0, (uint)text.Length);
            if (font.Underline) layout.SetUnderline(true, range);
            if (font.Strikeout) layout.SetStrikethrough(true, range);
            return layout;
        }

        // TextRenderer leaves room for glyph overhang. DirectWrite starts
        // at the layout edge, so reserve the same space in measurement and drawing.
        private static int SidePadding(Font font, TextFormatFlags flags) =>
            flags.HasFlag(TextFormatFlags.NoPadding) ? 0 : (int)Math.Ceiling(font.Size / 4F);

        internal static Size Measure(string text, Font pixelFont, int width, TextFormatFlags flags)
        {
            if (unavailable || string.IsNullOrEmpty(text)) return Size.Empty;
            try
            {
                int padding = SidePadding(pixelFont, flags);
                using var layout = Layout(text, pixelFont, width - 2 * padding, 65535, flags);
                var metrics = layout.Metrics;
                return new Size((int)Math.Ceiling(metrics.WidthIncludingTrailingWhitespace) + 2 * padding,
                    (int)Math.Ceiling(metrics.Height));
            }
            catch (SharpGen.Runtime.SharpGenException) { return Size.Empty; }
        }

        internal static bool TryDraw(DXLabel label, Font font, int width, int height, int radius, TextureLock target)
        {
            if (unavailable || string.IsNullOrEmpty(label.Text)) return false;
            try
            {
                draw ??= D2D.D2D1.D2D1CreateFactory<D2D.ID2D1Factory>();
                imaging ??= new WIC.IWICImagingFactory();
                int inset = label.Outline ? radius : 0;
                var flags = label.DrawFormat;
                if (label.AlignRight)
                    flags = TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                int padding = SidePadding(font, flags);
                int contentWidth = Math.Max(1, width - 2 * inset);
                // Preserve tight fixed-width single-line controls. Only use space
                // left over after the text fits, without changing its alignment.
                bool wrap = flags.HasFlag(TextFormatFlags.WordBreak) && !flags.HasFlag(TextFormatFlags.SingleLine);
                using var layout = Layout(label.Text, font, wrap ? contentWidth - 2 * padding : contentWidth,
                    height, flags);
                if (!wrap && padding > 0)
                {
                    int spare = contentWidth - (int)Math.Ceiling(layout.Metrics.WidthIncludingTrailingWhitespace);
                    padding = Math.Clamp(spare / 2, 0, padding);
                    layout.MaxWidth = contentWidth - 2 * padding;
                }
                // TextRenderer aligns within the full control, then offsets the
                // foreground for its outline. Keep the baseline on a physical pixel.
                int remaining = Math.Max(0, height - (int)Math.Ceiling(layout.Metrics.Height));
                int centred = (remaining + (flags.HasFlag(TextFormatFlags.SingleLine) ? 0 : 1)) / 2;
                int top = inset + (flags.HasFlag(TextFormatFlags.VerticalCenter) ? centred :
                    flags.HasFlag(TextFormatFlags.Bottom) ? remaining : 0);
                int left = inset + padding;
                // Auto-sized boxes keep the larger of the legacy and DirectWrite
                // measurements. Share any extra width without centring individual lines.
                if (label.AutoSize && label.Border && padding > 0 && layout.TextAlignment == DW.TextAlignment.Leading)
                {
                    int spare = contentWidth - (int)Math.Ceiling(layout.Metrics.WidthIncludingTrailingWhitespace);
                    left = inset + Math.Max(padding, spare / 2);
                }
                using var bitmap = imaging.CreateBitmap((uint)width, (uint)height, WIC.PixelFormat.Format32bppPBGRA,
                    WIC.BitmapCreateCacheOption.CacheOnLoad);
                var properties = new D2D.RenderTargetProperties(new Vortice.DCommon.PixelFormat(
                    Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied));
                using var canvas = draw.CreateWicBitmapRenderTarget(bitmap, properties);
                canvas.SetDpi(96, 96);
                canvas.TextAntialiasMode = D2D.TextAntialiasMode.Grayscale;
                using var brush = canvas.CreateSolidColorBrush(Colour(label.OutlineColour));
                canvas.BeginDraw();
                canvas.Clear(Colour(label.SeparateBackground ? Color.Transparent : label.BackColour));
                if (label.Outline)
                {
                    canvas.DrawTextLayout(new Vector2(left - inset, top), layout, brush);
                    canvas.DrawTextLayout(new Vector2(left + inset, top), layout, brush);
                    canvas.DrawTextLayout(new Vector2(left, top - inset), layout, brush);
                    canvas.DrawTextLayout(new Vector2(left, top + inset), layout, brush);
                }
                var origin = new Vector2(left, top);
                if (label.Gradient)
                {
                    Color topColour = label.GradientTopColour.IsEmpty ? label.ForeColour : label.GradientTopColour;
                    Color bottom = label.GradientBottomColour.IsEmpty ? label.ForeColour : label.GradientBottomColour;
                    using var stops = canvas.CreateGradientStopCollection(new[]
                    {
                        new D2D.GradientStop { Position = 0, Color = Colour(topColour) },
                        new D2D.GradientStop { Position = 1, Color = Colour(bottom) }
                    });
                    using var gradient = canvas.CreateLinearGradientBrush(new D2D.LinearGradientBrushProperties
                    {
                        StartPoint = origin, EndPoint = new Vector2(left, height)
                    }, stops);
                    canvas.DrawTextLayout(origin, layout, gradient);
                }
                else
                {
                    brush.Color = Colour(label.ForeColour);
                    canvas.DrawTextLayout(origin, layout, brush);
                }
                canvas.EndDraw().CheckError();

                // Both client upload paths take straight BGRA, including transparent glyph edges.
                using var converter = imaging.CreateFormatConverter();
                converter.Initialize(bitmap, WIC.PixelFormat.Format32bppBGRA).CheckError();
                converter.CopyPixels((uint)target.Pitch, checked((uint)(target.Pitch * height)), target.DataPointer);
                return true;
            }
            catch (SharpGen.Runtime.SharpGenException ex)
            {
                System.Diagnostics.Trace.TraceWarning("DirectWrite label fallback: " + ex.Message);
                unavailable = true;
                return false;
            }
        }
    }
}
