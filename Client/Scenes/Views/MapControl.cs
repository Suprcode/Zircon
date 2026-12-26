using Client.Controls;
using Client.Envir;
using Client.Models;
using Client.Models.Particles;
using Library;
using Library.SystemModels;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using C = Library.Network.ClientPackets;

//Cleaned
namespace Client.Scenes.Views
{
    public sealed partial class MapControl : DXControl
    {
        #region Properties

        public static UserObject User => GameScene.Game.User;

        #region MapInformation

        public MapInfo MapInfo
        {
            get => _MapInfo;
            set
            {
                if (_MapInfo == value) return;

                MapInfo oldValue = _MapInfo;
                _MapInfo = value;

                OnMapInfoChanged(oldValue, value);
            }
        }
        private MapInfo _MapInfo;

        public InstanceInfo InstanceInfo
        {
            get => _InstanceInfo;
            set
            {
                if (_InstanceInfo == value) return;

                InstanceInfo oldValue = _InstanceInfo;
                _InstanceInfo = value;
                OnInstanceInfoChanged(oldValue, value);
            }
        }
        private InstanceInfo _InstanceInfo;
        public void OnInstanceInfoChanged(InstanceInfo oValue, InstanceInfo nValue)
        {
            MapInfoChanged?.Invoke(this, EventArgs.Empty);
        }

        public event EventHandler<EventArgs> MapInfoChanged;
        public void OnMapInfoChanged(MapInfo oValue, MapInfo nValue)
        {
            TextureValid = false;
            LoadMap();

            if (oValue != null)
            {
                if (nValue == null || nValue.Music != oValue.Music)
                    DXSoundManager.Stop(oValue.Music);
            }

            if (nValue != null)
                DXSoundManager.Play(nValue.Music);

            UpdateWeather();
            LLayer.UpdateLights();
            MapInfoChanged?.Invoke(this, EventArgs.Empty);
        }

        #endregion

        #region Animation

        public int Animation
        {
            get => _Animation;
            set
            {
                if (_Animation == value) return;

                int oldValue = _Animation;
                _Animation = value;

                OnAnimationChanged(oldValue, value);
            }
        }
        private int _Animation;
        public event EventHandler<EventArgs> AnimationChanged;
        public void OnAnimationChanged(int oValue, int nValue)
        {
            AnimationChanged?.Invoke(this, EventArgs.Empty);
            TextureValid = false;
        }



        #endregion


        #region MouseLocation

        public Point MouseLocation
        {
            get => _MouseLocation;
            set
            {
                if (_MouseLocation == value) return;

                Point oldValue = _MouseLocation;
                _MouseLocation = value;

                OnMouseLocationChanged(oldValue, value);
            }
        }
        private Point _MouseLocation;
        public event EventHandler<EventArgs> MouseLocationChanged;
        public void OnMouseLocationChanged(Point oValue, Point nValue)
        {
            MouseLocationChanged?.Invoke(this, EventArgs.Empty);
            UpdateMapLocation();
        }

        #endregion

        public override void OnSizeChanged(Size oValue, Size nValue)
        {
            base.OnSizeChanged(oValue, nValue);

            if (FLayer != null)
                FLayer.Size = Size;

            if (LLayer != null)
                LLayer.Size = Size;


            OffSetX = Size.Width / 2 / CellWidth;
            OffSetY = Size.Height / 2 / CellHeight;
            PixelOffsetX = (Size.Width - CellWidth) / 2 - OffSetX * CellWidth;
            PixelOffsetY = (Size.Height - CellHeight) / 2 - OffSetY * CellHeight - ManualHeightOffset;
        }

        public MouseButtons MapButtons;
        public Point MapLocation;

        public bool Mining;
        public Point MiningPoint;
        public MirDirection MiningDirection;

        public FishingState FishingState;
        public Point FloatLocation;
        public MirDirection FishingDirection;
        public bool AutoCast;

        public TamingState TamingState;
        public MonsterObject TamingObject;
        public uint TamingObjectID;

        public Floor FLayer;
        public Light LLayer;

        public bool ShadowPixelShaderEnabled { get; set; } = true;

        public Cell[,] Cells;
        public int Width, Height;

        public List<DXControl> MapInfoObjects = new List<DXControl>();
        public List<MapObject> Objects = new List<MapObject>();
        public List<MirEffect> Effects = new List<MirEffect>();
        public List<Models.Particles.ParticleEmitter> ParticleEffects = new List<Models.Particles.ParticleEmitter>();

        public const int CellWidth = 48, CellHeight = 32;
        public const int ManualHeightOffset = 34;

        public int ViewRangeX = 12, ViewRangeY = 24;

        public static int OffSetX;
        public static int OffSetY;
        public static int PixelOffsetX;
        public static int PixelOffsetY;


        #endregion

        public MapControl()
        {
            DrawTexture = true;

            BackColour = Color.Empty;

            FLayer = new Floor { Parent = this, Size = Size };
            LLayer = new Light { Parent = this, Location = new Point(-GameScene.Game.Location.X, -GameScene.Game.Location.Y), Size = Size };
        }

        #region Methods

        protected override void OnClearTexture()
        {
            worldNamesValid = false;
            base.OnClearTexture();

            if (!Visible) return;

            DrawBackground();

            if (FLayer.TextureValid)
            {
                RenderTexture floorTexture = FLayer.ControlTexture;
                Rectangle floorSource = new Rectangle(0, 0, FLayer.TextureSize.Width, FLayer.TextureSize.Height);
                RectangleF floorDestination = new RectangleF(0F, 0F, FLayer.TextureSize.Width, FLayer.TextureSize.Height);
                RenderingPipelineManager.DrawTexture(floorTexture, floorSource, floorDestination, Color.White);
            }

            if (Config.DrawEffects)
            {
                foreach (MirEffect ob in Effects)
                {
                    if (ob.DrawType != DrawType.Floor) continue;

                    ob.Draw();
                }
            }

            DrawObjects();

            // Draw only the hover border above all foreground map tiles.
            if (MapObject.MouseObject != null && !MapObject.MouseObject.Dead)
                MapObject.MouseObject.DrawOutline();

            if (MapObject.MouseObject != null && !MapObject.MouseObject.Dead) // && MapObject.MouseObject != MapObject.TargetObject)
                MapObject.MouseObject.DrawBlend();

            if (Config.DrawEffects)
            {
                foreach (MirEffect ob in Effects)
                {
                    if (ob.DrawType != DrawType.Final) continue;

                    ob.Draw();
                }
            }

            RenderingPipelineManager.FlushSprite();

            bool previousBlendEnabled = RenderingPipelineManager.IsBlending();
            float previousBlendRate = RenderingPipelineManager.GetBlendRate();
            BlendMode previousBlendMode = RenderingPipelineManager.GetBlendMode();

            RenderingPipelineManager.SetBlend(true, 1F, BlendMode.LIGHTMAP);

            if (LLayer.TextureValid)
            {
                RenderTexture lightLayerTexture = LLayer.ControlTexture;
                Rectangle lightLayerSource = new Rectangle(0, 0, LLayer.TextureSize.Width, LLayer.TextureSize.Height);
                RectangleF lightLayerDestination = new RectangleF(0F, 0F, LLayer.TextureSize.Width, LLayer.TextureSize.Height);
                RenderingPipelineManager.DrawTexture(lightLayerTexture, lightLayerSource, lightLayerDestination, Color.White);
            }

            RenderingPipelineManager.SetBlend(previousBlendEnabled, previousBlendRate, previousBlendMode);
        }

        private void DrawWorldOverlays()
        {
            RenderingPipelineManager.PushUIScale(GameScene.Game.UIScale);
            try
            {
                DrawWorldNames();

                if (MapObject.MouseObject != null && MapObject.MouseObject.Race != ObjectType.Item)
                {
                    SetWorldOverlayScaleOrigin(MapObject.MouseObject);
                    MapObject.MouseObject.DrawName();
                }

                foreach (MapObject ob in HasGroundItems ? statusOverlayObjects : Objects)
                {
                    SetWorldOverlayScaleOrigin(ob);
                    ob.DrawChat();
                    ob.DrawPoison();
                    ob.DrawHealth();
                }

                if (Config.ShowDamageNumbers)
                    foreach (MapObject ob in HasGroundItems ? statusOverlayObjects : Objects)
                    {
                        SetWorldOverlayScaleOrigin(ob);
                        ob.DrawDamage();
                    }
            }
            finally
            {
                RenderingPipelineManager.PopUIScale();
            }

            if (HasGroundItems && MapLocation.X >= 0 && MapLocation.X < Width && MapLocation.Y >= 0 && MapLocation.Y < Height)
            {
                Cell cell = Cells[MapLocation.X, MapLocation.Y];
                DrawLootFocus(cell);
            }
        }

        private static void SetWorldOverlayScaleOrigin(MapObject ob)
        {
            RenderingPipelineManager.SetUIScaleOrigin(new PointF(ob.DrawX + CellWidth / 2F, ob.DrawY + CellHeight / 2F));
        }

