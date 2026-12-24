using Silk.NET.Core;
using Silk.NET.Core.Native;
using Silk.NET.Direct3D11;
using Silk.NET.DXGI;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using D3DBlend = Silk.NET.Direct3D11.Blend;
using D3DMap = Silk.NET.Direct3D11.Map;
using GdiColor = System.Drawing.Color;
using WinFormsMessage = System.Windows.Forms.Message;

namespace Shared.Rendering.SilkD3D11
{
    public sealed unsafe class SilkD3D11RenderingPipeline : IRenderingPipeline
    {
        private const int LightWidth = 1024;
        private const int LightHeight = 768;
        private const int PoisonSize = 6;
        private const int MaxSprites = 4096;
        private const int MaxVertices = MaxSprites * 6;
        private const int MaxBatchTextures = 32;
        private const uint DxgiSwapChainFlagAllowModeSwitch = 2;
        private const uint DxgiMwaNoAltEnter = 2;
        private const string SpriteShaderFileName = "SpriteD3D11.hlsl";
        private const string OutlineShaderFileName = "OutlineD3D11.hlsl";
        private const string GrayscaleShaderFileName = "GrayscaleD3D11.hlsl";
        private const string ColourGradeShaderFileName = "ColourGradeD3D11.hlsl";
        private const string DropShadowShaderFileName = "DropShadowD3D11.hlsl";
        private const string SolidShadowFillShaderFileName = "SolidShadowFillD3D11.hlsl";
        private static readonly Size MinimumResolution = new(1024, 768);

