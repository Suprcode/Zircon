using Client;
using Client.Controls;
using Client.Envir;
using Client.Envir.Translations;
using Library;
using Shared.Rendering;
using System.Diagnostics;
using System.Runtime.InteropServices;
using R = Shared.Rendering.RenderingPipelineManager;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        ConfigReader.ConfigObjects[typeof(EnglishMessages)] = new EnglishMessages();
        ConfigReader.ConfigObjects[typeof(ChineseMessages)] = new ChineseMessages();
        Config.WindowScalePercent = Config.UIScalePercent = 100;
        if (args.Contains("--cache-invalidation"))
        {
            CacheInvalidationChecks.Run();
            return;
        }
        if (args.Contains("--quality"))
        {
            foreach (int scale in new[] { 100, 150, 200 })
                CheckQuality(scale, args.Contains("--preview"), args.SkipWhile(a => a != "--client").Skip(1).FirstOrDefault());
            return;
        }
        using var form = new TargetForm { ShowInTaskbar = false, ClientSize = new Size(1024, 768) };
        CEnvir.Target = form;
        using var session = R.CreateSession(RenderingPipelineIds.SilkDXD3D11,
            new RenderingPipelineContext(form, new RenderingHostSettings
            {
                GameSize = form.ClientSize,
                GetActiveSceneSize = () => form.ClientSize,
                VSync = false,
                SaveException = ex => throw new Exception("Render failed", ex),
            }));
        using var scene = new TestScene(form.ClientSize);
        DXControl.ActiveScene = scene;
        var labels = Enumerable.Range(0, 64).Select(i => new TestLabel
        {
            Text = $"Test Sword {i}", IsVisible = true, IsControl = false,
            ForeColour = Color.White, BackColour = Color.Empty,
        }).ToArray();
        byte[] reference = null;
        foreach (bool cached in new[] { false, true, false, true })
        {
            RenderTargetResource cache = R.RentUICacheTarget(form.ClientSize);
            Rectangle bounds = new(Point.Empty, form.ClientSize);
            double cpu = 0;
            int builds = TestLabel.Builds;
            var watch = Stopwatch.StartNew();
            for (int frame = 0; frame < 220; frame++)
            {
                CEnvir.Now = DateTime.Now;
                if (frame == 20) { cpu = 0; builds = TestLabel.Builds; watch.Restart(); }
                if (!R.RenderFrame(() =>
                {
                    long started = Stopwatch.GetTimestamp();
                    R.PushUIScale(1F);

                    void DrawNames()
                    {
                        for (int i = 0; i < 2000; i++)
                        {
                            var label = labels[i % labels.Length];
                            label.Location = new Point(i % 20 * 55 - 20, i / 20 % 40 * 20 - 10);
                            R.SetUIScaleOrigin(label.Location);
                            label.Draw();
                        }
                    }
                    if (!cached) DrawNames();
                    else
                    {
                        if (frame % 16 == 0)
                            using (R.PushUICacheTarget(cache.Surface, bounds))
                            {
                                R.Clear(RenderClearFlags.Target, Color.FromArgb(0), 0, 0);
                                DrawNames();
                            }
                        R.PresentUICache(cache.Texture, bounds, bounds);
                    }
                    R.PopUIScale();
                    cpu += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    if (frame == 0)
                    {
                        byte[] pixels = ReadBackBuffer();
                        if (reference == null) reference = pixels;
                        else if (!reference.SequenceEqual(pixels)) throw new Exception("Label presentation changed pixels.");
                    }
                })) throw new Exception("Frame failed");
            }
            Console.WriteLine($"cached={cached} CPU={cpu / 200:F4}ms wall={watch.Elapsed.TotalMilliseconds / 200:F4}ms texture-builds={TestLabel.Builds - builds}");
            R.ReturnUICacheTarget(cache);
        }
        foreach (var label in labels) label.Dispose();
        Console.WriteLine("Pixel comparison passed.");
    }

    private static void CheckQuality(int percent, bool preview, string client)
    {
        Config.FullScreen = Config.Borderless = false;
        Config.WindowScalePercent = percent;
        Config.FontName = "Tahoma";
        Size logical = new(640, 480);
        using var form = new TargetForm { ShowInTaskbar = false, ClientSize = logical };
        CEnvir.Target = form;
        using var session = R.CreateSession(RenderingPipelineIds.SilkDXD3D11,
            new RenderingPipelineContext(form, new RenderingHostSettings
            {
                GameSize = logical, GetActiveSceneSize = () => logical, GetMonitorScale = _ => percent / 100F,
                GetUIUpscaling = () => (TextureUpscaleMode)Config.UITextureUpscaling,
                VSync = false, SaveException = ex => throw new Exception("Quality check failed", ex)
            }));
        using var scene = new TestScene(logical);
        DXControl.ActiveScene = scene;
        CheckBaselines(percent);
        CheckHintPadding(percent, preview);
        using var label = new TestLabel
        {
            Text = "Inventory  12,345  ·  Frost Heron  +7", ForeColour = Color.White,
            Location = new Point(10, 10), IsVisible = true, Outline = true
        };
        byte[] Frame(bool high, bool thin, int filter)
        {
            Config.HighQualityFonts = high;
            Config.ThinTextOutline = thin;
            Config.UITextureUpscaling = filter;
            byte[] pixels = null;
            if (!R.RenderFrame(() =>
            {
                R.Clear(RenderClearFlags.Target, Color.FromArgb(62, 65, 72), 0, 0);
                R.PushUIScale(1);
                try { label.Draw(); }
                finally { R.PopUIScale(); }
                pixels = ReadBackBuffer();
            })) throw new Exception("Label frame failed");
            if (pixels.Where((_, i) => i % 4 == 2).Count(b => b > 155) < 25)
                throw new Exception("Missing label");
            return pixels;
        }
        byte[] original = Frame(false, false, 0);
        byte[] standard = Frame(true, false, 0);
        byte[] thin = Frame(true, true, 0);
        if (original.SequenceEqual(standard)) throw new Exception("DirectWrite did not change the label");
        if (percent == 200 && standard.SequenceEqual(thin)) throw new Exception("Outline unchanged");
        if (!thin.SequenceEqual(Frame(true, true, 3))) throw new Exception("UI filter changed DPI text");
        Config.FontName = "Segoe UI";
        byte[] segoe = Frame(true, true, 3);
        if (thin.SequenceEqual(segoe)) throw new Exception("Font switch failed");
        label.Gradient = true;
        label.GradientTopColour = Color.Gold;
        label.GradientBottomColour = Color.OrangeRed;
        label.DrawFormat = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.WordEllipsis;
        Frame(true, true, 3);
        if (preview)
        {
            Size size = R.GetBackBufferSize();
            using var sheet = new Bitmap(460, 4 * 64);
            int row = 0;
            foreach (byte[] data in new[] { original, standard, thin, segoe })
            {
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < sheet.Width; x++)
                        sheet.SetPixel(x, row + y, Color.FromArgb(BitConverter.ToInt32(data, (y * size.Width + x) * 4)));
                row += 64;
            }
            sheet.Save(Path.Combine(Path.GetTempPath(), $"ZirconLabelQuality{percent}.png"));
        }
        Console.WriteLine($"Label checks passed at {percent}% {label.TextureSize}");
        if (client == null) return;
        CEnvir.Language = new EnglishMessages();
        foreach (var file in new[] { LibraryFile.Interface, LibraryFile.GameInter, LibraryFile.GameInter2, LibraryFile.Interface1c })
        {
            var library = new MirLibrary(Path.Combine(client, Libraries.LibraryList[file]));
            library.ReadLibrary();
            CEnvir.LibraryList[file] = library;
        }
        for (int pass = 0; pass < 2; pass++)
        {
            using var window = new DXConfigWindow { Parent = scene };
            var display = window.GraphicsTab.Sections[0];
            DXComboBox Choice(string caption)
            {
                var row = display.ConfigControls.Single(x => x.Label.Text == caption);
                if (row.Label.Location.X < 0 || row.Label.Location.X + row.Label.Size.Width > row.Control.Location.X)
                    throw new Exception($"Clipped setting: {caption}");
                return (DXComboBox)row.Control;
            }
            var ui = Choice("UI Upscaling");
            var quality = Choice("Font Rendering");
            var family = Choice("Font Family");
            var outline = Choice("Text Outline");
            if (pass == 0)
            {
                if (preview)
                {
                    window.Location = Point.Empty;
                    window.Visible = true;
                    if (!R.RenderFrame(() =>
                    {
                        R.Clear(RenderClearFlags.Target, Color.FromArgb(62, 65, 72), 0, 0);
                        R.PushUIScale(1);
                        try { window.Draw(); }
                        finally { R.PopUIScale(); }
                        byte[] data = ReadBackBuffer();
                        Size size = R.GetBackBufferSize();
                        using var image = new Bitmap(360 * percent / 100, 416 * percent / 100);
                        for (int y = 0; y < image.Height; y++)
                            for (int x = 0; x < image.Width; x++)
                                image.SetPixel(x, y, Color.FromArgb(BitConverter.ToInt32(data, (y * size.Width + x) * 4)));
                        image.Save(Path.Combine(Path.GetTempPath(), $"ZirconGraphicsQuality{percent}.png"));
                    })) throw new Exception("Graphics dialog draw failed");
                }
                ui.ListBox.SelectItem(2);
                quality.ListBox.SelectItem(0);
                family.ListBox.SelectItem(1);
                outline.ListBox.SelectItem(0);
                if (Config.UITextureUpscaling != 2 || Config.HighQualityFonts || Config.FontName != "Tahoma" || Config.ThinTextOutline)
                    throw new Exception("Graphics selections did not apply");
            }
            else if (!Equals(ui.SelectedItem, 2) || !Equals(quality.SelectedItem, 0) ||
                     !Equals(family.SelectedItem, 1) || !Equals(outline.SelectedItem, 0))
                throw new Exception("Reopened graphics settings did not reflect the selections");
        }
        foreach (var library in CEnvir.LibraryList.Values) library.Dispose();
        CEnvir.LibraryList.Clear();
        Console.WriteLine($"Graphics settings checks passed at {percent}%");
    }

    private static void CheckBaselines(int percent)
    {
        // Same control origin, text, font, outline and DPI in both passes.
        foreach (string family in new[] { "Tahoma", "Segoe UI", "Microsoft Sans Serif" })
        {
            using var caption = new TestLabel { Text = "UI Upscaling", AlignRight = true };
            using var field = new TestLabel { AutoSize = false, Size = new Size(102, 16), Text = "Enhanced",
                DrawFormat = TextFormatFlags.VerticalCenter | TextFormatFlags.WordEllipsis };
            using var hint = new TestLabel { Text = "Quests [J]", Outline = false, PaddingBottom = 2 };
            using var title = new TestLabel { AutoSize = false, Size = new Size(160, 24), Text = "Configuration",
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine };
            var labels = new[] { caption, field, hint, title };
            for (int i = 0; i < labels.Length; i++)
            {
                var label = labels[i];
                label.Location = new Point(10, 10 + i * 40);
                label.ForeColour = Color.White;
                label.IsVisible = true;
                label.Font = new Font(family, i == 3 ? 10F : 8F);
            }
            int[] ReadRows(bool high)
            {
                Config.HighQualityFonts = high;
                byte[] pixels = null;
                if (!R.RenderFrame(() =>
                {
                    R.Clear(RenderClearFlags.Target, Color.Black, 0, 0);
                    R.PushUIScale(1);
                    try { foreach (var label in labels) label.Draw(); }
                    finally { R.PopUIScale(); }
                    pixels = ReadBackBuffer();
                })) throw new Exception("Baseline comparison failed");
                int stride = R.GetBackBufferSize().Width;
                return labels.Select(label =>
                {
                    int y0 = label.Location.Y * percent / 100;
                    // The lower edge of a capital H is a flat baseline marker.
                    int last = -1;
                    for (int y = 0; y < label.TextureSize.Height; y++)
                        for (int x = 0; x < 360; x++)
                            if (pixels[((y0 + y) * stride + x) * 4] >= 128) last = y;
                    if (last < 0) throw new Exception("Missing baseline sample");
                    return last;
                }).ToArray();
            }
            void Compare(bool thin, int tolerance)
            {
                Config.ThinTextOutline = thin;
                int[] original = ReadRows(false), direct = ReadRows(true);
                for (int i = 0; i < labels.Length; i++)
                    if (Math.Abs(original[i] - direct[i]) > tolerance)
                        throw new Exception($"{family} {percent}% thin={thin} label {i} ({labels[i].Text}) " +
                            $"bottom row changed from {original[i]} to {direct[i]}");
            }

            // Curved descenders can differ by a pixel with grayscale antialiasing.
            Compare(true, 1);
            foreach (var label in labels) label.Text = "HHHH";
            Compare(true, 0);
            Compare(false, 0);
            Console.WriteLine($"Baseline checks passed at {percent}% for {family}");
        }
    }

    private static void CheckHintPadding(int percent, bool preview)
    {
        DXLabel hint = DXControl.HintLabel;
        hint.Location = new Point(10, 10);
        hint.Text = "Quests [J]";
        try
        {
            foreach (bool high in new[] { false, true })
            {
                Config.HighQualityFonts = high;
                byte[] pixels = null;
                if (!R.RenderFrame(() =>
                {
                    R.Clear(RenderClearFlags.Target, Color.DarkSlateGray, 0, 0);
                    R.PushUIScale(1);
                    try { hint.Draw(); }
                    finally { R.PopUIScale(); }
                    pixels = ReadBackBuffer();
                })) throw new Exception("Hint draw failed");

                int x0 = percent / 10, y0 = percent / 10;
                int width = hint.TextureSize.Width, height = hint.TextureSize.Height;
                int stride = R.GetBackBufferSize().Width;
                int left = width, right = width;
                using var image = new Bitmap(width, height);
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        Color colour = Color.FromArgb(BitConverter.ToInt32(pixels, ((y0 + y) * stride + x0 + x) * 4));
                        if (preview) image.SetPixel(x, y, colour);
                        // A fractional backbuffer can round a border onto a second pixel.
                        if (x < 2 || y < 2 || x >= width - 2 || y >= height - 2 || colour.R >= 150) continue;
                        left = Math.Min(left, x);
                        right = Math.Min(right, width - 1 - x);
                    }
                if (preview) image.Save(Path.Combine(Path.GetTempPath(), $"ZirconHint{percent}-{high}.png"));
                Console.WriteLine($"Hint {percent}% DirectWrite={high} margins={left},{right} size={width}x{height}");
                if (high && (left == width || Math.Min(left, right) < Math.Max(3, percent / 50) || Math.Abs(left - right) > 4))
                    throw new Exception("Hint glyphs missing or touching the border");
            }
        }
        finally { hint.Text = null; }

        using var label = new TestLabel
        {
            AutoSize = false, Outline = false, ForeColour = Color.White,
            Text = "Inventory and equipment", Location = new Point(10, 10), IsVisible = true
        };
        label.Size = DXLabel.GetHeight(label, 80);
        if (label.Size.Width > 80 || label.Size.Height <= DXLabel.GetSize("Inventory", label.Font, false).Height)
            throw new Exception("Wrapped text measurement failed");
        int InkRight()
        {
            byte[] pixels = null;
            if (!R.RenderFrame(() =>
            {
                R.Clear(RenderClearFlags.Target, Color.Black, 0, 0);
                label.Draw();
                pixels = ReadBackBuffer();
            })) throw new Exception("Alignment frame failed");
            int stride = R.GetBackBufferSize().Width;
            int right = -1;
            for (int y = 0; y < label.TextureSize.Height; y++)
                for (int x = 0; x < label.TextureSize.Width; x++)
                    if (pixels[((y + percent / 10) * stride + x + percent / 10) * 4] > 100)
                        right = Math.Max(right, x);
            if (right < 0) throw new Exception("Missing label text");
            return right;
        }
        if (InkRight() >= label.TextureSize.Width - 1)
            throw new Exception("Wrapped text lost its margin");
        label.Text = "123";
        label.DrawFormat = TextFormatFlags.Right | TextFormatFlags.SingleLine;
        int padded = InkRight();
        label.AlignRight = true;
        if (InkRight() <= padded) throw new Exception("Explicit flush alignment lost");
    }

    private static byte[] ReadBackBuffer()
    {
        R.FlushLines();
        R.FlushSprite();
        object surface = R.GetCurrentSurface().NativeHandle;
        object native = surface.GetType().GetProperty("Texture").GetValue(surface);
        Size size = R.GetBackBufferSize();
        using TextureLock data = R.LockTexture(RenderTexture.From(native), TextureLockMode.ReadOnly);
        byte[] result = new byte[size.Width * size.Height * 4];
        for (int y = 0; y < size.Height; y++)
            Marshal.Copy(data.DataPointer + y * data.Pitch, result, y * size.Width * 4, size.Width * 4);
        return result;
    }

    private sealed class TestScene : DXScene
    {
        public TestScene(Size size) : base(size, false) { }
    }

    private sealed class TestLabel : DXLabel
    {
        public static int Builds;
        protected override void CreateTexture() { Builds++; base.CreateTexture(); }
    }
}