        protected override void DrawControl()
        {
            if (!TextureValid)
                CreateTexture();

            // Only reconstruct the completed world. Names and UI render separately.
            SizeF pixel = RenderingPipelineManager.GetBackBufferPixelSize();
            TextureUpscaleMode mode = pixel.Width < 1F && pixel.Height < 1F && Config.TextureUpscaling is >= 1 and <= 3
                ? (TextureUpscaleMode)Config.TextureUpscaling
                : TextureUpscaleMode.Original;
            bool gradeEnabled = Config.ColourGrading && MapInfo != null;
            if (!TextureValid || (!gradeEnabled && mode == TextureUpscaleMode.Original))
            {
                DrawMapTexture();
                return;
            }

            ColourGradePreset grade = gradeEnabled ? GetColourGradePreset() : new ColourGradePreset(0F, 1F, 1F, Color.White, 0F);
            RenderingPipelineManager.EnableColourGradeEffect(grade.Exposure, grade.Contrast, grade.Saturation, grade.Tint, grade.TintStrength, mode);

            try
            {
                DrawMapTexture();
            }
            finally
            {
                RenderingPipelineManager.DisableSpriteShaderEffect();
            }
        }

        private void DrawMapTexture()
        {
            if (!ControlTexture.IsValid || TextureSize.Width <= 0 || TextureSize.Height <= 0)
                return;

            RenderingPipelineManager.DrawTexture(
                ControlTexture,
                new Rectangle(Point.Empty, TextureSize),
                new RectangleF(DisplayArea.X, DisplayArea.Y, DisplayArea.Width, DisplayArea.Height),
                IsEnabled ? Color.White : Color.FromArgb(75, 75, 75));
        }

        private ColourGradePreset GetColourGradePreset()
        {
            switch (MapInfo.Light)
            {
                case LightSetting.Night:
                    return new ColourGradePreset(0.04F, 1.025F, 0.94F, Color.FromArgb(226, 238, 255), 0.11F);
                case LightSetting.Twilight:
                    return new ColourGradePreset(0.02F, 1.035F, 0.98F, Color.FromArgb(255, 242, 228), 0.06F);
                case LightSetting.Light:
                    return new ColourGradePreset(0.015F, 1.035F, 1.02F, Color.White, 0F);
            }

            switch (GameScene.Game.TimeOfDay)
            {
                case TimeOfDay.Dawn:
                    return new ColourGradePreset(0.025F, 1.03F, 1F, Color.FromArgb(255, 241, 224), 0.07F);
                case TimeOfDay.Dusk:
                    return new ColourGradePreset(0.015F, 1.04F, 0.98F, Color.FromArgb(255, 235, 218), 0.08F);
                case TimeOfDay.Night:
                    return new ColourGradePreset(0.04F, 1.025F, 0.94F, Color.FromArgb(226, 238, 255), 0.11F);
                default:
                    return new ColourGradePreset(0.015F, 1.035F, 1.02F, Color.White, 0F);
            }
        }

        private readonly struct ColourGradePreset
        {
            public float Exposure { get; }
            public float Contrast { get; }
            public float Saturation { get; }
            public Color Tint { get; }
            public float TintStrength { get; }

            public ColourGradePreset(float exposure, float contrast, float saturation, Color tint, float tintStrength)
            {
                Exposure = exposure;
                Contrast = contrast;
                Saturation = saturation;
                Tint = tint;
                TintStrength = tintStrength;
            }
        }

        public override void Draw()
        {
            if (!IsVisible || Size.Width == 0 || Size.Height == 0) return;

            FLayer.CheckTexture();
            LLayer.CheckTexture();

            OnBeforeDraw();

            DrawControl();

            DrawWorldOverlays();

            DrawBorder();
            OnAfterDraw();
        }

        private void DrawBackground()
        {
            if (MapInfo.Background <= 0) return;

            if (!CEnvir.LibraryList.TryGetValue(LibraryFile.Background, out MirLibrary library)) return;

            if (!library.TryGetTexture(MapInfo.Background, ImageType.Image, out _, out var texture, out var sourceRectangle)) return;

            PresentTexture(texture, sourceRectangle, Parent, DisplayArea, Color.White, this, 0, 0, 1F);
        }

        private readonly List<(MirLibrary Library, int Index, float X, float Y, float Opacity)> playerOccluders = new();
        private bool capturePlayerOccluders;

        private void DrawMapImage(MirLibrary library, int index, float x, float y, float opacity = 1F)
        {
            // Only tiles drawn after the user's row can obscure the normal player image.
            if (capturePlayerOccluders)
                playerOccluders.Add((library, index, x, y, opacity));

            if (!ShadowPixelShaderEnabled)
            {
                library.Draw(index, x, y, Color.White, false, opacity, ImageType.Image);
                return;
            }

            RenderingPipelineManager.EnableSolidShadowFillEffect(GameScene.ShadowOpacity);
            library.Draw(index, x, y, Color.White, false, opacity, ImageType.Image);
        }

        private void DrawMapImageBlend(MirLibrary library, int index, float x, float y, float rate)
        {
            if (!ShadowPixelShaderEnabled)
            {
                library.DrawBlend(index, x, y, Color.White, false, rate, ImageType.Image);
                return;
            }

            RenderingPipelineManager.EnableSolidShadowFillEffect(GameScene.ShadowOpacity);
            library.DrawBlend(index, x, y, Color.White, false, rate, ImageType.Image);
        }

        private void DrawOccludedPlayer()
        {
            if (User.Dead || User.Opacity != 1F || playerOccluders.Count == 0)
                return;

            try
            {
                // Preserve wing screen blending as well as the body's rear-layer occlusion.
                RenderingPipelineManager.DrawOccludedComposite(TextureSize,
                    () => User.DrawPlayer(false, false), DrawPlayerOccluders, 0.65F);
            }
            finally
            {
                playerOccluders.Clear();
            }
        }

        private void DrawPlayerOccluders()
        {
            // Cast shadows shade the normal player and must not trigger another glow pass.
            RenderingPipelineManager.EnableSolidShadowFillEffect(0F);
            foreach (var tile in playerOccluders)
                tile.Library.Draw(tile.Index, tile.X, tile.Y, Color.White, false, tile.Opacity, ImageType.Image);
        }

        private void DrawObjects()
        {
            playerOccluders.Clear();
            capturePlayerOccluders = false;
            int minX = Math.Max(0, User.CurrentLocation.X - OffSetX - 4), maxX = Math.Min(Width - 1, User.CurrentLocation.X + OffSetX + 4);
            int minY = Math.Max(0, User.CurrentLocation.Y - OffSetY - 4), maxY = Math.Min(Height - 1, User.CurrentLocation.Y + OffSetY + 25);

            bool useLootRows = HasGroundItems;
            if (useLootRows)
            {
                objectRows.Reset(minY, maxY);
                effectRows.Reset(minY, maxY);
                foreach (MapObject ob in Objects)
                {
                    if (ob is ItemObject item && !item.IsPileRepresentative) continue;
                    objectRows.Add(ob.RenderY, ob);
                }
                if (Config.DrawEffects)
                    foreach (MirEffect effect in Effects)
                    {
                        if (effect.DrawType != DrawType.Object) continue;
                        if (effect is LootEffect loot && !loot.Representative) continue;
                        if (effect.MapTarget.IsEmpty && effect.Target != null)
                        {
                            if (effect.Target != User) effectRows.Add(effect.Target.RenderY, effect);
                        }
                        else effectRows.Add(effect.MapTarget.Y, effect);
                    }
            }

            // Corpses form a ground layer so large sprites cannot cover living actors in earlier rows.
            RenderingPipelineManager.DisableSpriteShaderEffect();
            for (int y = minY; y <= maxY; y++)
            {
                if (useLootRows)
                {
                    foreach (MapObject ob in objectRows[y])
                        if (ob.Dead)
                            ob.Draw();
                }
                else
                {
                    foreach (MapObject ob in Objects)
                        if (ob.Dead && ob.RenderY == y)
                            ob.Draw();
                }
            }

            for (int y = minY; y <= maxY; y++)
            {
                int drawY = (y - User.CurrentLocation.Y + OffSetY + 1) * CellHeight + PixelOffsetY - User.MovingOffSet.Y - User.ShakeScreenOffset.Y;

                capturePlayerOccluders = !User.Dead && User.Opacity == 1F && y > User.RenderY;

                for (int x = minX; x <= maxX; x++)
                {
                    int drawX = (x - User.CurrentLocation.X + OffSetX) * CellWidth + PixelOffsetX - User.MovingOffSet.X - User.ShakeScreenOffset.X;

                    Cell cell = Cells[x, y];

                    if (!cell.LibrariesLoaded)
                    {
                        if (Libraries.KROrder.TryGetValue(cell.MiddleFile, out LibraryFile file) && file != LibraryFile.Tilesc)
                            CEnvir.LibraryList.TryGetValue(file, out cell.MiddleLibrary);

                        if (Libraries.KROrder.TryGetValue(cell.FrontFile, out file) && file != LibraryFile.Tilesc)
                            CEnvir.LibraryList.TryGetValue(file, out cell.FrontLibrary);

                        cell.LibrariesLoaded = true;
                    }

                    if (cell.MiddleLibrary != null)
                    {
                        int index = cell.MiddleImage - 1;

                        bool blend = false;
                        bool animated = cell.MiddleAnimationFrame > 1 && cell.MiddleAnimationFrame < 255;
                        if (animated)
                        {
                            blend = cell.MiddleAnimationBlend;
                            index += Animation % cell.MiddleAnimationCount;
                        }

                        Size s = cell.MiddleLibrary.GetSize(index);
                        bool cellSized = IsCellSized(s);

                        if (!cellSized)
                        {
                            if (!blend)
                                DrawMapImage(cell.MiddleLibrary, index, drawX, drawY - s.Height);
                            else
                                DrawMapImageBlend(cell.MiddleLibrary, index, drawX, drawY - s.Height, 0.5F);
                        }
                        else if (animated)
                        {
                            if (!blend)
                                DrawMapImage(cell.MiddleLibrary, index, drawX, drawY - CellHeight);
                            else
                                DrawMapImageBlend(cell.MiddleLibrary, index, drawX, drawY - CellHeight, 0.5F);
                        }
                    }

                    if (cell.FrontLibrary != null)
                    {
                        int index = cell.FrontImage - 1;

                        bool blend = false;
                        bool animated = cell.FrontAnimationFrame > 1 && cell.FrontAnimationFrame < 255;
                        if (animated)
                        {
                            blend = cell.FrontAnimationBlend;
                            int frameCount = cell.FrontAnimationCount;
                            if (frameCount > 0)
                            {
                                index += Animation % frameCount;
                            }
                        }

                        Size s = cell.FrontLibrary.GetSize(index);
                        bool cellSized = IsCellSized(s);

                        if (!cellSized)
                        {
                            if (!blend)
                                DrawMapImage(cell.FrontLibrary, index, drawX, drawY - s.Height);
                            else
                                DrawMapImageBlend(cell.FrontLibrary, index, drawX, drawY - s.Height, 0.5F);
                        }
                        else if (animated)
                        {
                            if (!blend)
                                DrawMapImage(cell.FrontLibrary, index, drawX, drawY - CellHeight);
                            else
                                DrawMapImageBlend(cell.FrontLibrary, index, drawX, drawY - CellHeight, 0.5F);
                        }
                    }
                }

                RenderingPipelineManager.DisableSpriteShaderEffect();

                if (useLootRows)
                {
                    foreach (MapObject ob in objectRows[y])
                        if (!ob.Dead)
                            ob.Draw();
                    if (Config.DrawEffects)
                        foreach (MirEffect ob in effectRows[y])
                            ob.Draw();
                }
                else
                {
                    // Keep the original small-scene path free of loot preparation.
                    foreach (MapObject ob in Objects)
                        if (!ob.Dead && ob.RenderY == y)
                            ob.Draw();
                    if (Config.DrawEffects)
                        foreach (MirEffect ob in Effects)
                        {
                            if (ob.DrawType != DrawType.Object) continue;
                            if (ob.MapTarget.IsEmpty && ob.Target != null)
                            {
                                if (ob.Target.RenderY == y && ob.Target != User)
                                    ob.Draw();
                            }
                            else if (ob.MapTarget.Y == y)
                                ob.Draw();
                        }
                }

            }

            capturePlayerOccluders = false;
            DrawOccludedPlayer();

            if (Config.DrawEffects)
            {
                if (Config.DrawParticles)
                {
                    foreach (var ob in ParticleEffects)
                    {
                        ob.Draw();
                    }
                }

                foreach (MirEffect ob in Effects)
                {
                    if (ob.DrawType != DrawType.Object || !ob.MapTarget.IsEmpty || ob.Target != User) continue;

                    ob.Draw();
                }
            }
        }