        [ComImport]
        [Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ID3DBlob
        {
            [PreserveSig]
            IntPtr GetBufferPointer();

            [PreserveSig]
            UIntPtr GetBufferSize();
        }

        [DllImport("d3dcompiler_47.dll", EntryPoint = "D3DCompile", CallingConvention = CallingConvention.Winapi, CharSet = CharSet.Ansi)]
        private static extern int D3DCompile(
            IntPtr pSrcData,
            UIntPtr srcDataSize,
            string pSourceName,
            IntPtr pDefines,
            IntPtr pInclude,
            string pEntrypoint,
            string pTarget,
            uint flags1,
            uint flags2,
            out ID3DBlob code,
            out ID3DBlob errorMsgs);

        private readonly List<WeakReference<ITextureCacheItem>> _controlCache = new();
        private readonly List<ITextureCacheItem> _textureCache = new();
        private readonly List<ISoundCacheItem> _soundCache = new();
        private readonly List<SilkD3D11TextureResource> _textures = new();
        private readonly List<SilkD3D11RenderTarget> _renderTargets = new();
        private readonly List<SpriteBatchItem> _spriteBatch = new(MaxSprites);
        private readonly object _spriteBatchLock = new();
        private readonly List<LineBatchItem> _lineBatch = new(1024);
        private readonly SpriteVertex[] _vertexUpload = new SpriteVertex[MaxVertices];
        private readonly List<SilkD3D11TextureResource> _batchTextureSlots = new(MaxBatchTextures);
        private readonly Dictionary<BlendMode, ComPtr<ID3D11BlendState>> _blendStates = new();

        private RenderingPipelineContext _context;
        private Graphics _graphics;
        private Bitmap _measurementBitmap;
        private D3D11 _d3d;
        private DXGI _dxgi;
        private ComPtr<ID3D11Device> _device;
        private ComPtr<ID3D11DeviceContext> _deviceContext;
        private ComPtr<IDXGIFactory1> _factory;
        private ComPtr<IDXGISwapChain> _swapChain;
        private SilkD3D11RenderTarget _backBufferTarget;
        private SilkD3D11RenderTarget _scratchTarget;
        private SilkD3D11RenderTarget _currentTarget;
        private SilkD3D11TextureResource _colourPalette;
        private SilkD3D11TextureResource _lightTexture;
        private SilkD3D11TextureResource _poisonTexture;
        private SilkD3D11TextureResource _solidWhiteTexture;
        private byte[] _paletteData;
        private byte[] _lightData;
        private Size _backBufferSize;
        private float _opacity = 1F;
        private bool _blending;
        private float _blendRate = 1F;
        private BlendMode _blendMode = BlendMode.NORMAL;
        private float _lineWidth = 1F;
        private TextureFilterMode _textureFilter = TextureFilterMode.Point;
        private bool _resetRequested;
        private readonly DisplayModeManager _displayMode = new DisplayModeManager();

        private ComPtr<ID3D11VertexShader> _vertexShader;
        private ComPtr<ID3D11PixelShader> _pixelShader;
        private ComPtr<ID3D11PixelShader> _outlinePixelShader;
        private ComPtr<ID3D11PixelShader> _grayscalePixelShader;
        private ComPtr<ID3D11PixelShader> _colourGradePixelShader;
        private ComPtr<ID3D11PixelShader> _dropShadowPixelShader;
        private ComPtr<ID3D11PixelShader> _solidShadowFillPixelShader;
        private ComPtr<ID3D11InputLayout> _inputLayout;
        private ComPtr<ID3D11Buffer> _vertexBuffer;
        private ComPtr<ID3D11Buffer> _matrixBuffer;
        private ComPtr<ID3D11Buffer> _effectBuffer;
        private ComPtr<ID3D11SamplerState> _pointSampler;
        private ComPtr<ID3D11SamplerState> _linearSampler;

        public string Id => RenderingPipelineIds.SilkDXD3D11;
        public bool SupportsAtlasTextures => true;
        public bool SupportsBc7Textures => true;

        public void Initialize(RenderingPipelineContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _measurementBitmap = new Bitmap(1, 1);
            _measurementBitmap.SetResolution(96F, 96F);
            _graphics = Graphics.FromImage(_measurementBitmap);
            ConfigureGraphics(_graphics);

            EnsureValidGameSize();
            ApplyWindowStyle();
            ApplyWindowBounds(true);

#pragma warning disable CS0618
            _d3d = D3D11.GetApi();
            _dxgi = DXGI.GetApi();
#pragma warning restore CS0618
            CreateDevice();
            Check(_factory.MakeWindowAssociation(_context.RenderTarget.Handle, DxgiMwaNoAltEnter), "configure D3D11 window association");
            CreateSwapChain();
            CreateTargets();
            CreateShadersAndState();

            LoadTextures();
        }

        public void RunMessageLoop(Form form, Action loop)
        {
            if (form == null)
                throw new ArgumentNullException(nameof(form));
            if (loop == null)
                throw new ArgumentNullException(nameof(loop));

            void Tick(object sender, EventArgs args)
            {
                while (AppStillIdle)
                    loop();
            }

            void ApplyStartupPlacement(object sender, EventArgs args)
            {
                form.Shown -= ApplyStartupPlacement;
                Size configuredGameSize = RenderingPipelineManager.HostSettings.GameSize;

                RenderingPipelineManager.HostSettings.GameSize = RenderingPipelineManager.HostSettings.ActiveSceneSize;

                ApplyWindowStyle();
                ApplyWindowBounds(true);
                RequestReset();

                RenderingPipelineManager.HostSettings.GameSize = configuredGameSize;
            }

            Application.Idle += Tick;
            form.Shown += ApplyStartupPlacement;
            try
            {
                Application.Run(form);
            }
            finally
            {
                Application.Idle -= Tick;
                form.Shown -= ApplyStartupPlacement;
            }
        }

        public bool RenderFrame(Action drawScene)
        {
            if (drawScene == null)
                throw new ArgumentNullException(nameof(drawScene));

            try
            {
                AttemptReset();
                ResizeBackBufferIfNeeded();
                _currentTarget = _backBufferTarget;
                SetD3DRenderTarget(_currentTarget);
                Clear(RenderClearFlags.Target, GdiColor.Black, 0, 0);

                RenderDiagnostics.BeginScene();
                try { drawScene(); }
                finally { RenderDiagnostics.EndScene(); }

                EndSpriteBatch();
                FlushLines();
                Check(_swapChain.Present(RenderingPipelineManager.HostSettings.VSync ? 1U : 0U, 0), "present D3D11 swapchain");
                return true;
            }
            catch (Exception ex)
            {
                RenderingPipelineManager.HostSettings.ReportException(ex);
                return false;
            }
        }

        public void ToggleFullScreen()
        {
            RenderingPipelineManager.HostSettings.FullScreen = !RenderingPipelineManager.HostSettings.FullScreen;
            RenderingPipelineManager.HostSettings.NotifyFullScreenChanged();
            ApplyWindowStyle();
            ApplyWindowBounds(true);
            RequestReset();
        }

        public void SetResolution(Size size)
        {
            Size physicalSize = RenderingPipelineManager.HostSettings.ScaleToPhysical(size, RenderingPipelineManager.GetSelectedScreen());
            bool targetAlreadySized = _context.RenderTarget == null || _context.RenderTarget.ClientSize == physicalSize || RenderingPipelineManager.HostSettings.FullScreen;
            if (targetAlreadySized && _backBufferSize == physicalSize && RenderingPipelineManager.HostSettings.GameSize == size)
                return;

            RenderingPipelineManager.HostSettings.GameSize = size;
            if (!RenderingPipelineManager.HostSettings.FullScreen && _context.RenderTarget != null && _context.RenderTarget.ClientSize != physicalSize)
                _context.RenderTarget.ClientSize = physicalSize;

            ApplyWindowStyle();
            ApplyWindowBounds(false);
            RequestReset();
        }

        public void SetTargetMonitor(int monitorIndex)
        {
            ApplyWindowStyle();
            ApplyWindowBounds(true);
            RequestReset();
        }

        public void CenterOnSelectedMonitor() => CenterOnSelectedMonitor(false);

        public void ResetDevice()
        {
            ApplyWindowStyle();
            ApplyWindowBounds(true);
            RequestReset();
        }

        public void OnSceneChanged(bool isGameScene)
        {
        }

        public IReadOnlyList<Size> GetSupportedResolutions()
        {
            Screen screen = RenderingPipelineManager.GetSelectedScreen();
            Size physicalMinimum = MinimumResolution;
            Size physicalDesktop = RenderingPipelineManager.GetMonitorDisplayBounds(screen).Size;

            return DisplayModeManager.GetSupportedSizes(screen, physicalMinimum, physicalDesktop)
                .Distinct()
                .OrderBy(x => (long)x.Width * x.Height)
                .ToArray();
        }

        private void EnsureValidGameSize()
        {
            IReadOnlyList<Size> supported = GetSupportedResolutions();
            Size configured = RenderingPipelineManager.HostSettings.GameSize;
            if (supported.Count == 0 || supported.Contains(configured))
                return;

            long configuredArea = (long)configured.Width * configured.Height;
            RenderingPipelineManager.HostSettings.GameSize = supported
                .OrderBy(x => Math.Abs((long)x.Width * x.Height - configuredArea))
                .ThenBy(x => Math.Abs(x.Width - configured.Width) + Math.Abs(x.Height - configured.Height))
                .First();
        }

        public Size MeasureText(string text, Font font) => TextRenderer.MeasureText(_graphics, text, font);

        public Size MeasureText(string text, Font font, Size proposedSize, TextFormatFlags format) =>
            TextRenderer.MeasureText(_graphics, text, font, proposedSize, format);

        public float GetHorizontalDpi() => _graphics.DpiX;

        public void ConfigureGraphics(Graphics graphics)
        {
            if (graphics == null)
                throw new ArgumentNullException(nameof(graphics));

            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.CompositingQuality = CompositingQuality.HighQuality;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.TextContrast = 0;
        }

        public GdiColor ConvertHslToRgb(float h, float s, float l)
        {
            float r, g, b;
            if (s == 0)
            {
                r = g = b = l;
            }
            else
            {
                float q = l < 0.5F ? l * (1 + s) : l + s - l * s;
                float p = 2 * l - q;
                r = HueToRgb(p, q, h + 1F / 3F);
                g = HueToRgb(p, q, h);
                b = HueToRgb(p, q, h - 1F / 3F);
            }

            return GdiColor.FromArgb((int)(r * 255), (int)(g * 255), (int)(b * 255));
        }

        public void SetOpacity(float opacity) => _opacity = opacity;
        public float GetOpacity() => _opacity;
        public void SetBlend(bool enabled, float rate, BlendMode mode)
        {
            _blending = enabled;
            _blendRate = rate;
            _blendMode = mode;
        }

        public bool IsBlending() => _blending;
        public float GetBlendRate() => _blendRate;
        public BlendMode GetBlendMode() => _blendMode;
        public float GetLineWidth() => _lineWidth;
        public void SetLineWidth(float width)
        {
            if (width > 0)
                _lineWidth = width;
        }

        public void DrawLine(IReadOnlyList<LinePoint> points, GdiColor colour)
        {
            if (points == null || points.Count < 2)
                return;

            LinePoint[] copy = new LinePoint[points.Count];
            for (int i = 0; i < points.Count; i++)
                copy[i] = points[i];

            _lineBatch.Add(new LineBatchItem(copy, colour, _lineWidth, _opacity));
        }

        public void FlushLines()
        {
            if (_lineBatch.Count == 0)
                return;

            EndSpriteBatch();
            SetD3DRenderTarget(_currentTarget);

            foreach (LineBatchItem item in _lineBatch)
            {
                for (int i = 0; i < item.Points.Count - 1; i++)
                {
                    LinePoint a = item.Points[i];
                    LinePoint b = item.Points[i + 1];
                    DrawLineSegment(a, b, item.Colour, item.Width, item.Opacity);
                }
            }

            RenderDiagnostics.Count(RenderDiagnostics.Counter.LineBatches);
            _lineBatch.Clear();
        }

        private void DrawLineSegment(LinePoint a, LinePoint b, GdiColor colour, float width, float opacity)
        {
            width = Math.Max(1F, width);
            float half = width * 0.5F;
            Size drawingSize = GetDrawingSize(_currentTarget);
            float scaleX = _currentTarget.Size.Width / (float)drawingSize.Width;
            float scaleY = _currentTarget.Size.Height / (float)drawingSize.Height;

            // Line widths are framebuffer pixels, so align and size the stroke there before
            // converting its rectangle back into the target's logical coordinate space.
            float x1 = Snap(a.X * scaleX);
            float y1 = Snap(a.Y * scaleY);
            float x2 = Snap(b.X * scaleX);
            float y2 = Snap(b.Y * scaleY);

            if (x1 != x2 && y1 != y2)
            {
                // Build a stroke perpendicular to the segment in framebuffer space.
                // Axis-aligned rectangles lose one endpoint coordinate on diagonal lines.
                float dx = x2 - x1, dy = y2 - y1;
                float length = MathF.Sqrt(dx * dx + dy * dy);
                float normalX = -dy / length * half, normalY = dx / length * half;
                Matrix3x2 transform = new(
                    dx / scaleX, dy / scaleY,
                    normalX * 2F / scaleX, normalY * 2F / scaleY,
                    (x1 - normalX) / scaleX, (y1 - normalY) / scaleY);

                EnsureSolidTexture();
                RenderDiagnostics.Count(RenderDiagnostics.Counter.LineVertices, 6);
                DrawSprite(CreateSpriteBatchItem(_solidWhiteTexture, new Rectangle(0, 0, 1, 1),
                    new RectangleF(0, 0, 1, 1), transform, colour, opacity, null, BlendMode.NONE, 1F));
                return;
            }

            // Retain pixel-aligned UI border rendering for horizontal and vertical lines.
            RectangleF physicalRectangle;
            if (Math.Abs(x2 - x1) >= Math.Abs(y2 - y1))
            {
                physicalRectangle = new RectangleF(Math.Min(x1, x2), y1 - half, Math.Max(width, Math.Abs(x2 - x1)), width);
            }
            else
            {
                physicalRectangle = new RectangleF(x1 - half, Math.Min(y1, y2), width, Math.Max(width, Math.Abs(y2 - y1)));
            }

            RectangleF logicalRectangle = new(
                physicalRectangle.X / scaleX,
                physicalRectangle.Y / scaleY,
                physicalRectangle.Width / scaleX,
                physicalRectangle.Height / scaleY);

            RenderDiagnostics.Count(RenderDiagnostics.Counter.LineVertices, 6);
            DrawSolidRectangle(logicalRectangle, colour, opacity);
        }

        public bool IsPresentationSurface => _currentTarget?.IsBackBuffer == true;

        public void DrawTexture(RenderTexture texture, Rectangle sourceRectangle, RectangleF destinationRectangle, GdiColor colour)
        {
            if (_currentTarget?.IsBackBuffer == true)
            {
                destinationRectangle = RenderingPipelineManager.AlignTextDestination(destinationRectangle, _currentTarget.Size, sourceRectangle.Size);
                destinationRectangle = RenderingPipelineManager.AlignBorderBackground(destinationRectangle, _currentTarget.Size);
            }
            destinationRectangle = RenderingPipelineManager.MapUICacheDestination(destinationRectangle, sourceRectangle.Size);
            DrawTextureCore(texture, sourceRectangle, destinationRectangle, Matrix3x2.Identity, colour);
        }

        public void DrawTexture(RenderTexture texture, Rectangle? sourceRectangle, Matrix3x2 transform, Vector3 center, Vector3 translation, GdiColor colour)
        {
            if (!TryGetTexture(texture, out SilkD3D11TextureResource resource))
                return;

            Rectangle source = sourceRectangle ?? new Rectangle(0, 0, resource.Size.Width, resource.Size.Height);
            RectangleF destination = new(0, 0, source.Width, source.Height);
            Matrix3x2 finalTransform = transform;
            if (center != Vector3.Zero)
                finalTransform = Matrix3x2.CreateTranslation(-center.X, -center.Y) * finalTransform;

            finalTransform.M31 += translation.X;
            finalTransform.M32 += translation.Y;
            finalTransform = RenderingPipelineManager.MapUICacheTransform(finalTransform);
            DrawTextureCore(texture, source, destination, finalTransform, colour);
        }

        public void BeginSpriteBatch()
        {
        }

        public void QueueSprite(RenderTexture texture, Rectangle sourceRectangle, RectangleF destinationRectangle, GdiColor colour)
        {
            FlushLinesIfNeeded();

            if (TryGetTexture(texture, out SilkD3D11TextureResource resource))
            {
                lock (_spriteBatchLock)
                {
                    if (_spriteBatch.Count >= MaxSprites)
                        EndSpriteBatch();

                    RenderDiagnostics.Count(RenderDiagnostics.Counter.SpritesQueued);
                    _spriteBatch.Add(CreateSpriteBatchItem(resource, sourceRectangle, destinationRectangle, RenderingPipelineManager.MapUICacheTransform(Matrix3x2.Identity), colour, _opacity, null));
                }
            }
        }

        public void EndSpriteBatch()
        {
            lock (_spriteBatchLock)
            {
                if (_spriteBatch.Count == 0)
                    return;

                SpriteBatchItem[] items = _spriteBatch.ToArray();
                _spriteBatch.Clear();

                SetD3DRenderTarget(_currentTarget);
                for (int i = 0; i < items.Length;)
                {
                    int count = GetCompatibleSpriteBatchCount(items, i);

                    DrawSprites(items, i, count);
                    i += count;
                }
            }
        }

        public RenderSurface GetCurrentSurface() => RenderSurface.From(_currentTarget);

        public void SetSurface(RenderSurface surface)
        {
            if (surface.NativeHandle is not SilkD3D11RenderTarget target)
                throw new ArgumentException("Surface handle must wrap a Silk.NET D3D11 render target.", nameof(surface));

            if (ReferenceEquals(_currentTarget, target))
                return;

            EndSpriteBatch();
            FlushLines();
            RenderDiagnostics.Count(RenderDiagnostics.Counter.TargetSwitches);
            _currentTarget = target;
            SetD3DRenderTarget(_currentTarget);
        }

        public RenderSurface GetScratchSurface()
        {
            EnsureScratchTargetSize();
            return RenderSurface.From(_scratchTarget);
        }

        public RenderTexture GetScratchTexture()
        {
            EnsureScratchTargetSize();
            return RenderTexture.From(_scratchTarget.Texture);
        }

        public void ColorFill(RenderSurface surface, Rectangle rectangle, GdiColor color)
        {
            if (surface.NativeHandle is not SilkD3D11RenderTarget target)
                throw new ArgumentException("Surface handle must wrap a Silk.NET D3D11 render target.", nameof(surface));

            if (rectangle.Width <= 0 || rectangle.Height <= 0)
                return;

            SilkD3D11RenderTarget oldTarget = _currentTarget;
            SetSurface(RenderSurface.From(target));
            DrawSolidRectangle(rectangle, color, _opacity);
            SetSurface(RenderSurface.From(oldTarget));
        }

        public RenderTargetResource CreateRenderTarget(Size size)
        {
            SilkD3D11RenderTarget target = CreateRenderTargetCore(size);
            _renderTargets.Add(target);
            return RenderTargetResource.From(RenderTexture.From(target.Texture), RenderSurface.From(target));
        }

        public void ReleaseRenderTarget(RenderTargetResource renderTarget)
        {
            if (renderTarget.Surface.NativeHandle is not SilkD3D11RenderTarget target || target.IsBackBuffer)
                return;

            EndSpriteBatch();
            FlushLines();
            _renderTargets.Remove(target);
            if (_currentTarget == target)
                _currentTarget = _backBufferTarget;
            target.Dispose();
        }

        public Size GetBackBufferSize() => _backBufferSize;

        public void Clear(RenderClearFlags flags, GdiColor colour, float z, int stencil, params Rectangle[] regions)
        {
            if ((flags & RenderClearFlags.Target) == 0 || _currentTarget == null)
                return;

            EndSpriteBatch();
            FlushLines();
            Vector4 color = ToPremultipliedVector(colour, _opacity);
            if (regions != null && regions.Length > 0)
            {
                foreach (Rectangle region in regions)
                    DrawSolidRectangle(region, colour, _opacity);
                return;
            }

            RenderDiagnostics.Count(RenderDiagnostics.Counter.TargetClears);
            _deviceContext.ClearRenderTargetView(_currentTarget.RenderTargetView, (float*)&color);
        }

        public void FlushSprite() => EndSpriteBatch();

        public void RegisterControlCache(ITextureCacheItem control)
        {
            if (control == null)
                return;

            foreach (WeakReference<ITextureCacheItem> reference in _controlCache)
                if (reference.TryGetTarget(out ITextureCacheItem target) && target == control)
                    return;

            _controlCache.Add(new WeakReference<ITextureCacheItem>(control));
        }

        public void UnregisterControlCache(ITextureCacheItem control)
        {
            for (int i = _controlCache.Count - 1; i >= 0; i--)
                if (!_controlCache[i].TryGetTarget(out ITextureCacheItem target) || target == control)
                    _controlCache.RemoveAt(i);
        }

        public RenderTexture CreateTexture(Size size, RenderTextureFormat format, RenderTextureUsage usage, RenderTexturePool pool)
        {
            SilkD3D11TextureResource texture = CreateTextureCore(size, format, usage == RenderTextureUsage.RenderTarget);
            _textures.Add(texture);
            return RenderTexture.From(texture);
        }

        public void ReleaseTexture(RenderTexture texture)
        {
            if (texture.NativeHandle is not SilkD3D11TextureResource resource)
                return;

            EndSpriteBatch();
            FlushLines();
            _textures.Remove(resource);
            resource.Dispose();
        }

        public TextureLock LockTexture(RenderTexture texture, TextureLockMode mode)
        {
            if (texture.NativeHandle is not SilkD3D11TextureResource resource)
                throw new InvalidOperationException("Silk.NET D3D11 texture handle expected.");

            EndSpriteBatch();

            if (mode == TextureLockMode.ReadOnly)
                ReadTexture(resource);

            byte[] data = resource.Data;
            GCHandle handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            return TextureLock.From(handle.AddrOfPinnedObject(), GetRowPitch(resource), () =>
            {
                try
                {
                    if (mode != TextureLockMode.ReadOnly)
                        UploadTexture(resource);
                }
                finally
                {
                    handle.Free();
                }
            });
        }

        public void RegisterTextureCache(ITextureCacheItem texture)
        {
            if (texture != null && !_textureCache.Contains(texture))
                _textureCache.Add(texture);
        }

        public void UnregisterTextureCache(ITextureCacheItem texture)
        {
            if (texture != null)
                _textureCache.Remove(texture);
        }

        public void RegisterSoundCache(ISoundCacheItem sound)
        {
            if (sound != null && !_soundCache.Contains(sound))
                _soundCache.Add(sound);
        }

        public void UnregisterSoundCache(ISoundCacheItem sound)
        {
            if (sound != null)
                _soundCache.Remove(sound);
        }

        public void MemoryClear()
        {
            DateTime now = RenderingPipelineManager.HostSettings.CurrentTime;
            for (int i = _controlCache.Count - 1; i >= 0; i--)
            {
                if (!_controlCache[i].TryGetTarget(out ITextureCacheItem control))
                {
                    _controlCache.RemoveAt(i);
                    continue;
                }

                if (now >= control.ExpireTime)
                    control.DisposeTexture();
            }

            for (int i = _textureCache.Count - 1; i >= 0; i--)
                if (now >= _textureCache[i].ExpireTime)
                    _textureCache[i].DisposeTexture();

            for (int i = _soundCache.Count - 1; i >= 0; i--)
                if (now >= _soundCache[i].ExpireTime)
                    _soundCache[i].DisposeSoundBuffer();
        }

        public void InvalidateTextureCaches()
        {
            ITextureCacheItem[] controls = _controlCache
                .Select(x => x.TryGetTarget(out ITextureCacheItem control) ? control : null)
                .Where(x => x != null)
                .ToArray();

            foreach (ITextureCacheItem control in controls)
                control.DisposeTexture();

            foreach (ITextureCacheItem texture in _textureCache.ToArray())
                texture?.DisposeTexture();

            _controlCache.RemoveAll(x => !x.TryGetTarget(out _));
        }

        public IReadOnlyList<ISoundCacheItem> GetRegisteredSoundCaches() => _soundCache;
        public RenderTexture GetColourPaletteTexture() => RenderTexture.From(_colourPalette);
        public byte[] GetColourPaletteData() => _paletteData;
        public RenderTexture GetLightTexture() => RenderTexture.From(_lightTexture);
        public Size GetLightTextureSize() => new(LightWidth, LightHeight);
        public RenderTexture GetPoisonTexture() => RenderTexture.From(_poisonTexture);
        public Size GetPoisonTextureSize() => new(PoisonSize, PoisonSize);
        public TextureFilterMode GetTextureFilter() => _textureFilter;
        public void SetTextureFilter(TextureFilterMode mode) => _textureFilter = mode;

        public void Shutdown()
        {
            _displayMode.Restore();

            EndSpriteBatch();
            FlushLines();
            UnbindBackBufferReferences();

            foreach (SilkD3D11RenderTarget target in _renderTargets)
                target.Dispose();
            _renderTargets.Clear();

            foreach (SilkD3D11TextureResource texture in _textures)
                texture.Dispose();
            _textures.Clear();

            _solidWhiteTexture?.Dispose();
            _poisonTexture?.Dispose();
            _lightTexture?.Dispose();
            _colourPalette?.Dispose();
            _scratchTarget?.Dispose();
            _backBufferTarget?.Dispose();

            foreach (ComPtr<ID3D11BlendState> blendState in _blendStates.Values)
                blendState.Dispose();
            _blendStates.Clear();

            _pointSampler.Dispose();
            _linearSampler.Dispose();
            _effectBuffer.Dispose();
            _matrixBuffer.Dispose();
            _vertexBuffer.Dispose();
            _inputLayout.Dispose();
            _dropShadowPixelShader.Dispose();
            _solidShadowFillPixelShader.Dispose();
            _grayscalePixelShader.Dispose();
            _colourGradePixelShader.Dispose();
            _outlinePixelShader.Dispose();
            _pixelShader.Dispose();
            _vertexShader.Dispose();
            _swapChain.Dispose();
            _factory.Dispose();
            _deviceContext.Dispose();
            _device.Dispose();
            _graphics?.Dispose();
            _measurementBitmap?.Dispose();
            _measurementBitmap = null;
        }

        private void DrawTextureCore(RenderTexture texture, Rectangle source, RectangleF destination, Matrix3x2 transform, GdiColor colour)
        {
            if (!TryGetTexture(texture, out SilkD3D11TextureResource resource) || source.Width <= 0 || source.Height <= 0 || destination.Width <= 0 || destination.Height <= 0 || colour.A == 0)
                return;

            FlushLinesIfNeeded();

            SpriteEffect? effect = RenderingPipelineManager.DrawingPremultipliedTexture
                ? new SpriteEffect(SpriteEffectMode.PremultipliedCache, 0, resource.Size, Vector4.Zero, null)
                : null;
            TextureUpscaleMode upscale = RenderingPipelineManager.GetUIUpscaling(source);
            if (upscale != TextureUpscaleMode.Original)
                effect = new SpriteEffect(SpriteEffectMode.UIUpscale, (float)upscale, resource.Size, Vector4.Zero, null);

            RenderingPipelineManager.SpriteShaderEffectRequest? request = RenderingPipelineManager.GetSpriteShaderEffect();
            if (request.HasValue)
            {
                switch (request.Value.Kind)
                {
                    case RenderingPipelineManager.SpriteShaderEffectKind.Outline:
                        EndSpriteBatch();
                        DrawSprite(CreateSpriteBatchItem(resource, source, destination, transform, request.Value.Outline.Colour, 1F, new SpriteEffect(SpriteEffectMode.Outline, request.Value.Outline.Thickness, resource.Size, ToSourceUv(source, resource.Size), null, request.Value.Outline.Thickness, true), BlendMode.NONE, 1F));
                        // Skip the base sprite when drawing the world outline overlay.
                        if (request.Value.Outline.OutlineOnly) return;
                        break;
                    case RenderingPipelineManager.SpriteShaderEffectKind.Grayscale:
                        effect = new SpriteEffect(SpriteEffectMode.Grayscale, 0, resource.Size, Vector4.Zero, null);
                        break;
                    case RenderingPipelineManager.SpriteShaderEffectKind.SolidShadowFill:
                        effect = new SpriteEffect(SpriteEffectMode.SolidShadowFill, request.Value.Amount, resource.Size, Vector4.Zero, null);
                        break;
                    case RenderingPipelineManager.SpriteShaderEffectKind.DropShadow:
                        RenderingPipelineManager.DropShadowEffectSettings shadow = request.Value.DropShadow;
                        RectangleF shadowBounds = shadow.VisibleBounds ?? destination;
                        EndSpriteBatch();
                        DrawSprite(CreateSpriteBatchItem(resource, source, destination, transform, shadow.Colour, _opacity, new SpriteEffect(SpriteEffectMode.DropShadow, shadow.Width, resource.Size, new Vector4(shadowBounds.Left, shadowBounds.Top, shadowBounds.Right, shadowBounds.Bottom), shadow.StartOpacity, shadow.Width, false)));
                        break;
                    case RenderingPipelineManager.SpriteShaderEffectKind.ColourGrade:
                        RenderingPipelineManager.ColourGradeEffectSettings grade = request.Value.ColourGrade;
                        effect = new SpriteEffect(
                            SpriteEffectMode.ColourGrade,
                            (float)grade.Upscale,
                            resource.Size,
                            new Vector4(grade.Exposure, grade.Contrast, grade.Saturation, grade.TintStrength),
                            null,
                            effectColour: ToColorVector(grade.Tint));
                        break;
                }
            }

            lock (_spriteBatchLock)
            {
                if (_spriteBatch.Count >= MaxSprites)
                    EndSpriteBatch();

                RenderDiagnostics.Count(RenderDiagnostics.Counter.SpritesQueued);
                _spriteBatch.Add(CreateSpriteBatchItem(resource, source, destination, transform, colour, _opacity, effect));
            }
        }

        private void DrawSprite(SpriteBatchItem item)
        {
            if (item.Texture.ShaderResourceView.Handle == null)
                return;

            fixed (SpriteVertex* vertices = _vertexUpload)
            {
                WriteSpriteVertices(vertices, item, 0);
                UpdateBuffer(_vertexBuffer, vertices, (uint)(sizeof(SpriteVertex) * 6));
            }

            _batchTextureSlots.Clear();
            _batchTextureSlots.Add(item.Texture);
            SubmitSpriteBatch(item, 1, _batchTextureSlots);
        }

        private void DrawSprites(IReadOnlyList<SpriteBatchItem> items, int start, int count)
        {
            if (count <= 0)
                return;

            SpriteBatchItem item = items[start];
            if (item.Texture.ShaderResourceView.Handle == null)
                return;

            _batchTextureSlots.Clear();
            fixed (SpriteVertex* vertices = _vertexUpload)
            {
                for (int i = 0; i < count; i++)
                {
                    SpriteBatchItem sprite = items[start + i];
                    int textureIndex = GetOrAddBatchTextureSlot(sprite.Texture);
                    WriteSpriteVertices(vertices + i * 6, sprite, textureIndex);
                }

                UpdateBuffer(_vertexBuffer, vertices, (uint)(sizeof(SpriteVertex) * 6 * count));
            }

            SubmitSpriteBatch(item, count, _batchTextureSlots);
        }

        private int GetOrAddBatchTextureSlot(SilkD3D11TextureResource texture)
        {
            for (int i = 0; i < _batchTextureSlots.Count; i++)
                if (ReferenceEquals(_batchTextureSlots[i], texture))
                    return i;

            if (_batchTextureSlots.Count >= MaxBatchTextures)
                throw new InvalidOperationException("Sprite batch exceeded the available texture slots.");

            _batchTextureSlots.Add(texture);
            return _batchTextureSlots.Count - 1;
        }

        private int GetCompatibleSpriteBatchCount(IReadOnlyList<SpriteBatchItem> items, int start)
        {
            SpriteBatchItem first = items[start];
            _batchTextureSlots.Clear();
            _batchTextureSlots.Add(first.Texture);

            int count = 1;
            while (start + count < items.Count && count < MaxSprites)
            {
                SpriteBatchItem next = items[start + count];
                if (next.Texture.ShaderResourceView.Handle == null || !CanBatchTogether(first, next))
                    break;

                if (!HasBatchTextureSlot(next.Texture))
                {
                    if (_batchTextureSlots.Count >= MaxBatchTextures)
                        break;

                    _batchTextureSlots.Add(next.Texture);
                }

                count++;
            }

            return count;
        }

        private bool HasBatchTextureSlot(SilkD3D11TextureResource texture)
        {
            for (int i = 0; i < _batchTextureSlots.Count; i++)
                if (ReferenceEquals(_batchTextureSlots[i], texture))
                    return true;

            return false;
        }

        private void SubmitSpriteBatch(SpriteBatchItem item, int spriteCount, IReadOnlyList<SilkD3D11TextureResource> textureSlots)
        {
            Matrix4x4 projection = Matrix4x4.Identity;
            Size drawingSize = GetDrawingSize(_currentTarget);
            projection.M11 = 2.0f / drawingSize.Width;
            projection.M22 = -2.0f / drawingSize.Height;
            projection.M41 = -1.0f;
            projection.M42 = 1.0f;
            projection = Matrix4x4.Transpose(projection);
            UpdateBuffer(_matrixBuffer, &projection, (uint)sizeof(Matrix4x4));

            EffectConstants effect = CreateEffectConstants(item);
            UpdateBuffer(_effectBuffer, &effect, (uint)sizeof(EffectConstants));

            uint stride = (uint)sizeof(SpriteVertex);
            uint offset = 0;
            ID3D11Buffer* vertexBuffer = _vertexBuffer.Handle;
            _deviceContext.IASetInputLayout(_inputLayout);
            _deviceContext.IASetPrimitiveTopology(D3DPrimitiveTopology.D3D11PrimitiveTopologyTrianglelist);
            _deviceContext.IASetVertexBuffers(0, 1, &vertexBuffer, &stride, &offset);
            ID3D11PixelShader* pixelShader = GetPixelShader(item.Effect).Handle;
            _deviceContext.VSSetShader(_vertexShader.Handle, (ID3D11ClassInstance**)null, 0);
            _deviceContext.PSSetShader(pixelShader, (ID3D11ClassInstance**)null, 0);
            ID3D11Buffer* matrixBuffer = _matrixBuffer.Handle;
            ID3D11Buffer* effectBuffer = _effectBuffer.Handle;
            _deviceContext.VSSetConstantBuffers(0, 1, &matrixBuffer);
            _deviceContext.PSSetConstantBuffers(1, 1, &effectBuffer);
            ID3D11ShaderResourceView** srvs = stackalloc ID3D11ShaderResourceView*[MaxBatchTextures];
            for (int i = 0; i < MaxBatchTextures; i++)
                srvs[i] = null;

            for (int i = 0; i < textureSlots.Count && i < MaxBatchTextures; i++)
                srvs[i] = textureSlots[i].ShaderResourceView.Handle;

            _deviceContext.PSSetShaderResources(0, MaxBatchTextures, srvs);
            bool useLinearSampler = !item.ForcePointSampling &&
                                    (_textureFilter == TextureFilterMode.Linear || UsesFractionalBackBufferScale(_currentTarget) || RenderingPipelineManager.CacheUsesFractionalScale || item.UseLinearSampling);
            ID3D11SamplerState* sampler = (useLinearSampler ? _linearSampler : _pointSampler).Handle;
            _deviceContext.PSSetSamplers(0, 1, &sampler);

            ApplyBlendState(item.BlendMode, item.BlendRate);
            RenderDiagnostics.Count(RenderDiagnostics.Counter.SpriteSubmissions);
            RenderDiagnostics.Count(RenderDiagnostics.Counter.SpritesSubmitted, spriteCount);
            _deviceContext.Draw((uint)(6 * spriteCount), 0);

            ID3D11ShaderResourceView** nullSrvs = stackalloc ID3D11ShaderResourceView*[MaxBatchTextures];
            for (int i = 0; i < MaxBatchTextures; i++)
                nullSrvs[i] = null;

            _deviceContext.PSSetShaderResources(0, MaxBatchTextures, nullSrvs);
            ID3D11Buffer* nullBuffer = null;
            _deviceContext.PSSetConstantBuffers(1, 1, &nullBuffer);
        }

        private static bool CanBatchTogether(SpriteBatchItem first, SpriteBatchItem next)
        {
            if (first.ForcePointSampling != next.ForcePointSampling)
                return false;

            if (!HasSameBlendState(first, next))
                return false;

            if (!HasCompatibleBatchEffect(first.Effect, next.Effect))
                return false;

            if ((first.Effect.HasValue || next.Effect.HasValue) &&
                first.Effect?.Mode != SpriteEffectMode.SolidShadowFill)
                return ReferenceEquals(first.Texture, next.Texture);

            return true;
        }

        private static bool HasSameBlendState(SpriteBatchItem first, SpriteBatchItem next)
        {
            return first.BlendMode == next.BlendMode && Math.Abs(first.BlendRate - next.BlendRate) <= float.Epsilon;
        }

        private static bool HasCompatibleBatchEffect(SpriteEffect? first, SpriteEffect? next)
        {
            if (!first.HasValue && !next.HasValue)
                return true;

            if (!first.HasValue || !next.HasValue)
                return false;

            if (first.Value.Mode != next.Value.Mode)
                return false;

            return first.Value.Mode == SpriteEffectMode.Grayscale ||
                   ((first.Value.Mode == SpriteEffectMode.SolidShadowFill || first.Value.Mode == SpriteEffectMode.UIUpscale) &&
                    Math.Abs(first.Value.Amount - next.Value.Amount) <= float.Epsilon);
        }

        private void DrawSolidRectangle(RectangleF rectangle, GdiColor colour, float opacity)
        {
            EnsureSolidTexture();
            DrawSprite(CreateSpriteBatchItem(_solidWhiteTexture, new Rectangle(0, 0, 1, 1), rectangle, Matrix3x2.Identity, colour, opacity, null, BlendMode.NONE, 1F));
        }

        private SpriteBatchItem CreateSpriteBatchItem(
            SilkD3D11TextureResource resource,
            Rectangle source,
            RectangleF destination,
            Matrix3x2 transform,
            GdiColor colour,
            float opacity,
            SpriteEffect? effect,
            BlendMode? blendMode = null,
            float? blendRate = null)
        {
            return new SpriteBatchItem(resource, source, destination, transform, colour, opacity, blendMode ?? GetActiveBlendMode(), blendRate ?? _blendRate, effect);
        }

        private BlendMode GetActiveBlendMode() => _blending ? _blendMode : BlendMode.NONE;

        private void FlushLinesIfNeeded()
        {
            if (_lineBatch.Count > 0)
            {
                RenderDiagnostics.Count(RenderDiagnostics.Counter.PendingLineFlushes);
                FlushLines();
            }
        }

        private void CreateDevice()
        {
            D3DFeatureLevel[] levels =
            [
                D3DFeatureLevel.Level111,
                D3DFeatureLevel.Level110,
                D3DFeatureLevel.Level101,
                D3DFeatureLevel.Level100
            ];

            ID3D11Device* device = null;
            ID3D11DeviceContext* context = null;
            D3DFeatureLevel selected = D3DFeatureLevel.Level110;
            fixed (D3DFeatureLevel* levelPtr = levels)
            {
                Check(_d3d.CreateDevice(null, D3DDriverType.Hardware, IntPtr.Zero, (uint)CreateDeviceFlag.BgraSupport, levelPtr, (uint)levels.Length, D3D11.SdkVersion, &device, &selected, &context), "create D3D11 device");
            }

            _device = new ComPtr<ID3D11Device>(device);
            _deviceContext = new ComPtr<ID3D11DeviceContext>(context);
            _factory = _dxgi.CreateDXGIFactory1<IDXGIFactory1>();
        }

        private void CreateSwapChain()
        {
            Size size = GetTargetSize();
            SwapChainDesc desc = new()
            {
                BufferDesc = new ModeDesc((uint)size.Width, (uint)size.Height, new Rational(60, 1), Format.FormatB8G8R8A8Unorm, ModeScanlineOrder.Unspecified, ModeScaling.Unspecified),
                SampleDesc = new SampleDesc(1, 0),
                BufferUsage = 0x20,
                BufferCount = 1,
                OutputWindow = _context.RenderTarget.Handle,
                Windowed = new Bool32(true),
                SwapEffect = SwapEffect.Discard,
                Flags = DxgiSwapChainFlagAllowModeSwitch
            };

            Check(_factory.CreateSwapChain(_device, ref desc, ref _swapChain), "create D3D11 swapchain");
        }

        private void CreateTargets()
        {
            DisposeTargets();
            CreateBackBuffer();
            _scratchTarget = CreateRenderTargetCore(_backBufferSize);
            _currentTarget = _backBufferTarget;
            SetD3DRenderTarget(_currentTarget);
        }

        private void CreateBackBuffer()
        {
            RenderingPipelineManager.InvalidateUICacheGeneration();
            ComPtr<ID3D11Texture2D> texture = default;
            texture = _swapChain.GetBuffer<ID3D11Texture2D>(0);
            Texture2DDesc desc;
            texture.GetDesc(&desc);
            _backBufferSize = new Size((int)desc.Width, (int)desc.Height);
            _backBufferTarget = CreateRenderTargetFromTexture(texture, _backBufferSize, true);
            _currentTarget = _backBufferTarget;
        }

        private void ResizeBackBufferIfNeeded(bool force = false)
        {
            Size size = GetTargetSize();
            if (!force && size == _backBufferSize)
                return;

            RecreateSwapChain();
        }

        private void RequestReset()
        {
            _resetRequested = true;
        }

        private void AttemptReset()
        {
            if (!_resetRequested)
                return;

            _resetRequested = false;
            RecreateSwapChain();
        }

        private void RecreateSwapChain()
        {
            EndSpriteBatch();
            FlushLines();
            InvalidateTextureCaches();
            DisposeTargets();

            if (IsSwapChainFullscreen())
                Check(_swapChain.SetFullscreenState(new Bool32(false), (IDXGIOutput*)null), "exit D3D11 fullscreen before resize");

            // Window sizing belongs to the caller. Rebuild resources for the current
            // target without reapplying the saved game resolution.

            _swapChain.Dispose();
            _swapChain = default;
            CreateSwapChain();
            CreateTargets();
        }

        private bool IsSwapChainFullscreen()
        {
            if (_swapChain.Handle == null)
                return false;

            int fullScreen = 0;
            IDXGIOutput* output = null;
            Check(_swapChain.GetFullscreenState(&fullScreen, &output), "query D3D11 fullscreen state");
            if (output != null)
                output->Release();
            return fullScreen != 0;
        }

        private void DisposeTargets()
        {
            UnbindBackBufferReferences();
            _scratchTarget?.Dispose();
            _scratchTarget = null;
            _backBufferTarget?.Dispose();
            _backBufferTarget = null;
            _currentTarget = null;
        }

        private void UnbindBackBufferReferences()
        {
            if (_deviceContext.Handle == null)
                return;

            ID3D11ShaderResourceView* nullSrv = null;
            _deviceContext.PSSetShaderResources(0, 1, &nullSrv);
            _deviceContext.OMSetRenderTargets(0, null, (ID3D11DepthStencilView*)null);
            _deviceContext.Flush();
        }

        private SilkD3D11RenderTarget CreateRenderTargetCore(Size size)
        {
            SilkD3D11TextureResource texture = CreateTextureCore(size, RenderTextureFormat.A8R8G8B8, true);
            return CreateRenderTargetFromTexture(texture, size, false);
        }

        private SilkD3D11RenderTarget CreateRenderTargetFromTexture(SilkD3D11TextureResource texture, Size size, bool isBackBuffer)
        {
            ID3D11Resource* resource = (ID3D11Resource*)texture.Texture.Handle;
            ID3D11RenderTargetView* viewPtr = null;
            Check(_device.CreateRenderTargetView(resource, (RenderTargetViewDesc*)null, &viewPtr), "create D3D11 render target view");
            ComPtr<ID3D11RenderTargetView> view = new(viewPtr);
            texture.RenderTargetView = view;
            return new SilkD3D11RenderTarget(texture, view, size, isBackBuffer);
        }

        private SilkD3D11RenderTarget CreateRenderTargetFromTexture(ComPtr<ID3D11Texture2D> texture, Size size, bool isBackBuffer)
        {
            SilkD3D11TextureResource resource = new(size, RenderTextureFormat.Bgra32, Format.FormatB8G8R8A8Unorm, texture, default, default, null);
            return CreateRenderTargetFromTexture(resource, size, isBackBuffer);
        }

        private SilkD3D11TextureResource CreateTextureCore(Size size, RenderTextureFormat format, bool renderTarget)
        {
            Size safeSize = new(Math.Max(1, size.Width), Math.Max(1, size.Height));
            Format dxFormat = ToDxgiFormat(format);
            Texture2DDesc desc = new()
            {
                Width = (uint)safeSize.Width,
                Height = (uint)safeSize.Height,
                MipLevels = 1,
                ArraySize = 1,
                Format = dxFormat,
                SampleDesc = new SampleDesc(1, 0),
                Usage = Usage.Default,
                BindFlags = (uint)(BindFlag.ShaderResource | (renderTarget ? BindFlag.RenderTarget : 0)),
                CPUAccessFlags = 0,
                MiscFlags = 0
            };

            ID3D11Texture2D* texturePtr = null;
            Check(_device.CreateTexture2D(ref desc, null, &texturePtr), "create D3D11 texture");
            ComPtr<ID3D11Texture2D> texture = new(texturePtr);
            ComPtr<ID3D11ShaderResourceView> srv = default;
            ID3D11Resource* resource = (ID3D11Resource*)texture.Handle;
            ID3D11ShaderResourceView* srvPtr = null;
            Check(_device.CreateShaderResourceView(resource, (ShaderResourceViewDesc*)null, &srvPtr), "create D3D11 shader resource view");
            srv = new ComPtr<ID3D11ShaderResourceView>(srvPtr);
            byte[] data = new byte[GetDataSize(safeSize, format)];
            return new SilkD3D11TextureResource(safeSize, format, dxFormat, texture, srv, default, data);
        }

        private void UploadTexture(SilkD3D11TextureResource resource)
        {
            fixed (byte* data = resource.Data)
            {
                _deviceContext.UpdateSubresource((ID3D11Resource*)resource.Texture.Handle, 0, (Box*)null, data, (uint)GetRowPitch(resource), 0);
            }
        }

        private void ReadTexture(SilkD3D11TextureResource resource)
        {
            EnsureStagingTexture(resource);
            _deviceContext.CopyResource((ID3D11Resource*)resource.StagingTexture.Handle, (ID3D11Resource*)resource.Texture.Handle);
            MappedSubresource mapped = default;
            Check(_deviceContext.Map((ID3D11Resource*)resource.StagingTexture.Handle, 0, D3DMap.Read, 0, &mapped), "map D3D11 staging texture");
            try
            {
                int rowPitch = GetRowPitch(resource);
                for (int y = 0; y < resource.Size.Height; y++)
                    Marshal.Copy((IntPtr)((byte*)mapped.PData + mapped.RowPitch * y), resource.Data, rowPitch * y, rowPitch);
            }
            finally
            {
                _deviceContext.Unmap((ID3D11Resource*)resource.StagingTexture.Handle, 0);
            }
        }

        private void EnsureStagingTexture(SilkD3D11TextureResource resource)
        {
            if (resource.StagingTexture.Handle != null)
                return;

            Texture2DDesc desc = new()
            {
                Width = (uint)resource.Size.Width,
                Height = (uint)resource.Size.Height,
                MipLevels = 1,
                ArraySize = 1,
                Format = resource.DxgiFormat,
                SampleDesc = new SampleDesc(1, 0),
                Usage = Usage.Staging,
                BindFlags = 0,
                CPUAccessFlags = (uint)CpuAccessFlag.Read,
                MiscFlags = 0
            };
            ComPtr<ID3D11Texture2D> staging = default;
            Check(_device.CreateTexture2D(ref desc, null, ref staging), "create D3D11 staging texture");
            resource.StagingTexture = staging;
        }

        private void CreateShadersAndState()
        {
            byte[] vsBlob = CompileShaderFromFile(SpriteShaderFileName, "VS", "vs_5_0");
            byte[] psBlob = CompileShaderFromFile(SpriteShaderFileName, "PS", "ps_5_0");
            byte[] outlineBlob = CompileShaderFromFile(OutlineShaderFileName, "PS_OUTLINE", "ps_5_0");
            byte[] grayscaleBlob = CompileShaderFromFile(GrayscaleShaderFileName, "PS_GRAY", "ps_5_0");
            byte[] colourGradeBlob = CompileShaderFromFile(ColourGradeShaderFileName, "PS_COLOUR_GRADE", "ps_5_0");
            byte[] shadowBlob = CompileShaderFromFile(DropShadowShaderFileName, "PS_SHADOW", "ps_5_0");
            byte[] solidShadowFillBlob = CompileShaderFromFile(SolidShadowFillShaderFileName, "PS_SOLID_SHADOW", "ps_5_0");

            ID3D11VertexShader* vertexShader = null;
            ID3D11PixelShader* pixelShader = null;
            ID3D11PixelShader* outlinePixelShader = null;
            ID3D11PixelShader* grayscalePixelShader = null;
            ID3D11PixelShader* colourGradePixelShader = null;
            ID3D11PixelShader* dropShadowPixelShader = null;
            ID3D11PixelShader* solidShadowFillPixelShader = null;
            fixed (byte* vsPointer = vsBlob)
            fixed (byte* psPointer = psBlob)
            fixed (byte* outlinePointer = outlineBlob)
            fixed (byte* grayscalePointer = grayscaleBlob)
            fixed (byte* colourGradePointer = colourGradeBlob)
            fixed (byte* shadowPointer = shadowBlob)
            fixed (byte* solidShadowFillPointer = solidShadowFillBlob)
            {
                Check(_device.CreateVertexShader(vsPointer, (nuint)vsBlob.Length, (ID3D11ClassLinkage*)null, &vertexShader), "create D3D11 vertex shader");
                Check(_device.CreatePixelShader(psPointer, (nuint)psBlob.Length, (ID3D11ClassLinkage*)null, &pixelShader), "create D3D11 pixel shader");
                Check(_device.CreatePixelShader(outlinePointer, (nuint)outlineBlob.Length, (ID3D11ClassLinkage*)null, &outlinePixelShader), "create D3D11 outline shader");
                Check(_device.CreatePixelShader(grayscalePointer, (nuint)grayscaleBlob.Length, (ID3D11ClassLinkage*)null, &grayscalePixelShader), "create D3D11 grayscale shader");
                Check(_device.CreatePixelShader(colourGradePointer, (nuint)colourGradeBlob.Length, (ID3D11ClassLinkage*)null, &colourGradePixelShader), "create D3D11 colour grade shader");
                Check(_device.CreatePixelShader(shadowPointer, (nuint)shadowBlob.Length, (ID3D11ClassLinkage*)null, &dropShadowPixelShader), "create D3D11 shadow shader");
                Check(_device.CreatePixelShader(solidShadowFillPointer, (nuint)solidShadowFillBlob.Length, (ID3D11ClassLinkage*)null, &solidShadowFillPixelShader), "create D3D11 solid shadow fill shader");
            }
            _vertexShader = new ComPtr<ID3D11VertexShader>(vertexShader);
            _pixelShader = new ComPtr<ID3D11PixelShader>(pixelShader);
            _outlinePixelShader = new ComPtr<ID3D11PixelShader>(outlinePixelShader);
            _grayscalePixelShader = new ComPtr<ID3D11PixelShader>(grayscalePixelShader);
            _colourGradePixelShader = new ComPtr<ID3D11PixelShader>(colourGradePixelShader);
            _dropShadowPixelShader = new ComPtr<ID3D11PixelShader>(dropShadowPixelShader);
            _solidShadowFillPixelShader = new ComPtr<ID3D11PixelShader>(solidShadowFillPixelShader);

            CreateInputLayout(vsBlob);
            CreateBuffer((uint)(sizeof(SpriteVertex) * MaxVertices), BindFlag.VertexBuffer, ref _vertexBuffer);
            CreateBuffer((uint)sizeof(Matrix4x4), BindFlag.ConstantBuffer, ref _matrixBuffer);
            CreateBuffer((uint)sizeof(EffectConstants), BindFlag.ConstantBuffer, ref _effectBuffer);
            CreateSamplers();
            CreateBlendStates();
        }

        private static byte[] CompileShaderFromFile(string fileName, string entryPoint, string target)
        {
            string path = FindShaderPath(fileName);
            if (path == null)
                throw new FileNotFoundException($"Unable to locate Silk D3D11 shader file '{fileName}'.");

            return CompileShader(File.ReadAllText(path), entryPoint, target, path);
        }

        private static string FindShaderPath(string fileName)
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
            string[] candidates =
            {
                Path.Combine(baseDirectory, "Rendering", "SilkD3D11", "Shaders", fileName),
                Path.Combine(AppContext.BaseDirectory, "Rendering", "SilkD3D11", "Shaders", fileName),
                Path.Combine("Rendering", "SilkD3D11", "Shaders", fileName),
                Path.Combine("RenderingCore", "Rendering", "SilkD3D11", "Shaders", fileName)
            };

            foreach (string candidate in candidates)
                if (File.Exists(candidate))
                    return candidate;

            return null;
        }

        private static byte[] CompileShader(string source, string entryPoint, string target, string sourceName)
        {
            byte[] sourceBytes = Encoding.UTF8.GetBytes(source);
            ID3DBlob code = null;
            ID3DBlob errors = null;

            fixed (byte* sourcePtr = sourceBytes)
            {
                int result = D3DCompile((IntPtr)sourcePtr, (UIntPtr)sourceBytes.Length, sourceName, IntPtr.Zero, IntPtr.Zero, entryPoint, target, 0, 0, out code, out errors);
                if (result < 0)
                {
                    string message = GetCompilerErrorMessage(errors);
                    ReleaseComObject(errors);
                    throw new InvalidOperationException(message);
                }
            }

            try
            {
                if (code == null)
                    throw new InvalidOperationException("Shader compiler returned a null bytecode blob.");

                IntPtr pointer = code.GetBufferPointer();
                if (pointer == IntPtr.Zero)
                    throw new InvalidOperationException("Shader compiler returned a bytecode blob with a null buffer.");

                int size = checked((int)code.GetBufferSize());
                if (size == 0)
                    throw new InvalidOperationException("Shader compiler returned an empty bytecode blob.");

                byte[] bytecode = new byte[size];
                Marshal.Copy(pointer, bytecode, 0, size);
                return bytecode;
            }
            finally
            {
                ReleaseComObject(errors);
                ReleaseComObject(code);
            }
        }