        private static bool IsCellSized(Size size)
        {
            return (size.Width == CellWidth && size.Height == CellHeight) ||
                   (size.Width == CellWidth * 2 && size.Height == CellHeight * 2);
        }

        private void LoadMap()
        {
            try
            {
                var path = Path.Combine(Config.MapPath, MapInfo.FileName + ".map");

                if (!File.Exists(path)) return;

                using (MemoryStream mStream = new MemoryStream(File.ReadAllBytes(path)))
                using (BinaryReader reader = new BinaryReader(mStream))
                {
                    mStream.Seek(22, SeekOrigin.Begin);
                    Width = reader.ReadInt16();
                    Height = reader.ReadInt16();

                    mStream.Seek(28, SeekOrigin.Begin);

                    Cells = new Cell[Width, Height];
                    for (int x = 0; x < Width; x++)
                        for (int y = 0; y < Height; y++)
                            Cells[x, y] = new Cell();

                    for (int x = 0; x < Width / 2; x++)
                        for (int y = 0; y < Height / 2; y++)
                        {
                            Cells[(x * 2), (y * 2)].BackFile = reader.ReadByte();
                            Cells[(x * 2), (y * 2)].BackImage = reader.ReadUInt16();
                        }

                    for (int x = 0; x < Width; x++)
                        for (int y = 0; y < Height; y++)
                        {
                            byte flag = reader.ReadByte();
                            Cells[x, y].MiddleAnimationFrame = reader.ReadByte();

                            byte value = reader.ReadByte();
                            Cells[x, y].FrontAnimationFrame = value == 255 ? 0 : value;
                            Cells[x, y].FrontAnimationFrame &= 0x8F; //Probably a Blend Flag

                            Cells[x, y].FrontFile = reader.ReadByte();
                            Cells[x, y].MiddleFile = reader.ReadByte();

                            Cells[x, y].MiddleImage = reader.ReadUInt16() + 1;
                            Cells[x, y].FrontImage = reader.ReadUInt16() + 1;

                            mStream.Seek(3, SeekOrigin.Current);

                            Cells[x, y].Light = (byte)(reader.ReadByte() & 0x0F) * 2;

                            mStream.Seek(1, SeekOrigin.Current);

                            Cells[x, y].Flag = ((flag & 0x01) != 1) || ((flag & 0x02) != 2);
                        }
                }
            }
            catch (Exception ex)
            {
                CEnvir.SaveException(ex);
            }

            foreach (MapObject ob in Objects)
                if (ob.CurrentLocation.X < Width && ob.CurrentLocation.Y < Height)
                    Cells[ob.CurrentLocation.X, ob.CurrentLocation.Y].AddObject(ob);
        }

        private void UpdateWeather()
        {
            GameScene.Game.MapControl.ParticleEffects.Clear();

            if (Config.DrawWeather)
            {
                var point = new Point((Size.Width) / 2, (Size.Height) / 2);

                if (GameScene.Game.MapControl.MapInfo.Weather.HasFlag(Weather.Rain))
                {
                    var emitter = (ParticleEmitter)Activator.CreateInstance(typeof(Rain), point);
                    GameScene.Game.MapControl.ParticleEffects.Add(emitter);
                }

                if (GameScene.Game.MapControl.MapInfo.Weather.HasFlag(Weather.Snow))
                {
                    var emitter = (ParticleEmitter)Activator.CreateInstance(typeof(Snow), point);
                    GameScene.Game.MapControl.ParticleEffects.Add(emitter);
                }

                if (GameScene.Game.MapControl.MapInfo.Weather.HasFlag(Weather.Fog))
                {
                    var emitter = (ParticleEmitter)Activator.CreateInstance(typeof(Fog), point);
                    GameScene.Game.MapControl.ParticleEffects.Add(emitter);
                }

                if (GameScene.Game.MapControl.MapInfo.Weather.HasFlag(Weather.Lightning))
                {
                    var emitter = (ParticleEmitter)Activator.CreateInstance(typeof(Lightning), point);
                    GameScene.Game.MapControl.ParticleEffects.Add(emitter);
                }
            }
        }

        public override void OnMouseMove(MouseEventArgs e)
        {
            e = GameScene.Game.ToWorldMouseEventArgs(e);
            base.OnMouseMove(e);
            MouseLocation = e.Location;
        }
        public override void OnMouseDown(MouseEventArgs e)
        {
            e = GameScene.Game.ToWorldMouseEventArgs(e);
            base.OnMouseDown(e);

            if (GameScene.Game.Observer) return;

            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right)
                GameScene.Game.CancelAutoPath();

            MapButtons |= e.Button;

            if (e.Button == MouseButtons.Right)
            {
                if (Config.RightClickDeTarget && MapObject.TargetObject?.Race == ObjectType.Monster)
                    MapObject.TargetObject = null;
            }

            if (e.Button != MouseButtons.Left) return;

            DXItemCell cell = DXItemCell.SelectedCell;
            if (cell != null)
            {
                MapButtons &= ~e.Button;

                if (cell.GridType == GridType.Belt)
                {
                    cell.QuickInfo = null;
                    cell.QuickItem = null;
                    DXItemCell.SelectedCell = null;

                    ClientBeltLink link = GameScene.Game.BeltBox.Links[cell.Slot];
                    CEnvir.Enqueue(new C.BeltLinkChanged { Slot = link.Slot, LinkIndex = link.LinkInfoIndex, LinkItemIndex = link.LinkItemIndex }); //Update serve
                    return;
                }

                if (cell.GridType == GridType.AutoPotion)
                {
                    cell.QuickInfo = null;
                    cell.QuickItem = null;
                    DXItemCell.SelectedCell = null;

                    GameScene.Game.AutoPotionBox.Rows[cell.Slot].SendUpdate();
                    return;
                }

                if ((cell.Item.Flags & UserItemFlags.Locked) == UserItemFlags.Locked || (cell.GridType != GridType.Inventory && cell.GridType != GridType.CompanionInventory))
                {
                    DXItemCell.SelectedCell = null;
                    return;
                }

                DXItemAmountWindow window = new DXItemAmountWindow("Drop Item", cell.Item);

                window.ConfirmButton.MouseClick += (o, a) =>
                {
                    if (window.Amount <= 0) return;

                    CEnvir.Enqueue(new C.ItemDrop
                    {
                        Link = new CellLinkInfo { GridType = cell.GridType, Slot = cell.Slot, Count = window.Amount }
                    });

                    cell.Locked = true;
                };

                DXItemCell.SelectedCell = null;
                return;
            }

            if (GameScene.Game.CurrencyPickedUp != null)
            {
                MapButtons &= ~e.Button;

                int index = GameScene.Game.CurrencyPickedUp.Info.Index;

                DXItemAmountWindow window = new DXItemAmountWindow("Drop Item", new ClientUserItem(GameScene.Game.CurrencyPickedUp.Info.DropItem, GameScene.Game.CurrencyPickedUp.Amount));

                window.ConfirmButton.MouseClick += (o, a) =>
                {
                    if (window.Amount <= 0) return;

                    CEnvir.Enqueue(new C.CurrencyDrop
                    {
                        CurrencyIndex = index,
                        Amount = window.Amount
                    });
                };

                GameScene.Game.CurrencyPickedUp = null;
                return;
            }

            if (TryPickUpSelectedLoot()) return;

            if (CanAttack(MapObject.MouseObject))
            {
                MapObject.TargetObject = MapObject.MouseObject;

                #region Shuriken
                if (!Functions.InRange(MapObject.TargetObject.CurrentLocation, User.CurrentLocation, Globals.MagicRange) && User.LibraryWeaponShape == Globals.ShurikenLibraryWeaponShape)
                {

                    GameScene.Game.OutputTime = CEnvir.Now.AddSeconds(1);
                    GameScene.Game.ReceiveChat(string.Format(CEnvir.Language.GameSceneThrowTooFar, "Shuriken"), MessageType.Hint);

                    Stop();

                    return;
                }

                if (User.Horse == HorseType.None && User.LibraryWeaponShape == Globals.ShurikenLibraryWeaponShape && MapObject.TargetObject != null &&
                    (MapObject.TargetObject.Race == ObjectType.Monster || MapObject.TargetObject.Race == ObjectType.Player))
                {

                    if (CEnvir.Now < User.AttackTime)
                    {
                        Stop();

                        return;
                    }


                    if (CEnvir.Now >= User.AttackTime)
                    {
                        MapObject.User.AttemptAction(
                            new ObjectAction
                            (
                                      MirAction.RangeAttack,
                                      Functions.DirectionFromPoint(MapObject.User.CurrentLocation, MapObject.TargetObject.CurrentLocation),
                                      MapObject.User.CurrentLocation,
                                      MapObject.TargetObject.ObjectID, //Ranged Attack Target ID;
                                      MagicType.Shuriken
                            ));

                        Stop();

                        return;
                    }


                }

                #endregion Shukiran

                if (MapObject.MouseObject.Race == ObjectType.Monster && ((MonsterObject)MapObject.MouseObject).MonsterInfo.AI >= 0) //Check if AI is guard
                {
                    MapObject.MagicObject = MapObject.TargetObject;
                    GameScene.Game.FocusObject = MapObject.MouseObject;
                }
                return;
            }

            MapObject.TargetObject = null;
            GameScene.Game.FocusObject = null;
            //GameScene.Game.OldTargetObjectID = 0;
        }

        private void Stop()
        {
            Functions.Move(Location, MapObject.TargetObject.Direction, 0);
            GameScene.Game.FocusObject = null;
            MapObject.TargetObject = null;
        }
        public override void OnMouseClick(MouseEventArgs e)
        {
            e = GameScene.Game.ToWorldMouseEventArgs(e);
            base.OnMouseClick(e);
            switch (e.Button)
            {
                case MouseButtons.Left:
                    if (GameScene.Game.Observer) return;

                    GameScene.Game.AutoRun = false;
                    if (MapObject.MouseObject == null) return;
                    NPCObject npc = MapObject.MouseObject as NPCObject;
                    if (npc != null)
                    {
                        if (CEnvir.Now <= GameScene.Game.NPCTime) return;

                        GameScene.Game.NPCTime = CEnvir.Now.AddSeconds(1);

                        CEnvir.Enqueue(new C.NPCCall { ObjectID = npc.ObjectID });
                    }
                    break;
                case MouseButtons.Right:
                    GameScene.Game.AutoRun = false;

                    if (User.CurrentAction == MirAction.Standing)
                        GameScene.Game.CanRun = false;

                    if (!CEnvir.Ctrl) return;

                    PlayerObject player = MapObject.MouseObject as PlayerObject;

                    if (player == null || player == MapObject.User) return;
                    if (CEnvir.Now <= GameScene.Game.InspectTime && player.ObjectID == GameScene.Game.InspectID) return;

                    GameScene.Game.InspectTime = CEnvir.Now.AddMilliseconds(2500);
                    GameScene.Game.InspectID = player.ObjectID;
                    CEnvir.Enqueue(new C.Inspect { Index = player.CharacterIndex });
                    break;
            }
        }

        public void CheckCursor()
        {
            MapObject deadObject = null, itemObject = null;

            for (int d = 0; d < 4; d++)
            {
                for (int y = MapLocation.Y - d; y <= MapLocation.Y + d; y++)
                {
                    if (y >= Height) continue;
                    if (y < 0) break;
                    for (int x = MapLocation.X - d; x <= MapLocation.X + d; x++)
                    {
                        if (x >= Width) continue;
                        if (x < 0) break;

                        List<MapObject> list = Cells[x, y].Objects;
                        if (list == null) continue;

                        MapObject cellSelect = null;
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            MapObject ob = list[i];

                            if (ob == MapObject.User || ob.Race == ObjectType.Spell || ((x != MapLocation.X || y != MapLocation.Y) && !ob.MouseOver(MouseLocation))) continue;

                            if (ob.Dead || (ob.Race == ObjectType.Monster && ((MonsterObject)ob).CompanionObject != null))
                            {
                                if (deadObject == null)
                                    deadObject = ob;
                                continue;
                            }
                            if (ob.Race == ObjectType.Item)
                            {
                                if (itemObject == null)
                                    itemObject = ob;
                                continue;
                            }
                            if (x == MapLocation.X && y == MapLocation.Y && !ob.MouseOver(MouseLocation))
                            {
                                if (cellSelect == null)
                                    cellSelect = ob;
                            }
                            else
                            {
                                MapObject.MouseObject = ob;
                                return;
                            }
                        }

                        if (cellSelect != null)
                        {
                            MapObject.MouseObject = cellSelect;
                            return;
                        }
                    }
                }
            }

            if (itemObject is ItemObject item)
                itemObject = GetSelectedLoot(item);

            MapObject mouseOb = deadObject ?? itemObject;

            if (mouseOb == null)
            {
                if ((User.CurrentLocation.X == MapLocation.X && User.CurrentLocation.Y == MapLocation.Y) || User.MouseOver(MouseLocation))
                    mouseOb = User;
            }