        private void CreateInputLayout(byte[] vsBlob)
        {
            byte* position = (byte*)Marshal.StringToHGlobalAnsi("POSITION");
            byte* texcoord = (byte*)Marshal.StringToHGlobalAnsi("TEXCOORD");
            byte* color = (byte*)Marshal.StringToHGlobalAnsi("COLOR");
            try
            {
                InputElementDesc* elements = stackalloc InputElementDesc[6];
                elements[0] = new InputElementDesc(position, 0, Format.FormatR32G32Float, 0, 0, InputClassification.PerVertexData, 0);
                elements[1] = new InputElementDesc(texcoord, 0, Format.FormatR32G32Float, 0, 8, InputClassification.PerVertexData, 0);
                elements[2] = new InputElementDesc(color, 0, Format.FormatR32G32B32A32Float, 0, 16, InputClassification.PerVertexData, 0);
                elements[3] = new InputElementDesc(texcoord, 1, Format.FormatR32Float, 0, 32, InputClassification.PerVertexData, 0);
                elements[4] = new InputElementDesc(texcoord, 2, Format.FormatR32G32B32A32Float, 0, 36, InputClassification.PerVertexData, 0);
                elements[5] = new InputElementDesc(texcoord, 3, Format.FormatR32G32Float, 0, 52, InputClassification.PerVertexData, 0);
                ID3D11InputLayout* inputLayout = null;
                fixed (byte* vsPointer = vsBlob)
                    Check(_device.CreateInputLayout(elements, 6, vsPointer, (nuint)vsBlob.Length, &inputLayout), "create D3D11 input layout");
                _inputLayout = new ComPtr<ID3D11InputLayout>(inputLayout);
            }
            finally
            {
                Marshal.FreeHGlobal((IntPtr)position);
                Marshal.FreeHGlobal((IntPtr)texcoord);
                Marshal.FreeHGlobal((IntPtr)color);
            }
        }

        private void CreateBuffer(uint size, BindFlag bindFlags, ref ComPtr<ID3D11Buffer> buffer)
        {
            BufferDesc desc = new()
            {
                ByteWidth = size,
                Usage = Usage.Dynamic,
                BindFlags = (uint)bindFlags,
                CPUAccessFlags = (uint)CpuAccessFlag.Write,
                MiscFlags = 0,
                StructureByteStride = 0
            };
            Check(_device.CreateBuffer(ref desc, null, ref buffer), "create D3D11 buffer");
        }

        private static string GetCompilerErrorMessage(ID3DBlob errors)
        {
            if (errors == null)
                return "Unknown shader compiler error.";

            IntPtr pointer = errors.GetBufferPointer();
            int size = checked((int)errors.GetBufferSize());
            if (pointer == IntPtr.Zero || size == 0)
                return "Unknown shader compiler error.";

            return Marshal.PtrToStringAnsi(pointer, size) ?? "Unknown shader compiler error.";
        }

        private static void ReleaseComObject(object comObject)
        {
            if (comObject != null)
                Marshal.ReleaseComObject(comObject);
        }

        private void CreateSamplers()
        {
            SamplerDesc desc = new()
            {
                Filter = Filter.MinMagMipPoint,
                AddressU = TextureAddressMode.Clamp,
                AddressV = TextureAddressMode.Clamp,
                AddressW = TextureAddressMode.Clamp,
                ComparisonFunc = ComparisonFunc.Never,
                MinLOD = 0,
                MaxLOD = float.MaxValue
            };
            ID3D11SamplerState* pointSampler = null;
            Check(_device.CreateSamplerState(ref desc, &pointSampler), "create D3D11 point sampler");
            _pointSampler = new ComPtr<ID3D11SamplerState>(pointSampler);
            desc.Filter = Filter.MinMagMipLinear;
            ID3D11SamplerState* linearSampler = null;
            Check(_device.CreateSamplerState(ref desc, &linearSampler), "create D3D11 linear sampler");
            _linearSampler = new ComPtr<ID3D11SamplerState>(linearSampler);
        }