            MapObject.MouseObject = mouseOb;
        }

        public void ProcessInput()
        {
            if (GameScene.Game.Observer) return;

            if (User.Dead || (User.Poison & PoisonType.Paralysis) == PoisonType.Paralysis || (User.Poison & PoisonType.Containment) == PoisonType.Containment || User.Buffs.Any(x => x.Type == BuffType.DragonRepulse)) return; //Para or Frozen??

            if (User.MagicAction != null)
            {
                if (CEnvir.Now < MapObject.User.NextActionTime || MapObject.User.ActionQueue.Count != 0) return;

                MapObject.User.AttemptAction(User.MagicAction);
                User.MagicAction = null;
                Mining = false;
            }

            bool haselementalhurricane = MapObject.User.VisibleBuffs.ContainsKey(BuffType.ElementalHurricane);

            if (!haselementalhurricane && MapObject.TargetObject != null && !MapObject.TargetObject.Dead && ((MapObject.TargetObject.Race == ObjectType.Monster && string.IsNullOrEmpty(MapObject.TargetObject.PetOwner)) || CEnvir.Shift))
            {
                if (Functions.Distance(MapObject.TargetObject.CurrentLocation, MapObject.User.CurrentLocation) == 1 && CEnvir.Now > User.AttackTime && User.Horse == HorseType.None)
                {
                    MapObject.User.AttemptAction(new ObjectAction(
                        MirAction.Attack,
                        Functions.DirectionFromPoint(MapObject.User.CurrentLocation, MapObject.TargetObject.CurrentLocation),
                        MapObject.User.CurrentLocation,
                        0, //Ranged Attack Target ID
                        MagicType.None,
                        Element.None));
                    return;
                }
            }

            //If  auto run

            MirDirection direction = MouseDirection(), best;

            if (GameScene.Game.AutoRun && !haselementalhurricane)
            {
                if (!GameScene.Game.MoveFrame || (User.Poison & PoisonType.WraithGrip) == PoisonType.WraithGrip) return;
                Run(direction);
                return;
            }

            if (MouseControl == this)
            {
                switch (MapButtons)
                {
                    case MouseButtons.Left:
                        Mining = false;

                        if (CEnvir.Shift && MapObject.TargetObject == null)
                        {
                            if (FishingState != FishingState.None) return;
                            if (TamingState != TamingState.None) return;

                            if (CEnvir.Now > User.AttackTime && User.Horse == HorseType.None && !haselementalhurricane)
                                MapObject.User.AttemptAction(new ObjectAction(MirAction.Attack, direction, MapObject.User.CurrentLocation, 0, MagicType.None, Element.None));

                            return;
                        }

                        ClientUserItem weap = GameScene.Game.Equipment[(int)EquipmentSlot.Weapon];
                        ClientUserItem armour = GameScene.Game.Equipment[(int)EquipmentSlot.Armour];

                        if (CEnvir.Alt)
                        {
                            if (haselementalhurricane) return;
                            if (User.Horse != HorseType.None) return;
                            if (FishingState != FishingState.None) return;
                            if (TamingState != TamingState.None) return;

                            if (weap?.Info.ItemEffect == ItemEffect.FishingRod && armour?.Info.ItemEffect == ItemEffect.FishingRobe)
                            {
                                FloatLocation = MapLocation;
                                FishingDirection = Functions.DirectionFromPoint(MapObject.User.CurrentLocation, FloatLocation);

                                var distance = Functions.Distance(MapObject.User.CurrentLocation, FloatLocation);

                                if (Functions.FishingZone(Globals.FishingInfoList, MapInfo, Width, Height, FloatLocation) != null && Functions.ValidFishingDistance(distance, User.Stats[Stat.ThrowDistance]))
                                {
                                    FishingState = FishingState.Cast;
                                    break;
                                }
                            }
                            else if (weap?.Info.ItemEffect == ItemEffect.TamingLasso && MapObject.TargetObject is MonsterObject target && !target.Dead && target.MonsterInfo.AI == 135)
                            {
                                var distance = Functions.Distance(MapObject.User.CurrentLocation, target.CurrentLocation);

                                if (distance <= Globals.TamingDistance)
                                {
                                    TamingObject = target;
                                    TamingState = TamingState.Cast;
                                    break;
                                }
                            }
                            else
                            {
                                MapObject.User.AttemptAction(new ObjectAction(MirAction.Harvest, direction, MapObject.User.CurrentLocation));
                                return;
                            }
                        }

                        if (FishingState != FishingState.None)
                        {
                            FishingState = FishingState.Cancel;
                            break;
                        }

                        if (TamingState != TamingState.None)
                        {
                            TamingState = TamingState.Cancel;
                            break;
                        }

                        if (MapLocation == MapObject.User.CurrentLocation)
                        {
                            if (CEnvir.Now <= GameScene.Game.PickUpTime) return;

                            CEnvir.Enqueue(new C.PickUp());
                            GameScene.Game.PickUpTime = CEnvir.Now.AddMilliseconds(250);

                            return;
                        }

                        if (MapObject.MouseObject != null && MapObject.MouseObject.Race != ObjectType.Item && !MapObject.MouseObject.Dead) break;

                        if (!haselementalhurricane && MapInfo.CanMine && weap != null && weap.Info.ItemEffect == ItemEffect.PickAxe)
                        {
                            MiningPoint = Functions.Move(User.CurrentLocation, direction);

                            if (MiningPoint.X >= 0 && MiningPoint.Y >= 0 && MiningPoint.X < Width && MiningPoint.Y < Height && Cells[MiningPoint.X, MiningPoint.Y].Flag)
                            {
                                Mining = true;
                                break;
                            }
                        }

                        if (!CanMove(direction, 1) || haselementalhurricane)
                        {
                            best = MouseDirectionBest(direction, 1);

                            if (best == direction)
                            {
                                if (direction != User.Direction)
                                    MapObject.User.AttemptAction(new ObjectAction(MirAction.Standing, direction, MapObject.User.CurrentLocation));
                                return;
                            }

                            direction = best;
                        }

                        if (!haselementalhurricane && GameScene.Game.MoveFrame && (User.Poison & PoisonType.WraithGrip) != PoisonType.WraithGrip)
                            MapObject.User.AttemptAction(new ObjectAction(MirAction.Moving, direction, Functions.Move(MapObject.User.CurrentLocation, direction), 1, MagicType.None));
                        return;
                    case MouseButtons.Right:
                        Mining = false;

                        if (FishingState != FishingState.None)
                        {
                            FishingState = FishingState.Cancel;
                            break;
                        }

                        if (TamingState != TamingState.None)
                        {
                            TamingState = TamingState.Cancel;
                            break;
                        }

                        if (MapObject.MouseObject is PlayerObject && MapObject.MouseObject != MapObject.User && CEnvir.Ctrl) break;

                        if (!GameScene.Game.MoveFrame || (User.Poison & PoisonType.WraithGrip) == PoisonType.WraithGrip) break;

                        if (Functions.InRange(MapLocation, MapObject.User.CurrentLocation, 2) || haselementalhurricane)
                        {
                            if (direction != User.Direction)
                                MapObject.User.AttemptAction(new ObjectAction(MirAction.Standing, direction, MapObject.User.CurrentLocation));
                            return;
                        }

                        Run(direction);

                        return;
                }
            }

            if (Mining)
            {
                ClientUserItem weap = GameScene.Game.Equipment[(int)EquipmentSlot.Weapon];

                if (MapInfo.CanMine && weap != null && (weap.CurrentDurability > 0 || weap.Info.Durability == 0) && weap.Info.ItemEffect == ItemEffect.PickAxe &&
                    MiningPoint.X >= 0 && MiningPoint.Y >= 0 && MiningPoint.X < Width && MiningPoint.Y < Height && Cells[MiningPoint.X, MiningPoint.Y].Flag &&
                    Functions.Distance(MiningPoint, MapObject.User.CurrentLocation) == 1 && User.Horse == HorseType.None)
                {
                    if (CEnvir.Now > User.AttackTime)
                    {
                        MapObject.User.AttemptAction(new ObjectAction(
                            MirAction.Mining,
                            Functions.DirectionFromPoint(MapObject.User.CurrentLocation, MiningPoint),
                            MapObject.User.CurrentLocation,
                            false));
                    }
                }
                else
                {
                    Mining = false;
                }
            }

            if (FishingState != FishingState.None || AutoCast)
            {
                if (GameScene.Game.Equipment[(int)EquipmentSlot.Costume] != null)
                {
                    FishingState = FishingState.None;
                    AutoCast = false;
                    MapButtons &= ~MouseButtons.Left;
                    GameScene.Game.ReceiveChat(CEnvir.Language.FishingRemoveCostume, MessageType.System);
                    return;
                }

                if (CEnvir.Now > User.AttackTime)
                {
                    if (FishingState == FishingState.Reel)
                    {
                        FishingState = FishingState.None;
                    }
                    else
                    {
                        if (AutoCast)
                        {
                            FishingState = FishingState.Cast;
                            AutoCast = false;
                        }

                        MapObject.User.AttemptAction(new ObjectAction(MirAction.Fishing, FishingDirection, MapObject.User.CurrentLocation, FishingState, FloatLocation, MapObject.User.FishFound));
                    }
                }

                return;
            }

            if (TamingState != TamingState.None)
            {
                if (MapObject.TargetObject != null)
                {
                    TamingObjectID = MapObject.TargetObject.ObjectID;
                    direction = Functions.DirectionFromPoint(MapObject.User.CurrentLocation, MapObject.TargetObject.CurrentLocation);
                }

                if (CEnvir.Now > User.AttackTime)
                {
                    MapObject.User.AttemptAction(new ObjectAction(MirAction.Taming, direction, MapObject.User.CurrentLocation, TamingState, TamingObjectID));
                }

                return;
            }

            if (MapObject.TargetObject == null || MapObject.TargetObject.Dead) return;
            if ((MapObject.TargetObject.Race == ObjectType.Player || !string.IsNullOrEmpty(MapObject.TargetObject.PetOwner)) && !CEnvir.Shift) return;
            if (Functions.InRange(MapObject.TargetObject.CurrentLocation, MapObject.User.CurrentLocation, 1)) return;

            direction = Functions.DirectionFromPoint(MapObject.User.CurrentLocation, MapObject.TargetObject.CurrentLocation);

            if (!CanMove(direction, 1) || haselementalhurricane)
            {
                best = DirectionBest(direction, 1, MapObject.TargetObject.CurrentLocation);

                if (best == direction)
                {
                    if (direction != User.Direction)
                        MapObject.User.AttemptAction(new ObjectAction(MirAction.Standing, direction, MapObject.User.CurrentLocation));
                    return;
                }
                direction = best;
            }

            if (!haselementalhurricane && GameScene.Game.MoveFrame && (User.Poison & PoisonType.WraithGrip) != PoisonType.WraithGrip)
                MapObject.User.AttemptAction(new ObjectAction(MirAction.Moving, direction, Functions.Move(MapObject.User.CurrentLocation, direction), 1, MagicType.None));
        }

        public void Run(MirDirection direction)
        {
            int steps = 1;

            if (GameScene.Game.CanRun && CEnvir.Now >= User.NextRunTime && User.BagWeight <= User.Stats[Stat.BagWeight] && User.WearWeight <= User.Stats[Stat.WearWeight])
            {
                steps++;
                if (User.Horse != HorseType.None)
                    steps++;
            }

            for (int i = 1; i <= steps; i++)
            {
                if (CanMove(direction, i)) continue;

                MirDirection best = MouseDirectionBest(direction, 1);

                if (best == direction)
                {
                    if (i == 1)
                    {
                        if (direction != User.Direction)
                            MapObject.User.AttemptAction(new ObjectAction(MirAction.Standing, direction, MapObject.User.CurrentLocation));
                        return;
                    }

                    steps = i - 1;
                }
                else
                {
                    steps = 1;
                }

                direction = best;
                break;
            }

            MapObject.User.AttemptAction(new ObjectAction(MirAction.Moving, direction, Functions.Move(MapObject.User.CurrentLocation, direction, steps), steps, MagicType.None));
        }

        public MirDirection MouseDirectionBest(MirDirection dir, int distance) //22.5 = 16
        {
            Point loc = Functions.Move(MapObject.User.CurrentLocation, dir, distance);

            if (loc.X >= 0 && loc.Y >= 0 && loc.X < Width && loc.Y < Height && !Cells[loc.X, loc.Y].Blocking()) return dir;

            Point localMouse = new Point(MouseLocation.X - GameScene.Game.Location.X, MouseLocation.Y - GameScene.Game.Location.Y);

            PointF c = new PointF(OffSetX * CellWidth + PixelOffsetX + CellWidth / 2F, OffSetY * CellHeight + PixelOffsetY + CellHeight / 2F);
            PointF a = new PointF(c.X, 0);
            PointF b = localMouse;
            float bc = (float)Functions.Distance(c, b);
            float ac = bc;
            b.Y -= c.Y;
            c.Y += bc;
            b.Y += bc;
            double ab = (float)Functions.Distance(b, a);
            double x = (ac * ac + bc * bc - ab * ab) / (2 * ac * bc);
            double angle = Math.Acos(x);

            angle *= 180 / Math.PI;

            if (localMouse.X < c.X) angle = 360 - angle;

            MirDirection best = (MirDirection)(angle / 45F);

            if (best == dir)
                best = Functions.ShiftDirection(dir, 1);

            MirDirection next = Functions.ShiftDirection(dir, -((int)best - (int)dir));

            if (CanMove(best, distance))
                return best;

            if (CanMove(next, distance))
                return next;

            return dir;
        }
        public MirDirection DirectionBest(MirDirection dir, int distance, Point targetLocation) //22.5 = 16
        {
            Point loc = Functions.Move(MapObject.User.CurrentLocation, dir, distance);

            if (loc.X >= 0 && loc.Y >= 0 && loc.X < Width && loc.Y < Height && !Cells[loc.X, loc.Y].Blocking()) return dir;


            PointF c = new PointF(MapObject.OffSetX * MapObject.CellWidth + PixelOffsetX + MapObject.CellWidth / 2F, MapObject.OffSetY * MapObject.CellHeight + PixelOffsetY + MapObject.CellHeight / 2F);
            PointF a = new PointF(c.X, 0);
            PointF b = new PointF((targetLocation.X - MapObject.User.CurrentLocation.X + MapObject.OffSetX) * MapObject.CellWidth + PixelOffsetX + MapObject.CellWidth / 2F,
                (targetLocation.Y - MapObject.User.CurrentLocation.Y + MapObject.OffSetY) * MapObject.CellHeight + PixelOffsetY + MapObject.CellHeight / 2F);
            float bc = (float)Functions.Distance(c, b);
            float ac = bc;
            b.Y -= c.Y;
            c.Y += bc;
            b.Y += bc;
            double ab = (float)Functions.Distance(b, a);
            double x = (ac * ac + bc * bc - ab * ab) / (2 * ac * bc);
            double angle = Math.Acos(x);

            angle *= 180 / Math.PI;

            if (b.X < c.X) angle = 360 - angle;

            MirDirection best = (MirDirection)(angle / 45F);

            if (best == dir)
                best = Functions.ShiftDirection(dir, 1);

            MirDirection next = Functions.ShiftDirection(dir, -((int)best - (int)dir));

            if (CanMove(best, distance))
                return best;

            return CanMove(next, distance) ? next : dir;
        }

        private bool CanMove(MirDirection dir, int distance)
        {
            for (int i = 1; i <= distance; i++)
            {
                Point loc = Functions.Move(User.CurrentLocation, dir, i);

                if (loc.X < 0 || loc.Y < 0 || loc.X >= Width || loc.Y > Height) return false;

                if (Cells[loc.X, loc.Y].Blocking())
                    return false;
            }
            return true;
        }

        public MirDirection MouseDirection() //22.5 = 16
        {
            Point localMouse = new Point(MouseLocation.X - GameScene.Game.Location.X, MouseLocation.Y - GameScene.Game.Location.Y);
            PointF p = new PointF((localMouse.X - PixelOffsetX) / (float)CellWidth, (localMouse.Y - PixelOffsetY) / (float)CellHeight);

            //If close proximity then co by co ords 
            if (Functions.InRange(new Point(OffSetX, OffSetY), Point.Truncate(p), 2))
                return Functions.DirectionFromPoint(new Point(OffSetX, OffSetY), Point.Truncate(p));

            PointF c = new PointF(OffSetX * CellWidth + PixelOffsetX + CellWidth / 2F, OffSetY * CellHeight + PixelOffsetY + CellHeight / 2F);
            PointF a = new PointF(c.X, 0);
            PointF b = new PointF(localMouse.X, localMouse.Y);
            float bc = (float)Functions.Distance(c, b);
            float ac = bc;
            b.Y -= c.Y;
            c.Y += bc;
            b.Y += bc;
            float ab = (float)Functions.Distance(b, a);
            double x = (ac * ac + bc * bc - ab * ab) / (2 * ac * bc);
            double angle = Math.Acos(x);

            angle *= 180 / Math.PI;

            if (localMouse.X < c.X) angle = 360 - angle;
            angle += 22.5F;
            if (angle > 360) angle -= 360;


            return (MirDirection)(angle / 45F);
        }

        public void AddObject(MapObject ob)
        {
            TextureValid = false;
            Objects.Add(ob);
            if (ob is ItemObject) groundItemCount++;

            if (ob.CurrentLocation.X < Width && ob.CurrentLocation.Y < Height)
                Cells[ob.CurrentLocation.X, ob.CurrentLocation.Y].AddObject(ob);
        }

        public void RemoveObject(MapObject ob)
        {
            if (!Objects.Remove(ob)) return;

            TextureValid = false;
            if (ob is ItemObject item)
            {
                groundItemCount--;
                focusedLoot.Remove(item);
                if (!HasGroundItems)
                    ClearLootCaches();
            }

            nameOverlayObjects.Remove(ob);
            statusOverlayObjects.Remove(ob);

            if (ob.CurrentLocation.X < Width && ob.CurrentLocation.Y < Height)
                Cells[ob.CurrentLocation.X, ob.CurrentLocation.Y].RemoveObject(ob);
        }

        public bool CanAttack(MapObject ob)
        {
            if (ob == null || ob == User) return false;

            switch (ob.Race)
            {
                case ObjectType.Player:
                    break;
                case ObjectType.Monster:
                    MonsterObject mob = (MonsterObject)ob;

                    if (mob.MonsterInfo.AI < 0) return false;

                    break;
                default:
                    return false;
            }

            return !ob.Dead;
        }

        public void UpdateMapLocation()
        {
            if (User == null) return;

            GameScene.Game.MapControl.MapLocation = new Point((GameScene.Game.MapControl.MouseLocation.X - GameScene.Game.Location.X - PixelOffsetX) / CellWidth - OffSetX + User.CurrentLocation.X,
                                                              (GameScene.Game.MapControl.MouseLocation.Y - GameScene.Game.Location.Y - PixelOffsetY) / CellHeight - OffSetY + User.CurrentLocation.Y);
        }

        public bool HasTarget(Point loc)
        {
            if (loc.X < 0 || loc.Y < 0 || loc.X >= Width || loc.Y > Height) return false;

            Cell cell = Cells[loc.X, loc.Y];

            if (cell.Objects == null) return false;

            foreach (MapObject ob in cell.Objects)
                if (ob.Blocking) return true;

            return false;
        }

        public bool CanEnergyBlast(MirDirection direction)
        {
            return HasTarget(Functions.Move(MapObject.User.CurrentLocation, direction, 2));
        }

        public bool CanHalfMoon(MirDirection direction)
        {
            if (HasTarget(Functions.Move(MapObject.User.CurrentLocation, Functions.ShiftDirection(direction, -1)))) return true;
            if (HasTarget(Functions.Move(MapObject.User.CurrentLocation, Functions.ShiftDirection(direction, 1)))) return true;
            if (HasTarget(Functions.Move(MapObject.User.CurrentLocation, Functions.ShiftDirection(direction, 2)))) return true;

            return false;
        }

        public bool CanDestructiveSurge(MirDirection direction)
        {
            for (int i = 1; i < 8; i++)
                if (HasTarget(Functions.Move(MapObject.User.CurrentLocation, Functions.ShiftDirection(direction, i)))) return true;

            return false;
        }

        public bool ValidCell(Point location)
        {
            if (location.X < 0 || location.Y < 0 || location.X >= Width || location.Y >= Height) return false;

            return !Cells[location.X, location.Y].Flag;
        }
        #endregion

        #region IDisposable

        protected override void Dispose(bool disposing)
        {
            ReleaseWorldNames();
            base.Dispose(disposing);

            if (disposing)
            {
                DisposeLoot();
                foreach (MapObject ob in Objects)
                    if (ob is ItemObject item) item.ReleaseLabels();
                _MapInfo = null;
                MapInfoChanged = null;

                _InstanceInfo = null;

                _Animation = 0;
                AnimationChanged = null;

                MapButtons = 0;
                MapLocation = Point.Empty;
                Mining = false;
                MiningPoint = Point.Empty;
                MiningDirection = 0;

                FishingState = FishingState.None;
                FloatLocation = Point.Empty;
                FishingDirection = 0;
                AutoCast = false;

                if (FLayer != null)
                {
                    if (!FLayer.IsDisposed)
                        FLayer.Dispose();

                    FLayer = null;
                }

                if (LLayer != null)
                {
                    if (!LLayer.IsDisposed)
                        LLayer.Dispose();

                    LLayer = null;
                }

                Cells = null;

                Width = 0;
                Height = 0;

                MapInfoObjects.Clear();
                MapInfoObjects = null;

                Objects.Clear();
                Objects = null;

                Effects.Clear();
                Effects = null;
                ViewRangeX = 0;
                ViewRangeY = 0;
                OffSetX = 0;
                OffSetY = 0;

                if (ParticleEffects != null)
                {
                    foreach (var effect in ParticleEffects)
                    {
                        effect.Dispose();
                    }

                    ParticleEffects.Clear();
                    ParticleEffects = null;
                }
            }
        }

        #endregion

        public sealed class Floor : DXControl
        {
            public Floor()
            {
                IsControl = false;
            }

            #region Methods
            public void CheckTexture()
            {
                if (!TextureValid)
                    CreateTexture();
            }

            protected override void OnClearTexture()
            {
                base.OnClearTexture();

                int minX = Math.Max(0, User.CurrentLocation.X - OffSetX - 4), maxX = Math.Min(GameScene.Game.MapControl.Width - 1, User.CurrentLocation.X + OffSetX + 4);
                int minY = Math.Max(0, User.CurrentLocation.Y - OffSetY - 4), maxY = Math.Min(GameScene.Game.MapControl.Height - 1, User.CurrentLocation.Y + OffSetY + 4);

                for (int y = minY; y <= maxY; y++)
                {
                    if (y < 0) continue;
                    if (y >= GameScene.Game.MapControl.Height) break;

                    int drawY = (y - User.CurrentLocation.Y + OffSetY) * CellHeight + PixelOffsetY - User.MovingOffSet.Y - User.ShakeScreenOffset.Y;

                    for (int x = minX; x <= maxX; x++)
                    {
                        if (x < 0) continue;
                        if (x >= GameScene.Game.MapControl.Width) break;

                        int drawX = (x - User.CurrentLocation.X + OffSetX) * CellWidth + PixelOffsetX - User.MovingOffSet.X - User.ShakeScreenOffset.X;

                        Cell tile = GameScene.Game.MapControl.Cells[x, y];

                        if (y % 2 == 0 && x % 2 == 0)
                        {
                            MirLibrary library;
                            LibraryFile file;

                            if (!Libraries.KROrder.TryGetValue(tile.BackFile, out file)) continue;

                            if (!CEnvir.LibraryList.TryGetValue(file, out library)) continue;

                            library.Draw(tile.BackImage, drawX, drawY, Color.White, false, 1F, ImageType.Image);
                        }
                    }
                }

                for (int y = minY; y <= maxY; y++)
                {
                    int drawY = (y - User.CurrentLocation.Y + OffSetY + 1) * CellHeight + PixelOffsetY - User.MovingOffSet.Y - User.ShakeScreenOffset.Y;

                    for (int x = minX; x <= maxX; x++)
                    {
                        int drawX = (x - User.CurrentLocation.X + OffSetX) * CellWidth + PixelOffsetX - User.MovingOffSet.X - User.ShakeScreenOffset.X;
                        Cell cell = GameScene.Game.MapControl.Cells[x, y];

                        if (!(cell.MiddleAnimationFrame > 1 && cell.MiddleAnimationFrame < 255) &&
                            Libraries.KROrder.TryGetValue(cell.MiddleFile, out LibraryFile file) &&
                            file != LibraryFile.Tilesc &&
                            CEnvir.LibraryList.TryGetValue(file, out MirLibrary library))
                        {
                            int index = cell.MiddleImage - 1;
                            Size size = library.GetSize(index);

                            if (IsCellSized(size))
                                library.Draw(index, drawX, drawY - CellHeight, Color.White, false, 1F, ImageType.Image);
                        }

                        if (!(cell.FrontAnimationFrame > 1 && cell.FrontAnimationFrame < 255) &&
                            Libraries.KROrder.TryGetValue(cell.FrontFile, out file) &&
                            file != LibraryFile.Tilesc &&
                            CEnvir.LibraryList.TryGetValue(file, out library))
                        {
                            int index = cell.FrontImage - 1;
                            Size size = library.GetSize(index);

                            if (IsCellSized(size))
                                library.Draw(index, drawX, drawY - CellHeight, Color.White, false, 1F, ImageType.Image);
                        }
                    }
                }
            }

            public override void Draw()
            {
            }
            protected override void DrawControl()
            {
            }

            #endregion
        }

        public sealed class Light : DXControl
        {
            private const float LightScale = 0.02F;
            private const float BaseLightSize = 0.1F;
            private const float TileLightScaleMultiplier = 30F;
            private const float EffectLightScaleDivisor = 5F;
            private const int TileLightSearchPadding = 15;

            private int _lastLightSignature;

            public Light()
            {
                IsControl = false;
                BackColour = Color.FromArgb(15, 15, 15);
            }

            #region Methods

            public void CheckTexture()
            {
                UpdateAmbientLight();

                if (!ShouldRenderLightLayer())
                {
                    _lastLightSignature = 0;

                    if (TextureValid)
                        DisposeTexture();

                    return;
                }

                // A pipeline reset can briefly leave the shared light texture unavailable.
                // Do not create and cache an incomplete light layer during that window.
                try
                {
                    if (!RenderingPipelineManager.GetLightTexture().IsValid ||
                        RenderingPipelineManager.GetLightTextureSize().IsEmpty)
                        return;
                }
                catch (InvalidOperationException)
                {
                    return;
                }

                int signature = GetLightSignature();

                if (TextureValid && signature == _lastLightSignature)
                    return;

                CreateTexture();
                _lastLightSignature = signature;
            }

            protected override void OnClearTexture()
            {
                base.OnClearTexture();

                MapControl map = GameScene.Game.MapControl;
                UserObject user = MapObject.User;

                if (user.Dead)
                {
                    RenderingPipelineManager.Clear(RenderClearFlags.Target, Color.IndianRed, 0, 0);
                    return;
                }

                bool previousBlendEnabled = RenderingPipelineManager.IsBlending();
                float previousBlendRate = RenderingPipelineManager.GetBlendRate();
                BlendMode previousBlendMode = RenderingPipelineManager.GetBlendMode();

                RenderingPipelineManager.SetBlend(true, 1F, BlendMode.COLORFY);

                RenderTexture lightTexture;
                Size lightSize;

                try
                {
                    lightTexture = RenderingPipelineManager.GetLightTexture();
                    lightSize = RenderingPipelineManager.GetLightTextureSize();
                }
                catch (InvalidOperationException)
                {
                    RenderingPipelineManager.SetBlend(previousBlendEnabled, previousBlendRate, previousBlendMode);
                    return;
                }

                Rectangle lightSource = new Rectangle(0, 0, lightSize.Width, lightSize.Height);

                if ((user.Poison & PoisonType.Abyss) == PoisonType.Abyss)
                {
                    RenderingPipelineManager.Clear(RenderClearFlags.Target, Color.Black, 0, 0);

                    float scale = BaseLightSize + 4 * LightScale;
                    float abyssX = OffSetX * CellWidth + PixelOffsetX + CellWidth / 2F - (lightSize.Width * scale) / 2F;
                    float abyssY = OffSetY * CellHeight + PixelOffsetY - (lightSize.Height * scale) / 2F;

                    DrawLight(lightTexture, lightSource, lightSize, abyssX, abyssY, scale, Color.White);

                    RenderingPipelineManager.SetBlend(previousBlendEnabled, previousBlendRate, previousBlendMode);

                    var abyssEffects = user.CreateMagicEffect(MagicEffect.Abyss);

                    foreach (var effect in abyssEffects)
                    {
                        effect.Draw();
                    }
                    return;
                }

                foreach (MapObject ob in map.Objects)
                {
                    if (!ShouldDrawObjectLight(ob, user))
                        continue;

                    float scale = BaseLightSize + ob.Light * 2 * LightScale;
                    float objectX = (OffSetX + ob.CurrentLocation.X - user.CurrentLocation.X) * CellWidth + PixelOffsetX + ob.MovingOffSet.X - user.MovingOffSet.X + CellWidth / 2F - (lightSize.Width * scale) / 2F;
                    float objectY = (OffSetY + ob.CurrentLocation.Y - user.CurrentLocation.Y) * CellHeight + PixelOffsetY + ob.MovingOffSet.Y - user.MovingOffSet.Y - (lightSize.Height * scale) / 2F;

                    DrawLight(lightTexture, lightSource, lightSize, objectX, objectY, scale, ob.LightColour);
                }

                foreach (MirEffect ob in map.Effects)
                {
                    float frameLight = ob.FrameLight;
                    if (ob is LootEffect && !LootLightVisible(ob, frameLight, lightSize)) continue;

                    if (frameLight > 0)
                    {
                        float scale = BaseLightSize + frameLight * 2 * LightScale / EffectLightScaleDivisor;
                        float effectX = ob.DrawX + CellWidth / 2F - (lightSize.Width * scale) / 2F;
                        float effectY = ob.DrawY + CellHeight / 2F - (lightSize.Height * scale) / 2F;

                        DrawLight(lightTexture, lightSource, lightSize, effectX, effectY, scale, ob.FrameLightColour);
                    }
                }

                int minX = Math.Max(0, user.CurrentLocation.X - OffSetX - TileLightSearchPadding);
                int maxX = Math.Min(map.Width - 1, user.CurrentLocation.X + OffSetX + TileLightSearchPadding);
                int minY = Math.Max(0, user.CurrentLocation.Y - OffSetY - TileLightSearchPadding);
                int maxY = Math.Min(map.Height - 1, user.CurrentLocation.Y + OffSetY + TileLightSearchPadding);

                for (int y = minY; y <= maxY; y++)
                {
                    if (y < 0) continue;
                    if (y >= map.Height) break;

                    int drawY = (y - user.CurrentLocation.Y + OffSetY) * CellHeight + PixelOffsetY - user.MovingOffSet.Y - user.ShakeScreenOffset.Y;

                    for (int x = minX; x <= maxX; x++)
                    {
                        if (x < 0) continue;
                        if (x >= map.Width) break;

                        int drawX = (x - user.CurrentLocation.X + OffSetX) * CellWidth + PixelOffsetX - user.MovingOffSet.X - user.ShakeScreenOffset.X;

                        Cell tile = map.Cells[x, y];

                        if (tile.Light == 0) continue;

                        float scale = BaseLightSize + tile.Light * TileLightScaleMultiplier * LightScale;
                        float tileX = drawX + CellWidth / 2F - (lightSize.Width * scale) / 2F;
                        float tileY = drawY + CellHeight / 2F - (lightSize.Height * scale) / 2F;

                        DrawLight(lightTexture, lightSource, lightSize, tileX, tileY, scale, Color.White);
                    }
                }

                RenderingPipelineManager.SetBlend(previousBlendEnabled, previousBlendRate, previousBlendMode);
            }

            private void DrawLight(RenderTexture lightTexture, Rectangle sourceRectangle, Size lightSize, float topLeftX, float topLeftY, float scale, Color colour)
            {
                float width = lightSize.Width * scale;
                float height = lightSize.Height * scale;

                if (width <= 0 || height <= 0)
                {
                    return;
                }

                RectangleF destination = new RectangleF(topLeftX, topLeftY, width, height);
                RenderingPipelineManager.DrawTexture(lightTexture, sourceRectangle, destination, colour);
            }

            private static bool ShouldDrawObjectLight(MapObject ob, UserObject user)
            {
                return ob.Light > 0 && (!ob.Dead || ob == user || ob.Race == ObjectType.Spell);
            }

            private static bool LootLightVisible(MirEffect effect, float frameLight, Size lightSize)
            {
                if (frameLight <= 0) return false;
                float scale = BaseLightSize + frameLight * 2 * LightScale / EffectLightScaleDivisor;
                float width = lightSize.Width * scale, height = lightSize.Height * scale;
                return new RectangleF(effect.DrawX + CellWidth / 2F - width / 2,
                    effect.DrawY + CellHeight / 2F - height / 2, width, height)
                    .IntersectsWith(new RectangleF(PointF.Empty, GameScene.Game.MapControl.Size));
            }

            public void UpdateLights()
            {
                UpdateAmbientLight();
                TextureValid = false;
            }

            private void UpdateAmbientLight()
            {
                switch (GameScene.Game.MapControl.MapInfo.Light)
                {
                    case LightSetting.Default:
                        // The old day cycle bottomed out at 5%. The current one sends zero at night.
                        byte shading = (byte)(255 * Math.Max(0.05F, GameScene.Game.DayTime));
                        BackColour = Color.FromArgb(shading, shading, shading);
                        Visible = true;
                        break;
                    case LightSetting.Night:
                        BackColour = Color.FromArgb(15, 15, 15);
                        Visible = true;
                        break;
                    case LightSetting.Twilight:
                        BackColour = Color.FromArgb(100, 100, 100);
                        Visible = true;
                        break;
                    case LightSetting.Light:
                        BackColour = Color.FromArgb(255, 255, 255);
                        Visible = true;
                        break;
                }

                if (MapObject.User != null && (MapObject.User.Poison & PoisonType.Abyss) == PoisonType.Abyss)
                {
                    BackColour = Color.FromArgb(15, 15, 15);
                    Visible = false;
                }
            }

            private static bool ShouldRenderLightLayer()
            {
                MapControl map = GameScene.Game.MapControl;
                UserObject user = MapObject.User;

                if (user != null && (user.Dead || (user.Poison & PoisonType.Abyss) == PoisonType.Abyss))
                    return true;

                Light lightLayer = map.LLayer;

                if (map.MapInfo.Light == LightSetting.Light)
                    return false;

                return lightLayer.BackColour.R < 255 || lightLayer.BackColour.G < 255 || lightLayer.BackColour.B < 255;
            }

            private static int GetLightSignature()
            {
                unchecked
                {
                    int hash = 17;
                    MapControl map = GameScene.Game.MapControl;
                    UserObject user = MapObject.User;

                    hash = hash * 31 + map.Size.Width;
                    hash = hash * 31 + map.Size.Height;
                    hash = hash * 31 + (int)map.MapInfo.Light;
                    hash = hash * 31 + map.LLayer.BackColour.ToArgb();
                    hash = hash * 31 + user.CurrentLocation.X;
                    hash = hash * 31 + user.CurrentLocation.Y;
                    hash = hash * 31 + user.MovingOffSet.X;
                    hash = hash * 31 + user.MovingOffSet.Y;
                    hash = hash * 31 + user.ShakeScreenOffset.X;
                    hash = hash * 31 + user.ShakeScreenOffset.Y;
                    hash = hash * 31 + user.Light;
                    hash = hash * 31 + user.LightColour.ToArgb();
                    hash = hash * 31 + (int)user.Poison;

                    foreach (MapObject ob in map.Objects)
                    {
                        if (!ShouldDrawObjectLight(ob, user))
                            continue;

                        hash = hash * 31 + ob.ObjectID.GetHashCode();
                        hash = hash * 31 + ob.CurrentLocation.X;
                        hash = hash * 31 + ob.CurrentLocation.Y;
                        hash = hash * 31 + ob.MovingOffSet.X;
                        hash = hash * 31 + ob.MovingOffSet.Y;
                        hash = hash * 31 + ob.Light;
                        hash = hash * 31 + ob.LightColour.ToArgb();
                        hash = hash * 31 + (ob.Dead ? 1 : 0);
                    }

                    foreach (MirEffect effect in map.Effects)
                    {
                        float frameLight = effect.FrameLight;
                        if (frameLight <= 0)
                            continue;
                        if (effect is LootEffect && !LootLightVisible(effect, frameLight, RenderingPipelineManager.GetLightTextureSize())) continue;

                        hash = hash * 31 + effect.DrawX;
                        hash = hash * 31 + effect.DrawY;
                        hash = hash * 31 + (int)(frameLight * 100);
                        hash = hash * 31 + effect.FrameLightColour.ToArgb();
                    }

                    return hash;
                }
            }
            protected override void DrawControl()
            {
            }

            public override void Draw()
            {
            }
            #endregion
        }
    }

    public sealed class Cell
    {
        public int BackFile;
        public int BackImage;

        public int MiddleFile;
        public int MiddleImage;

        public int FrontFile;
        public int FrontImage;

        public int FrontAnimationFrame { get; set; }
        public int FrontAnimationTick { get; set; }
        public int FrontAnimationCount => FrontAnimationFrame & FrontFrameMask;
        public bool FrontAnimationBlend => (FrontAnimationFrame & FrontBlendBit) != 0;

        public int MiddleAnimationFrame { get; set; }
        public int MiddleAnimationTick { get; set; }
        public int MiddleAnimationCount => MiddleAnimationFrame & MiddleFrameMask;
        public bool MiddleAnimationBlend => (MiddleAnimationFrame & MiddleBlendBit) != 0;

        public int Light;

        public bool Flag;

        // --- FRONT ANIMATION ENCODING ---
        public const int FrontFrameMask = 0x0F; // lower 4 bits = frame count
        public const int FrontBlendBit = 0x80;  // bit 7 = blend flag

        // --- MIDDLE ANIMATION ENCODING ---
        public const int MiddleFrameMask = 0x0F; // lower 4 bits = frame count
        public const int MiddleBlendBit = 0x80;  // bit 7 = blend flag

        public MirLibrary MiddleLibrary;
        public MirLibrary FrontLibrary;
        public bool LibrariesLoaded;

        public List<MapObject> Objects;
        public int ObjectVersion { get; private set; }

        public bool Blocking()
        {
            if (Objects != null)
            {
                foreach (MapObject ob in Objects)
                    if (ob.Blocking) return true;
            }

            return Flag;
        }

        public void AddObject(MapObject ob)
        {
            if (Objects == null)
                Objects = new List<MapObject>();
            ObjectVersion++;

            if (ob.Race == ObjectType.Spell)
                Objects.Insert(0, ob);
            else
                Objects.Add(ob);

            ob.CurrentCell = this;
        }

        public void RemoveObject(MapObject ob)
        {
            Objects.Remove(ob);
            ObjectVersion++;

            if (Objects.Count == 0)
                Objects = null;

            ob.CurrentCell = null;
        }
    }

}