        private void CreateBlendStates()
        {
            CreateBlendState(BlendMode.NONE, D3DBlend.One, D3DBlend.InvSrcAlpha, D3DBlend.One, D3DBlend.InvSrcAlpha);
            CreateBlendState(BlendMode.NORMAL, D3DBlend.InvDestColor, D3DBlend.One, D3DBlend.InvDestAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.LIGHT, D3DBlend.InvDestColor, D3DBlend.One, D3DBlend.InvDestAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.LIGHTINV, D3DBlend.InvDestColor, D3DBlend.One, D3DBlend.InvDestAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.INVNORMAL, D3DBlend.InvDestColor, D3DBlend.One, D3DBlend.InvDestAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.INVLIGHTINV, D3DBlend.InvDestColor, D3DBlend.One, D3DBlend.InvDestAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.INVCOLOR, D3DBlend.InvDestColor, D3DBlend.One, D3DBlend.InvDestAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.INVBACKGROUND, D3DBlend.InvDestColor, D3DBlend.One, D3DBlend.InvDestAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.INVLIGHT, D3DBlend.BlendFactor, D3DBlend.InvSrcColor, D3DBlend.BlendFactor, D3DBlend.InvSrcAlpha);
            CreateBlendState(BlendMode.COLORFY, D3DBlend.SrcAlpha, D3DBlend.One, D3DBlend.SrcAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.MASK, D3DBlend.Zero, D3DBlend.InvSrcAlpha, D3DBlend.Zero, D3DBlend.InvSrcAlpha);
            CreateBlendState(BlendMode.EFFECTMASK, D3DBlend.DestAlpha, D3DBlend.One, D3DBlend.DestAlpha, D3DBlend.One);
            CreateBlendState(BlendMode.HIGHLIGHT, D3DBlend.BlendFactor, D3DBlend.One, D3DBlend.BlendFactor, D3DBlend.One);
            CreateBlendState(BlendMode.LIGHTMAP, D3DBlend.Zero, D3DBlend.SrcColor, D3DBlend.Zero, D3DBlend.SrcAlpha);
            // Preserve world alpha while resolving colour-specific glow transmission.
            CreateBlendState(BlendMode.SUBTRACT_COLOUR, D3DBlend.One, D3DBlend.One, D3DBlend.Zero, D3DBlend.One, BlendOp.RevSubtract);
            CreateBlendState(BlendMode.ADD_COLOUR, D3DBlend.One, D3DBlend.One, D3DBlend.Zero, D3DBlend.One);
            CreateBlendState(BlendMode.ERASE_COLOUR, D3DBlend.Zero, D3DBlend.InvSrcColor, D3DBlend.Zero, D3DBlend.One);
        }

        private void CreateBlendState(BlendMode mode, D3DBlend source, D3DBlend destination, D3DBlend sourceAlpha, D3DBlend destinationAlpha, BlendOp colourOperation = BlendOp.Add)
        {
            BlendDesc desc = default;
            desc.RenderTarget[0].BlendEnable = new Bool32(true);
            desc.RenderTarget[0].SrcBlend = source;
            desc.RenderTarget[0].DestBlend = destination;
            desc.RenderTarget[0].BlendOp = colourOperation;
            desc.RenderTarget[0].SrcBlendAlpha = sourceAlpha;
            desc.RenderTarget[0].DestBlendAlpha = destinationAlpha;
            desc.RenderTarget[0].BlendOpAlpha = BlendOp.Add;
            desc.RenderTarget[0].RenderTargetWriteMask = (byte)ColorWriteEnable.All;

            ID3D11BlendState* blendStatePtr = null;
            Check(_device.CreateBlendState(ref desc, &blendStatePtr), "create D3D11 blend state");
            ComPtr<ID3D11BlendState> blendState = new(blendStatePtr);
            _blendStates[mode] = blendState;
        }

        private void ApplyBlendState(BlendMode mode, float blendRate)
        {
            if (!_blendStates.TryGetValue(mode, out ComPtr<ID3D11BlendState> blendState))
                blendState = _blendStates[BlendMode.NONE];

            Vector4 factor = new(blendRate, blendRate, blendRate, blendRate);
            _deviceContext.OMSetBlendState(blendState, (float*)&factor, uint.MaxValue);
        }

        private void SetD3DRenderTarget(SilkD3D11RenderTarget target)
        {
            if (target == null)
                return;

            ID3D11RenderTargetView* view = target.RenderTargetView.Handle;
            _deviceContext.OMSetRenderTargets(1, &view, (ID3D11DepthStencilView*)null);
            Viewport viewport = new(0, 0, target.Size.Width, target.Size.Height, 0, 1);
            _deviceContext.RSSetViewports(1, &viewport);
        }

        private void UpdateBuffer(ComPtr<ID3D11Buffer> buffer, void* data, uint size)
        {
            MappedSubresource mapped = default;
            Check(_deviceContext.Map((ID3D11Resource*)buffer.Handle, 0, D3DMap.WriteDiscard, 0, &mapped), "map D3D11 buffer");
            System.Buffer.MemoryCopy(data, mapped.PData, size, size);
            _deviceContext.Unmap((ID3D11Resource*)buffer.Handle, 0);
        }

        private void LoadTextures()
        {
            _paletteData = ColourPaletteHelper.LoadPaletteData();
            _colourPalette = CreateTextureCore(new Size(ColourPaletteHelper.PaletteWidth, ColourPaletteHelper.PaletteHeight), RenderTextureFormat.A8R8G8B8, false);
            Buffer.BlockCopy(_paletteData, 0, _colourPalette.Data, 0, _paletteData.Length);
            UploadTexture(_colourPalette);

            _lightData ??= LightGenerator.CreateLightData(LightWidth, LightHeight);
            _lightTexture = CreateTextureCore(new Size(LightWidth, LightHeight), RenderTextureFormat.A8R8G8B8, false);
            Buffer.BlockCopy(_lightData, 0, _lightTexture.Data, 0, _lightData.Length);
            UploadTexture(_lightTexture);

            _poisonTexture = CreateTextureCore(new Size(PoisonSize, PoisonSize), RenderTextureFormat.A8R8G8B8, false);
            for (int y = 0; y < PoisonSize; y++)
            {
                for (int x = 0; x < PoisonSize; x++)
                {
                    Color colour = x == 0 || y == 0 || x == PoisonSize - 1 || y == PoisonSize - 1 ? Color.Black : Color.White;
                    int index = (y * PoisonSize + x) * 4;

                    _poisonTexture.Data[index] = colour.B;
                    _poisonTexture.Data[index + 1] = colour.G;
                    _poisonTexture.Data[index + 2] = colour.R;
                    _poisonTexture.Data[index + 3] = colour.A;
                }
            }
            UploadTexture(_poisonTexture);
        }

        private void EnsureSolidTexture()
        {
            if (_solidWhiteTexture != null)
                return;

            _solidWhiteTexture = CreateTextureCore(new Size(1, 1), RenderTextureFormat.A8R8G8B8, false);
            _solidWhiteTexture.Data[0] = 255;
            _solidWhiteTexture.Data[1] = 255;
            _solidWhiteTexture.Data[2] = 255;
            _solidWhiteTexture.Data[3] = 255;
            UploadTexture(_solidWhiteTexture);
        }

        private void EnsureScratchTargetSize()
        {
            Size size = GetTargetSize();
            if (_scratchTarget != null && _scratchTarget.Size == size)
                return;

            _scratchTarget?.Dispose();
            _scratchTarget = CreateRenderTargetCore(size);
        }

        private bool TryGetTexture(RenderTexture texture, out SilkD3D11TextureResource resource)
        {
            resource = texture.NativeHandle switch
            {
                SilkD3D11TextureResource d3dTexture => d3dTexture,
                SilkD3D11RenderTarget target => target.Texture,
                _ => null
            };

            return resource != null;
        }

        private static void WriteSpriteVertices(SpriteVertex* vertices, SpriteBatchItem item, int textureIndex)
        {
            float left = item.Destination.Left;
            float right = item.Destination.Right;
            float top = item.Destination.Top;
            float bottom = item.Destination.Bottom;
            float u1 = item.Source.Left / (float)item.Texture.Size.Width;
            float v1 = item.Source.Top / (float)item.Texture.Size.Height;
            float u2 = item.Source.Right / (float)item.Texture.Size.Width;
            float v2 = item.Source.Bottom / (float)item.Texture.Size.Height;

            if (item.Effect.HasValue && item.Effect.Value.GeometryExpand > 0)
            {
                float expand = item.Effect.Value.GeometryExpand;
                left -= expand;
                right += expand;
                top -= expand;
                bottom += expand;

                if (item.Effect.Value.ExpandUvs)
                {
                    u1 -= expand / item.Texture.Size.Width;
                    v1 -= expand / item.Texture.Size.Height;
                    u2 += expand / item.Texture.Size.Width;
                    v2 += expand / item.Texture.Size.Height;
                }
            }

            Vector2 p0 = Vector2.Transform(new Vector2(left, top), item.Transform);
            Vector2 p1 = Vector2.Transform(new Vector2(right, top), item.Transform);
            Vector2 p2 = Vector2.Transform(new Vector2(right, bottom), item.Transform);
            Vector2 p3 = Vector2.Transform(new Vector2(left, bottom), item.Transform);
            Vector4 colour = ToPremultipliedVector(item.Colour, item.Opacity);
            Vector4 sourceUv = ToSourceUv(item.Source, item.Texture.Size);
            Vector2 textureSize = new(item.Texture.Size.Width, item.Texture.Size.Height);

            vertices[0] = new SpriteVertex(p0, new Vector2(u1, v1), colour, textureIndex, sourceUv, textureSize);
            vertices[1] = new SpriteVertex(p1, new Vector2(u2, v1), colour, textureIndex, sourceUv, textureSize);
            vertices[2] = new SpriteVertex(p2, new Vector2(u2, v2), colour, textureIndex, sourceUv, textureSize);
            vertices[3] = vertices[0];
            vertices[4] = vertices[2];
            vertices[5] = new SpriteVertex(p3, new Vector2(u1, v2), colour, textureIndex, sourceUv, textureSize);
        }

        private EffectConstants CreateEffectConstants(SpriteBatchItem item)
        {
            SpriteEffect effect = item.Effect ?? default;
            Vector4 outlineColour = effect.EffectColour ?? (effect.Mode == SpriteEffectMode.None ? Vector4.Zero : ToColorVector(item.Colour));
            if (effect.Mode == SpriteEffectMode.DropShadow)
            {
                return new EffectConstants
                {
                    Source = effect.Source,
                    OutlineColour = outlineColour,
                    Effect = new Vector4((float)effect.Mode, effect.Amount, effect.Extra ?? 1F, 0F)
                };
            }

            return new EffectConstants
            {
                Source = effect.Source == Vector4.Zero ? ToSourceUv(item.Source, item.Texture.Size) : effect.Source,
                OutlineColour = outlineColour,
                Effect = new Vector4((float)effect.Mode, effect.Amount, effect.TextureSize.Width, effect.TextureSize.Height)
            };
        }

        private ComPtr<ID3D11PixelShader> GetPixelShader(SpriteEffect? effect)
        {
            if (!effect.HasValue)
                return _pixelShader;

            return effect.Value.Mode switch
            {
                SpriteEffectMode.Grayscale => _grayscalePixelShader,
                SpriteEffectMode.Outline => _outlinePixelShader,
                SpriteEffectMode.DropShadow => _dropShadowPixelShader,
                SpriteEffectMode.SolidShadowFill => _solidShadowFillPixelShader,
                SpriteEffectMode.ColourGrade or SpriteEffectMode.UIUpscale => _colourGradePixelShader,
                _ => _pixelShader
            };
        }

        private Size GetTargetSize()
        {
            Size size = _context.RenderTarget.ClientSize;
            if (RenderingPipelineManager.HostSettings.FullScreen)
            {
                Screen screen = RenderingPipelineManager.GetSelectedScreen();
                size = RenderingPipelineManager.GetMonitorDisplayBounds(screen.DeviceName, screen.Bounds).Size;
            }

            if (size.Width <= 0 || size.Height <= 0)
                size = RenderingPipelineManager.HostSettings.GameSize;

            return new Size(Math.Max(1, size.Width), Math.Max(1, size.Height));
        }

        private Size GetDrawingSize(SilkD3D11RenderTarget target)
        {
            if (target != null && target.IsBackBuffer)
            {
                Size logicalSize = RenderingPipelineManager.HostSettings.ActiveSceneSize;
                return new Size(Math.Max(1, logicalSize.Width), Math.Max(1, logicalSize.Height));
            }

            return target?.Size ?? new Size(1, 1);
        }

        private bool UsesFractionalBackBufferScale(SilkD3D11RenderTarget target)
        {
            if (target?.IsBackBuffer != true)
                return false;

            Size logicalSize = GetDrawingSize(target);
            float scaleX = target.Size.Width / (float)logicalSize.Width;
            float scaleY = target.Size.Height / (float)logicalSize.Height;
            return Math.Abs(scaleX - MathF.Round(scaleX)) > 0.001F ||
                   Math.Abs(scaleY - MathF.Round(scaleY)) > 0.001F;
        }

        private void ApplyWindowStyle()
        {
            if (_context?.RenderTarget is not Form form)
                return;

            bool fullScreen = RenderingPipelineManager.HostSettings.FullScreen || RenderingPipelineManager.HostSettings.Borderless;
            form.FormBorderStyle = fullScreen ? FormBorderStyle.None : FormBorderStyle.FixedSingle;
            form.ControlBox = !fullScreen;
            form.TopMost = RenderingPipelineManager.HostSettings.FullScreen;
        }

        private void ApplyWindowBounds(bool forceCenter = false)
        {
            if (_context?.RenderTarget is not Form form)
                return;

            if (RenderingPipelineManager.HostSettings.FullScreen)
            {
                Screen screen = RenderingPipelineManager.GetSelectedScreen();
                string deviceName = screen.DeviceName;
                Size physicalSize = RenderingPipelineManager.HostSettings.ScaleToPhysical(RenderingPipelineManager.HostSettings.GameSize, screen);

                if (!_displayMode.Apply(screen, physicalSize))
                    return;

                screen = DisplayModeManager.GetScreenByDeviceName(deviceName, RenderingPipelineManager.GetSelectedScreen());
                form.StartPosition = FormStartPosition.Manual;
                form.Bounds = RenderingPipelineManager.GetMonitorDisplayBounds(deviceName, screen.Bounds);
                return;
            }

            _displayMode.Restore();

            Screen selectedScreen = RenderingPipelineManager.GetSelectedScreen();
            form.ClientSize = RenderingPipelineManager.HostSettings.ScaleToPhysical(RenderingPipelineManager.HostSettings.GameSize, selectedScreen);
            CenterOnSelectedMonitor(forceCenter);
        }

        private void CenterOnSelectedMonitor(bool force)
        {
            if (_context?.RenderTarget is not Form form)
                return;

            Screen screen = RenderingPipelineManager.GetSelectedScreen();
            if (!force && !RenderingPipelineManager.HostSettings.FullScreen && !RenderingPipelineManager.HostSettings.Borderless && screen.Bounds.Contains(form.Bounds))
                return;

            Rectangle bounds = screen.Bounds;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(bounds.X + (bounds.Width - form.Width) / 2, bounds.Y + (bounds.Height - form.Height) / 2);
        }

        private static bool AppStillIdle => !PeekMessage(out PeekMsg msg, IntPtr.Zero, 0, 0, 0);

        [DllImport("User32.dll", CharSet = CharSet.Auto)]
        private static extern bool PeekMessage(out PeekMsg msg, IntPtr hWnd, uint messageFilterMin, uint messageFilterMax, uint flags);

        [StructLayout(LayoutKind.Sequential)]
        private struct PeekMsg
        {
            private readonly IntPtr HWnd;
            private readonly WinFormsMessage Msg;
            private readonly IntPtr WParam;
            private readonly IntPtr LParam;
            private readonly uint Time;
            private readonly Point P;
        }

        private static float HueToRgb(float p, float q, float t)
        {
            if (t < 0F) t += 1F;
            if (t > 1F) t -= 1F;
            if (t < 1F / 6F) return p + (q - p) * 6F * t;
            if (t < 1F / 2F) return q;
            if (t < 2F / 3F) return p + (q - p) * (2F / 3F - t) * 6F;
            return p;
        }

        private static Vector4 ToSourceUv(Rectangle source, Size size) =>
            new(source.Left / (float)size.Width, source.Top / (float)size.Height, source.Right / (float)size.Width, source.Bottom / (float)size.Height);

        private static Vector4 ToPremultipliedVector(GdiColor colour, float opacity)
        {
            float alpha = colour.A / 255F * opacity;
            return new Vector4(colour.R / 255F, colour.G / 255F, colour.B / 255F, alpha);
        }

        private static Vector4 ToColorVector(GdiColor colour) => new(colour.R / 255F, colour.G / 255F, colour.B / 255F, colour.A / 255F);

        private static float Snap(float value) => (float)Math.Floor(value) + 0.5F;

        private static Format ToDxgiFormat(RenderTextureFormat format) => format switch
        {
            RenderTextureFormat.Dxt1 => Format.FormatBC1Unorm,
            RenderTextureFormat.Dxt5 => Format.FormatBC3Unorm,
            RenderTextureFormat.Bc7 => Format.FormatBC7Unorm,
            _ => Format.FormatB8G8R8A8Unorm
        };

        private static int GetDataSize(Size size, RenderTextureFormat format)
        {
            if (format == RenderTextureFormat.Dxt1)
                return ((size.Width + 3) / 4) * ((size.Height + 3) / 4) * 8;
            if (format == RenderTextureFormat.Dxt5 || format == RenderTextureFormat.Bc7)
                return ((size.Width + 3) / 4) * ((size.Height + 3) / 4) * 16;
            return size.Width * size.Height * 4;
        }

        private static int GetRowPitch(SilkD3D11TextureResource resource)
        {
            if (resource.Format == RenderTextureFormat.Dxt1)
                return ((resource.Size.Width + 3) / 4) * 8;
            if (resource.Format == RenderTextureFormat.Dxt5 || resource.Format == RenderTextureFormat.Bc7)
                return ((resource.Size.Width + 3) / 4) * 16;
            return resource.Size.Width * 4;
        }

        private static void Check(int result, string operation)
        {
            if (result < 0)
                throw new InvalidOperationException($"{operation} failed with HRESULT 0x{result:X8}.");
        }

        [StructLayout(LayoutKind.Sequential)]
        private readonly struct SpriteVertex
        {
            public readonly Vector2 Position;
            public readonly Vector2 TexCoord;
            public readonly Vector4 Colour;
            public readonly float TextureIndex;
            public readonly Vector4 SourceUv;
            public readonly Vector2 TextureSize;

            public SpriteVertex(Vector2 position, Vector2 texCoord, Vector4 colour, float textureIndex, Vector4 sourceUv, Vector2 textureSize)
            {
                Position = position;
                TexCoord = texCoord;
                Colour = colour;
                TextureIndex = textureIndex;
                SourceUv = sourceUv;
                TextureSize = textureSize;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct EffectConstants
        {
            public Vector4 Source;
            public Vector4 OutlineColour;
            public Vector4 Effect;
            public Vector4 Padding;
        }

        private readonly struct SpriteBatchItem
        {
            public readonly SilkD3D11TextureResource Texture;
            public readonly Rectangle Source;
            public readonly RectangleF Destination;
            public readonly Matrix3x2 Transform;
            public readonly GdiColor Colour;
            public readonly float Opacity;
            public readonly BlendMode BlendMode;
            public readonly float BlendRate;
            public readonly SpriteEffect? Effect;
            public readonly bool ForcePointSampling;
            public readonly bool UseLinearSampling;

            public SpriteBatchItem(SilkD3D11TextureResource texture, Rectangle source, RectangleF destination, Matrix3x2 transform, GdiColor colour, float opacity, BlendMode blendMode, float blendRate, SpriteEffect? effect)
            {
                Texture = texture;
                Source = source;
                Destination = destination;
                Transform = transform;
                Colour = colour;
                Opacity = opacity;
                BlendMode = blendMode;
                BlendRate = blendRate;
                Effect = effect;
                ForcePointSampling = RenderingPipelineManager.ForcePointSampling;
                UseLinearSampling = RenderingPipelineManager.UsesFractionalUIScale;
            }
        }

        private readonly struct SpriteEffect
        {
            public readonly SpriteEffectMode Mode;
            public readonly float Amount;
            public readonly Size TextureSize;
            public readonly Vector4 Source;
            public readonly float? Extra;
            public readonly float GeometryExpand;
            public readonly bool ExpandUvs;
            public readonly Vector4? EffectColour;

            public SpriteEffect(SpriteEffectMode mode, float amount, Size textureSize, Vector4 source, float? extra, float geometryExpand = 0F, bool expandUvs = false, Vector4? effectColour = null)
            {
                Mode = mode;
                Amount = amount;
                TextureSize = textureSize;
                Source = source;
                Extra = extra;
                GeometryExpand = geometryExpand;
                ExpandUvs = expandUvs;
                EffectColour = effectColour;
            }
        }

        private readonly struct LineBatchItem
        {
            public readonly IReadOnlyList<LinePoint> Points;
            public readonly GdiColor Colour;
            public readonly float Width;
            public readonly float Opacity;

            public LineBatchItem(IReadOnlyList<LinePoint> points, GdiColor colour, float width, float opacity)
            {
                Points = points;
                Colour = colour;
                Width = width;
                Opacity = opacity;
            }
        }

        private sealed class SilkD3D11TextureResource : IDisposable
        {
            public SilkD3D11TextureResource(Size size, RenderTextureFormat format, Format dxgiFormat, ComPtr<ID3D11Texture2D> texture, ComPtr<ID3D11ShaderResourceView> shaderResourceView, ComPtr<ID3D11RenderTargetView> renderTargetView, byte[] data)
            {
                Size = size;
                Format = format;
                DxgiFormat = dxgiFormat;
                Texture = texture;
                ShaderResourceView = shaderResourceView;
                RenderTargetView = renderTargetView;
                Data = data ?? new byte[GetDataSize(size, format)];
            }

            public Size Size { get; }
            public RenderTextureFormat Format { get; }
            public Format DxgiFormat { get; }
            public ComPtr<ID3D11Texture2D> Texture;
            public ComPtr<ID3D11Texture2D> StagingTexture;
            public ComPtr<ID3D11ShaderResourceView> ShaderResourceView;
            public ComPtr<ID3D11RenderTargetView> RenderTargetView;
            public byte[] Data { get; }

            public void Dispose()
            {
                RenderTargetView.Dispose();
                ShaderResourceView.Dispose();
                StagingTexture.Dispose();
                Texture.Dispose();
            }
        }

        private sealed class SilkD3D11RenderTarget : IDisposable
        {
            public SilkD3D11RenderTarget(SilkD3D11TextureResource texture, ComPtr<ID3D11RenderTargetView> renderTargetView, Size size, bool isBackBuffer)
            {
                Texture = texture;
                RenderTargetView = renderTargetView;
                Size = size;
                IsBackBuffer = isBackBuffer;
            }

            public SilkD3D11TextureResource Texture { get; }
            public ComPtr<ID3D11RenderTargetView> RenderTargetView;
            public Size Size { get; }
            public bool IsBackBuffer { get; }

            public void Dispose()
            {
                Texture.Dispose();
            }
        }

    }
}
