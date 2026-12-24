using Client.Envir;
using Shared.Rendering;
using Client.Scenes;
using Client.UserModels;
using Library;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using C = Library.Network.ClientPackets;

namespace Client.Controls
{
    public sealed class DXConfigWindow : DXImageControl
    {
        public static DXConfigWindow ActiveConfig;

        public DXKeyBindWindow KeyBindWindow;

        private DXTabControl TabControl;
        public DXConfigTab GraphicsTab, SoundTab, GameTab, NetworkTab, UITab;

        //Graphics
        public DXCheckBox FullScreenCheckBox, BorderlessCheckbox, VSyncCheckBox, LimitFPSCheckBox, ClipMouseCheckBox, DebugLabelCheckBox, SmoothMoveCheckBox;
        private DXComboBox GameSizeComboBox, DefaultMonitorComboBox, LanguageComboBox, RenderingPipelineComboBox, WindowScaleComboBox, UpscalingComboBox;
        private DXComboBox UIUpscalingComboBox, FontRenderingComboBox, FontFamilyComboBox, TextOutlineComboBox;

        //Sound
        public DXCheckBox BackgroundSoundBox;
        public DXSoundBar SoundMusicBar, SoundSystemBar, SoundPlayerBar, SoundMonsterBar, SoundMagicBar;

        //Game
        private DXCheckBox DenseLootCheckBox, ItemNameCheckBox, MonsterNameCheckBox, PlayerNameCheckBox, NPCNameCheckBox, UserHealthCheckBox, MonsterHealthCheckBox, DamageNumbersCheckBox,
            EscapeCloseAllCheckBox, ShiftOpenChatCheckBox, RightClickDeTargetCheckBox, MonsterBoxVisibleCheckBox, LogChatCheckBox, DrawEffectsCheckBox,
            DrawParticlesCheckBox, DrawWeatherCheckBox, ColourGradingCheckBox, ShowTargetOutlineCheckBox, ObservableCheckBox;
        public DXCheckBox DisplayHelmetCheckBox, HideChatBarCheckBox;
        public DXButton KeyBindButton;

        //UI
        private DXComboBox UIScaleComboBox;
        public DXValueBar FontSizeBar;

        //Network
        private DXCheckBox UseNetworkConfigCheckBox;
        private DXTextBox IPAddressTextBox;
        private DXNumberBox PortBox;

        //Chat
        public DXColourControlPair LocalColourBox, GMWhisperInColourBox, WhisperInColourBox, WhisperOutColourBox, GroupColourBox, GuildColourBox, ShoutColourBox, GlobalColourBox, ObserverColourBox, HintColourBox, SystemColourBox, GainsColourBox, AnnouncementColourBox;
        public DXButton ResetColoursButton;

        //Target Outline Colours
        public DXColourControl TargetMonsterLowLevelColourBox, TargetMonsterSameLevelColourBox, TargetMonsterHighLevelColourBox, TargetMonsterFriendlyColourBox, TargetPlayerEnemyColourBox, TargetPlayerFriendlyColourBox, TargetNPCColourBox;
        public DXButton ResetTargetColoursButton;

        private DXButton CloseButton;
        private DXLabel TitleLabel;

        #region Properties

        #region Observable

        public bool Observable
        {
            get => _Observable;
            set
            {
                if (_Observable == value) return;

                bool oldValue = _Observable;
                _Observable = value;

                OnObserverableChanged(oldValue, value);
            }
        }
        private bool _Observable;
        public event EventHandler<EventArgs> ObserverableChanged;
        public void OnObserverableChanged(bool oValue, bool nValue)
        {
            ObservableCheckBox.Checked = nValue;

            ObserverableChanged?.Invoke(this, EventArgs.Empty);
        }

        #endregion

        public override void OnVisibleChanged(bool oValue, bool nValue)
        {
            base.OnVisibleChanged(oValue, nValue);

            if (!IsVisible) return;

            BringToFront();

            FullScreenCheckBox.Enabled = ActiveScene is GameScene;
            BorderlessCheckbox.Enabled = ActiveScene is GameScene;
            GameSizeComboBox.Enabled = ActiveScene is GameScene;
            DefaultMonitorComboBox.Enabled = ActiveScene is GameScene;
            RenderingPipelineComboBox.Enabled = ActiveScene is GameScene;
            UpdateScaleControlState();

            FullScreenCheckBox.Checked = Config.FullScreen;
            BorderlessCheckbox.Checked = Config.Borderless;
            GameSizeComboBox.ListBox.SelectItem(Config.GameSize);
            DefaultMonitorComboBox.ListBox.SelectItem(RenderingPipelineManager.GetSelectedMonitor());
            VSyncCheckBox.Checked = Config.VSync;
            LimitFPSCheckBox.Checked = Config.LimitFPS;
            SmoothMoveCheckBox.Checked = Config.SmoothMove;
            ClipMouseCheckBox.Checked = Config.ClipMouse;
            DebugLabelCheckBox.Checked = Config.DebugLabel;
            LanguageComboBox.ListBox.SelectItem(Config.Language);
            RenderingPipelineComboBox.ListBox.SelectItem(Config.RenderingPipeline);
            UpscalingComboBox.ListBox.SelectItem(Config.TextureUpscaling);
            WindowScaleComboBox.ListBox.SelectItem(Config.WindowScalePercent);
            UIScaleComboBox.ListBox.SelectItem(Config.UIScalePercent);
            FontSizeBar.Value = Config.FontSizeMod;

            BackgroundSoundBox.Checked = Config.SoundInBackground;
            SoundSystemBar.Value = Config.SystemVolume;
            SoundSystemBar.Muted = Config.SystemVolumeMuted;
            SoundMusicBar.Value = Config.MusicVolume;
            SoundMusicBar.Muted = Config.MusicVolumeMuted;
            SoundPlayerBar.Value = Config.PlayerVolume;
            SoundPlayerBar.Muted = Config.PlayerVolumeMuted;
            SoundMonsterBar.Value = Config.MonsterVolume;
            SoundMonsterBar.Muted = Config.MonsterVolumeMuted;
            SoundMagicBar.Value = Config.MagicVolume;
            SoundMagicBar.Muted = Config.MagicVolumeMuted;

            UseNetworkConfigCheckBox.Checked = Config.UseNetworkConfig;
            IPAddressTextBox.TextBox.Text = Config.IPAddress;
            PortBox.ValueTextBox.TextBox.Text = Config.Port.ToString();

            ItemNameCheckBox.Checked = Config.ShowItemNames;
            DenseLootCheckBox.Checked = Config.DenseLoot;
            MonsterNameCheckBox.Checked = Config.ShowMonsterNames;
            PlayerNameCheckBox.Checked = Config.ShowPlayerNames;
            NPCNameCheckBox.Checked = Config.ShowNPCNames;
            UserHealthCheckBox.Checked = Config.ShowUserHealth;
            MonsterHealthCheckBox.Checked = Config.ShowMonsterHealth;
            DamageNumbersCheckBox.Checked = Config.ShowDamageNumbers;
            DrawParticlesCheckBox.Checked = Config.DrawParticles;
            HideChatBarCheckBox.Checked = Config.HideChatBar;

            EscapeCloseAllCheckBox.Checked = Config.EscapeCloseAll;
            ShiftOpenChatCheckBox.Checked = Config.ShiftOpenChat;
            RightClickDeTargetCheckBox.Checked = Config.RightClickDeTarget;
            MonsterBoxVisibleCheckBox.Checked = Config.MonsterBoxVisible;
            LogChatCheckBox.Checked = Config.LogChat;
            DrawEffectsCheckBox.Checked = Config.DrawEffects;
            DrawWeatherCheckBox.Checked = Config.DrawWeather;
            ColourGradingCheckBox.Checked = Config.ColourGrading;
            ShowTargetOutlineCheckBox.Checked = Config.ShowTargetOutline;

            LocalColourBox.ForeColourControl.BackColour = Config.LocalTextForeColour;
            GMWhisperInColourBox.ForeColourControl.BackColour = Config.GMWhisperInTextForeColour;
            WhisperInColourBox.ForeColourControl.BackColour = Config.WhisperInTextForeColour;
            WhisperOutColourBox.ForeColourControl.BackColour = Config.WhisperOutTextForeColour;
            GroupColourBox.ForeColourControl.BackColour = Config.GroupTextForeColour;
            GuildColourBox.ForeColourControl.BackColour = Config.GuildTextForeColour;
            ShoutColourBox.ForeColourControl.BackColour = Config.ShoutTextForeColour;
            GlobalColourBox.ForeColourControl.BackColour = Config.GlobalTextForeColour;
            ObserverColourBox.ForeColourControl.BackColour = Config.ObserverTextForeColour;
            HintColourBox.ForeColourControl.BackColour = Config.HintTextForeColour;
            SystemColourBox.ForeColourControl.BackColour = Config.SystemTextForeColour;
            GainsColourBox.ForeColourControl.BackColour = Config.GainsTextForeColour;
            AnnouncementColourBox.ForeColourControl.BackColour = Config.AnnouncementTextForeColour;

            LocalColourBox.BackColourControl.BackColour = Config.LocalTextBackColour;
            GMWhisperInColourBox.BackColourControl.BackColour = Config.GMWhisperInTextBackColour;
            WhisperInColourBox.BackColourControl.BackColour = Config.WhisperInTextBackColour;
            WhisperOutColourBox.BackColourControl.BackColour = Config.WhisperOutTextBackColour;
            GroupColourBox.BackColourControl.BackColour = Config.GroupTextBackColour;
            GuildColourBox.BackColourControl.BackColour = Config.GuildTextBackColour;
            ShoutColourBox.BackColourControl.BackColour = Config.ShoutTextBackColour;
            GlobalColourBox.BackColourControl.BackColour = Config.GlobalTextBackColour;
            ObserverColourBox.BackColourControl.BackColour = Config.ObserverTextBackColour;
            HintColourBox.BackColourControl.BackColour = Config.HintTextBackColour;
            SystemColourBox.BackColourControl.BackColour = Config.SystemTextBackColour;
            GainsColourBox.BackColourControl.BackColour = Config.GainsTextBackColour;
            AnnouncementColourBox.BackColourControl.BackColour = Config.AnnouncementTextBackColour;

            TargetMonsterLowLevelColourBox.BackColour = Config.TargetMonsterLowLevelColour;
            TargetMonsterSameLevelColourBox.BackColour = Config.TargetMonsterSameLevelColour;
            TargetMonsterHighLevelColourBox.BackColour = Config.TargetMonsterHighLevelColour;
            TargetMonsterHighLevelColourBox.BackColour = Config.TargetMonsterHighLevelColour;
            TargetMonsterHighLevelColourBox.BackColour = Config.TargetMonsterHighLevelColour;
            TargetMonsterFriendlyColourBox.BackColour = Config.TargetMonsterFriendlyColour;
            TargetNPCColourBox.BackColour = Config.TargetNPCColour;
            TargetPlayerFriendlyColourBox.BackColour = Config.TargetPlayerFriendlyColour;
            TargetPlayerEnemyColourBox.BackColour = Config.TargetPlayerEnemyColour;
        }

        public override void OnParentChanged(DXControl oValue, DXControl nValue)
        {
            base.OnParentChanged(oValue, nValue);

            KeyBindWindow.Parent = nValue;
        }

        public void UpdateScaleControlState()
        {
            if (WindowScaleComboBox != null)
                WindowScaleComboBox.Enabled = ActiveScene is GameScene && !Config.FullScreen && !Config.Borderless;

            if (UIScaleComboBox != null)
                UIScaleComboBox.Enabled = ActiveScene is GameScene;
        }

        public override void OnLocationChanged(Point oValue, Point nValue)
        {
            base.OnLocationChanged(oValue, nValue);

            if (Settings != null && IsMoving)
                Settings.Location = nValue;
        }

        #region Settings

        public WindowSetting Settings;
        public WindowType Type => WindowType.ConfigBox;

        public void LoadSettings()
        {
            if (Type == WindowType.None || !CEnvir.Loaded) return;

            Settings = CEnvir.WindowSettings.Binding.FirstOrDefault(x => x.Resolution == Config.GameSize && x.Window == Type);

            if (Settings != null)
            {
                ApplySettings();
                return;
            }

            Settings = CEnvir.WindowSettings.CreateNewObject();
            Settings.Resolution = Config.GameSize;
            Settings.Window = Type;
            Settings.Size = Size;
            Settings.Visible = Visible;
            Settings.Location = Location;
        }

        public void ApplySettings()
        {
            if (Settings == null) return;

            Location = Settings.Location;

            Visible = Settings.Visible;
        }

        #endregion

        #endregion

        public DXConfigWindow()
        {
            ActiveConfig = this;

            Index = 282;
            LibraryFile = LibraryFile.Interface;
            Movable = true;
            Sort = true;
            DropShadow = true;

            CloseButton = new DXButton
            {
                Parent = this,
                Index = 15,
                LibraryFile = LibraryFile.Interface,
                Hint = CEnvir.Language.CommonControlClose,
                HintPosition = HintPosition.TopLeft
            };
            CloseButton.Location = new Point(DisplayArea.Width - CloseButton.Size.Width - 3, 3);
            CloseButton.MouseClick += (o, e) => Visible = false;

            TitleLabel = new DXWindowTitleLabel
            {
                Text = CEnvir.Language.CommonControlConfigWindowTitle,
                Parent = this,
            };
            
            KeyBindWindow = new DXKeyBindWindow
            {
                Visible = false
            };

            TabControl = new DXTabControl
            {
                Parent = this,
                Location = new Point(0, 37),
                Size = new Size(357, 365),
                Border = false,
                MarginLeft = 10,
            };

            GraphicsTab = new DXConfigTab
            {
                Parent = TabControl,
                BackColour = Color.Empty,
                Location = new Point(8, 25),
                TabButton = { Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabLabel } },
            };

            SoundTab = new DXConfigTab
            {
                Parent = TabControl,
                Border = false,
                BackColour = Color.Empty,
                Location = new Point(8, 25),
                TabButton = { Label = { Text = CEnvir.Language.CommonControlConfigWindowSoundTabLabel } },
            };

            GameTab = new DXConfigTab
            {
                Parent = TabControl,
                Border = false,
                BackColour = Color.Empty,
                Location = new Point(8, 25),
                TabButton = { Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabLabel } },
            };

            NetworkTab = new DXConfigTab
            {
                Parent = TabControl,
                Border = false,
                BackColour = Color.Empty,
                Location = new Point(8, 25),
                TabButton = { Label = { Text = CEnvir.Language.CommonControlConfigWindowNetworkTabLabel } },
            };

            UITab = new DXConfigTab
            {
                Parent = TabControl,
                Border = false,
                BackColour = Color.Empty,
                Location = new Point(8, 25),
                TabButton = { Label = { Text = CEnvir.Language.CommonControlConfigWindowUITabLabel } },
            };

            const int checkboxPadding = 0;

            #region Graphics

            #region Display

            DXConfigSection displayGraphicsSection = new(CEnvir.Language.CommonControlConfigWindowGraphicsSectionDisplayLabel)
            {
                Columns = 1,
                Parent = GraphicsTab,
                Location = new Point(0, 0)
            };
            GraphicsTab.AddSection(displayGraphicsSection);

            FullScreenCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabFullScreenLabel },
                LabelBoxPadding = checkboxPadding,
                Enabled = false
            };
            FullScreenCheckBox.CheckedChanged += (o, e) =>
            {
                if (Config.FullScreen != FullScreenCheckBox.Checked)
                {
                    RenderingPipelineManager.ToggleFullScreen();

                    if (!Config.FullScreen)
                    {
                        CEnvir.Target.SetLogicalClientSize(Config.GameSize);
                        RenderingPipelineManager.CenterOnSelectedMonitor();
                    }

                    UpdateScaleControlState();
                }
            };

            displayGraphicsSection.AddControl("", FullScreenCheckBox);

            BorderlessCheckbox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabBorderlessLabel },
                LabelBoxPadding = checkboxPadding,
                Enabled = false
            };
            BorderlessCheckbox.CheckedChanged += (o, e) =>
            {
                if (Config.Borderless == BorderlessCheckbox.Checked) return;

                Config.Borderless = BorderlessCheckbox.Checked;
                RenderingPipelineManager.ResetDevice();
                UpdateScaleControlState();
            };

            displayGraphicsSection.AddControl("", BorderlessCheckbox);

            RenderingPipelineComboBox = new DXComboBox
            {
                Size = new Size(122, DXComboBox.DefaultNormalHeight),
                Border = false,
                Background = { Visible = true },
                Enabled = false
            };
            RenderingPipelineComboBox.SelectedItemChanged += (o, e) =>
            {
                var renderingPipeline = RenderingPipelineManager.SupportsMultiplePipelines
                       ? RenderingPipelineComboBox.SelectedItem as string
                       : RenderingPipelineManager.DefaultPipelineIdentifier;

                if (string.Equals(Config.RenderingPipeline, renderingPipeline, StringComparison.OrdinalIgnoreCase)) return;

                Config.RenderingPipeline = renderingPipeline;
                RenderingPipelineManager.RequestSwitchPipeline(renderingPipeline);
            };

            foreach (string pipelineId in RenderingPipelineManager.AvailablePipelineIds.OrderBy(x => x))
            {
                new DXListBoxItem
                {
                    Parent = RenderingPipelineComboBox.ListBox,
                    Label = { Text = pipelineId },
                    Item = pipelineId
                };
            }
            displayGraphicsSection.AddControl(CEnvir.Language.CommonControlConfigWindowGraphicsTabRenderingPipelineLabel, RenderingPipelineComboBox);

            GameSizeComboBox = new DXComboBox
            {
                Size = new Size(122, DXComboBox.DefaultNormalHeight),
                Border = false,
                Background = { Visible = true },
                Enabled = false
            };
            GameSizeComboBox.SelectedItemChanged += (o, e) => 
            {
                if (GameSizeComboBox.SelectedItem is not Size gameSize || Config.GameSize == gameSize) return;

                Config.GameSize = gameSize;

                if (ActiveScene is GameScene)
                {
                    ActiveScene.Size = Config.GameSize;
                    RenderingPipelineManager.SetResolution(Config.GameSize);
                }
            };

            IReadOnlyList<Size> supportedResolutions = RenderingPipelineManager.GetSupportedResolutions();

            foreach (Size resolution in supportedResolutions)
                new DXListBoxItem
                {
                    Parent = GameSizeComboBox.ListBox,
                    Label = { Text = $"{resolution.Width} x {resolution.Height}" },
                    Item = resolution
                };

            displayGraphicsSection.AddControl(CEnvir.Language.CommonControlConfigWindowGraphicsTabGameSizeLabel, GameSizeComboBox);

            WindowScaleComboBox = new DXComboBox
            {
                Size = new Size(122, DXComboBox.DefaultNormalHeight),
                Border = false,
                Background = { Visible = true }
            };
            foreach (int percent in new[] { 0, 100, 125, 150, 175, 200, 250, 300 })
                new DXListBoxItem
                {
                    Parent = WindowScaleComboBox.ListBox,
                    Label = { Text = percent == 0 ? CEnvir.Language.CommonControlConfigWindowScaleAutomatic : $"{percent}%" },
                    Item = percent
                };
            WindowScaleComboBox.ListBox.SelectItem(Config.WindowScalePercent);
            WindowScaleComboBox.SelectedItemChanged += (o, e) =>
            {
                if (WindowScaleComboBox.SelectedItem is not int percent || Config.WindowScalePercent == percent)
                    return;

                Config.WindowScalePercent = percent;
                CEnvir.Target.ApplyWindowScale();
            };
            displayGraphicsSection.AddControl(CEnvir.Language.CommonControlConfigWindowScaleLabel, WindowScaleComboBox);

            DXComboBox AddGraphicsChoice(string label, string[] choices, int selected, Action<int> change)
            {
                DXComboBox box = new()
                {
                    Size = new Size(122, DXComboBox.DefaultNormalHeight),
                    Border = false,
                    Background = { Visible = true }
                };
                for (int i = 0; i < choices.Length; i++)
                    new DXListBoxItem { Parent = box.ListBox, Label = { Text = choices[i] }, Item = i };
                box.ListBox.SelectItem(selected);
                box.SelectedItemChanged += (_, _) =>
                {
                    if (box.SelectedItem is int index && index >= 0 && index < choices.Length)
                        change(index);
                };
                displayGraphicsSection.AddControl(label, box);
                return box;
            }

            string[] modes =
            {
                CEnvir.Language.CommonControlConfigWindowGraphicsTabUpscaleOriginal,
                CEnvir.Language.CommonControlConfigWindowGraphicsTabUpscaleSmooth,
                CEnvir.Language.CommonControlConfigWindowGraphicsTabUpscaleSharp,
                CEnvir.Language.CommonControlConfigWindowGraphicsTabUpscaleEnhanced
            };
            UpscalingComboBox = AddGraphicsChoice(CEnvir.Language.CommonControlConfigWindowGraphicsTabTextureUpscalingLabel,
                modes, Config.TextureUpscaling, index => Config.TextureUpscaling = index);
            UIUpscalingComboBox = AddGraphicsChoice(CEnvir.Language.CommonControlConfigWindowGraphicsTabUIUpscaling,
                modes, Config.UITextureUpscaling, index =>
                {
                    if (Config.UITextureUpscaling == index) return;
                    Config.UITextureUpscaling = index;
                    Program.InvalidateUiRenderCaches();
                });
            FontRenderingComboBox = AddGraphicsChoice(CEnvir.Language.CommonControlConfigWindowGraphicsTabFontRendering,
                [modes[0], CEnvir.Language.CommonControlConfigWindowGraphicsTabHighQuality], Config.HighQualityFonts ? 1 : 0, index =>
                {
                    if (Config.HighQualityFonts == (index == 1)) return;
                    Config.HighQualityFonts = index == 1;
                    Program.InvalidateUiRenderCaches();
                });
            string[] families = new[] { "Segoe UI", "Tahoma", "Microsoft Sans Serif", Config.FontName }
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            FontFamilyComboBox = AddGraphicsChoice(CEnvir.Language.CommonControlConfigWindowGraphicsTabFontFamily,
                families, Array.FindIndex(families, f => f.Equals(Config.FontName, StringComparison.OrdinalIgnoreCase)), index =>
                {
                    if (Config.FontName == families[index]) return;
                    Config.FontName = families[index];
                    Program.InvalidateUiRenderCaches();
                    foreach (var section in GraphicsTab.Sections) section.UpdateControlLocations();
                });
            TextOutlineComboBox = AddGraphicsChoice(CEnvir.Language.CommonControlConfigWindowGraphicsTabTextOutline,
                [CEnvir.Language.CommonControlConfigWindowGraphicsTabStandard, CEnvir.Language.CommonControlConfigWindowGraphicsTabThin], Config.ThinTextOutline ? 1 : 0, index =>
                {
                    if (Config.ThinTextOutline == (index == 1)) return;
                    Config.ThinTextOutline = index == 1;
                    Program.InvalidateUiRenderCaches();
                });

            UpdateScaleControlState();

            DefaultMonitorComboBox = new DXComboBox
            {
                Size = new Size(122, DXComboBox.DefaultNormalHeight),
                Border = false,
                Background = { Visible = true },
                Enabled = false
            };
            DefaultMonitorComboBox.SelectedItemChanged += (o, e) =>
            {
                if (DefaultMonitorComboBox.SelectedItem is not DisplayMonitorInfo monitor)
                    return;

                if (monitor.Equals(RenderingPipelineManager.GetSelectedMonitor())) return;

                RenderingPipelineManager.SelectMonitor(monitor.Index);
            };

            foreach (DisplayMonitorInfo monitor in RenderingPipelineManager.GetDisplayMonitors())
                new DXListBoxItem
                {
                    Parent = DefaultMonitorComboBox.ListBox,
                    Label = { Text = monitor.DisplayName },
                    Item = monitor
                };

            displayGraphicsSection.AddControl(CEnvir.Language.CommonControlConfigWindowGraphicsTabDefaultMonitorLabel, DefaultMonitorComboBox);

            VSyncCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabVSyncLabel },
                LabelBoxPadding = checkboxPadding
            };
            VSyncCheckBox.CheckedChanged += (o, e) =>
            {
                if (Config.VSync == VSyncCheckBox.Checked) return;

                Config.VSync = VSyncCheckBox.Checked;
                RenderingPipelineManager.ResetDevice();
            };

            displayGraphicsSection.AddControl("", VSyncCheckBox);

            LimitFPSCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabLimitFPSLabel },
                LabelBoxPadding = checkboxPadding
            };
            LimitFPSCheckBox.CheckedChanged += (o, e) => Config.LimitFPS = LimitFPSCheckBox.Checked;

            displayGraphicsSection.AddControl("", LimitFPSCheckBox);

            #endregion

            #region Usability

            DXConfigSection displayUsabilitySection = new(CEnvir.Language.CommonControlConfigWindowGraphicsSectionUsabilityLabel)
            {
                Columns = 1,
                Parent = GraphicsTab,
                Location = new Point(0, displayGraphicsSection.Size.Height )
            };
            GraphicsTab.AddSection(displayUsabilitySection);

            SmoothMoveCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabSmoothMoveLabel },
                LabelBoxPadding = checkboxPadding
            };
            SmoothMoveCheckBox.CheckedChanged += (o, e) => Config.SmoothMove = SmoothMoveCheckBox.Checked;
            displayUsabilitySection.AddControl("", SmoothMoveCheckBox);

            ClipMouseCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabClipMouseLabel },
                LabelBoxPadding = checkboxPadding
            };
            ClipMouseCheckBox.CheckedChanged += (o, e) => Config.ClipMouse = ClipMouseCheckBox.Checked;
            displayUsabilitySection.AddControl("", ClipMouseCheckBox);

            DebugLabelCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabDebugLabelLabel },
                LabelBoxPadding = checkboxPadding
            };
            DebugLabelCheckBox.CheckedChanged += (o, e) => Config.DebugLabel = DebugLabelCheckBox.Checked;
            displayUsabilitySection.AddControl("", DebugLabelCheckBox);

            LanguageComboBox = new DXComboBox
            {
                Size = new Size(122, DXComboBox.DefaultNormalHeight),
                Border = false,
                Background = { Visible = true }
            };
            LanguageComboBox.SelectedItemChanged += (o, e) =>
            {
                if (LanguageComboBox.SelectedItem is not string language || string.Equals(Config.Language, language, StringComparison.Ordinal)) return;

                Config.Language = language;

                CEnvir.LoadLanguage();

                if (CEnvir.Connection != null && CEnvir.Connection.ServerConnected)
                    CEnvir.Enqueue(new C.SelectLanguage { Language = Config.Language });
            };

            foreach (string language in Globals.Languages)
                new DXListBoxItem
                {
                    Parent = LanguageComboBox.ListBox,
                    Label = { Text = language },
                    Item = language
                };
            displayUsabilitySection.AddControl(CEnvir.Language.CommonControlConfigWindowGraphicsTabLanguageLabel, LanguageComboBox);

            #endregion

            #region Effects

            DXConfigSection displayEffectsSection = new(CEnvir.Language.CommonControlConfigWindowGraphicsSectionEffectsLabel)
            {
                Columns = 2,
                Parent = GraphicsTab,
                Location = new Point(0, displayGraphicsSection.Size.Height + displayUsabilitySection.Size.Height)
            };
            GraphicsTab.AddSection(displayEffectsSection);

            DrawParticlesCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabDrawParticlesLabel },
            };
            DrawParticlesCheckBox.CheckedChanged += (o, e) => Config.DrawParticles = DrawParticlesCheckBox.Checked;
            displayEffectsSection.AddControl("", DrawParticlesCheckBox);

            DrawEffectsCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabDrawEffectsLabel },
            };
            DrawEffectsCheckBox.CheckedChanged += (o, e) => Config.DrawEffects = DrawEffectsCheckBox.Checked;
            displayEffectsSection.AddControl("", DrawEffectsCheckBox);

            DrawWeatherCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabDrawWeatherLabel },
            };
            DrawWeatherCheckBox.CheckedChanged += (o, e) => Config.DrawWeather = DrawWeatherCheckBox.Checked;
            displayEffectsSection.AddControl("", DrawWeatherCheckBox);

            ColourGradingCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabColourGradingLabel },
            };
            ColourGradingCheckBox.CheckedChanged += (o, e) => Config.ColourGrading = ColourGradingCheckBox.Checked;
            displayEffectsSection.AddControl("", ColourGradingCheckBox);

            DisplayHelmetCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGraphicsTabDisplayHelmetLabel },
            };
            DisplayHelmetCheckBox.MouseClick += (o, e) =>
            {
                CEnvir.Enqueue(new C.HelmetToggle { HideHelmet = DisplayHelmetCheckBox.Checked });
            };
            displayEffectsSection.AddControl("", DisplayHelmetCheckBox);


            #endregion

            #endregion

            #region Sound

            #region Options

            DXConfigSection soundSettingsSection = new DXConfigSection(CEnvir.Language.CommonControlConfigWindowSoundsSectionOptionsLabel)
            {
                Columns = 1,
                Parent = SoundTab,
                Location = new Point(0, 0)
            };
            SoundTab.AddSection(soundSettingsSection);

            BackgroundSoundBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowSoundTabBackgroundSoundLabel },
                LabelBoxPadding = checkboxPadding,
                Checked = Config.SoundInBackground,
            };
            BackgroundSoundBox.CheckedChanged += (o, e) =>
            {
                Config.SoundInBackground = BackgroundSoundBox.Checked;
                DXSoundManager.UpdateFlags();
            };
            soundSettingsSection.AddControl("", BackgroundSoundBox);

            #endregion

            #region Volume

            DXConfigSection soundVolumeSection = new DXConfigSection(CEnvir.Language.CommonControlConfigWindowSoundsSectionVolumeLabel)
            {
                Columns = 1,
                Parent = SoundTab,
            };
            SoundTab.AddSection(soundVolumeSection);

            SoundMusicBar = new DXSoundBar
            {
                Parent = soundVolumeSection
            };
            SoundMusicBar.ValueChanged += (o, e) =>
            {
                Config.MusicVolume = SoundMusicBar.Value;
                DXSoundManager.AdjustVolume();
            };
            SoundMusicBar.MutedChanged += (o, e) =>
            {
                Config.MusicVolumeMuted = SoundMusicBar.Muted;
                DXSoundManager.AdjustVolume();
            };
            soundVolumeSection.AddControl(CEnvir.Language.CommonControlConfigWindowSoundTabMusicVolumeLabel, SoundMusicBar);
    
            SoundSystemBar = new DXSoundBar
            {
                Parent = soundVolumeSection
            };
            SoundSystemBar.ValueChanged += (o, e) =>
            {
                Config.SystemVolume = SoundSystemBar.Value;
                DXSoundManager.AdjustVolume();
            };
            SoundSystemBar.MutedChanged += (o, e) =>
            {
                Config.SystemVolumeMuted = SoundSystemBar.Muted;
                DXSoundManager.AdjustVolume();
            };
            soundVolumeSection.AddControl(CEnvir.Language.CommonControlConfigWindowSoundTabSystemVolumeLabel, SoundSystemBar);
            
            SoundPlayerBar = new();
            SoundPlayerBar.ValueChanged += (o, e) =>
            {
                Config.PlayerVolume = SoundPlayerBar.Value;
                DXSoundManager.AdjustVolume();
            };
            SoundPlayerBar.MutedChanged += (o, e) =>
            {
                Config.PlayerVolumeMuted = SoundPlayerBar.Muted;
                DXSoundManager.AdjustVolume();
            };
            soundVolumeSection.AddControl(CEnvir.Language.CommonControlConfigWindowSoundTabPlayerVolumeLabel, SoundPlayerBar);
            
            SoundMonsterBar = new();
            SoundMonsterBar.ValueChanged += (o, e) =>
            {
                Config.MonsterVolume = SoundMonsterBar.Value;
                DXSoundManager.AdjustVolume();
            };
            SoundMonsterBar.MutedChanged += (o, e) =>
            {
                Config.MonsterVolumeMuted = SoundMonsterBar.Muted;
                DXSoundManager.AdjustVolume();
            };
            soundVolumeSection.AddControl(CEnvir.Language.CommonControlConfigWindowSoundTabMonsterVolumeLabel, SoundMonsterBar);
            
            SoundMagicBar = new();
            SoundMagicBar.ValueChanged += (o, e) =>
            {
                Config.MagicVolume = SoundMagicBar.Value;
                DXSoundManager.AdjustVolume();
            };
            SoundMagicBar.MutedChanged += (o, e) =>
            {
                Config.MagicVolumeMuted = SoundMagicBar.Muted;
                DXSoundManager.AdjustVolume();
            };
            soundVolumeSection.AddControl(CEnvir.Language.CommonControlConfigWindowSoundTabMagicVolumeLabel, SoundMagicBar);

            #endregion

            #endregion

            #region Game

            #region Settings


            DXConfigSection gameSettingsSection = new(CEnvir.Language.CommonControlConfigWindowGameSectionSettingsLabel)
            {
                Columns = 2,
                Parent = GameTab,
            };
            GameTab.AddSection(gameSettingsSection);

            ItemNameCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabItemNameLabel },
            };
            ItemNameCheckBox.CheckedChanged += (o, e) => Config.ShowItemNames = ItemNameCheckBox.Checked;
            gameSettingsSection.AddControl("", ItemNameCheckBox);

            DenseLootCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.GroundLootDenseLabel },
                Hint = CEnvir.Language.GroundLootDenseHint,
            };
            DenseLootCheckBox.CheckedChanged += (o, e) => Config.DenseLoot = DenseLootCheckBox.Checked;
            gameSettingsSection.AddControl("", DenseLootCheckBox);

            MonsterNameCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabMonsterNameLabel },
            };
            MonsterNameCheckBox.CheckedChanged += (o, e) => Config.ShowMonsterNames = MonsterNameCheckBox.Checked;
            gameSettingsSection.AddControl("", MonsterNameCheckBox);

            PlayerNameCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabPlayerNameLabel },
            };
            PlayerNameCheckBox.CheckedChanged += (o, e) => Config.ShowPlayerNames = PlayerNameCheckBox.Checked;
            gameSettingsSection.AddControl("", PlayerNameCheckBox);

            NPCNameCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabNPCNameLabel },
            };
            NPCNameCheckBox.CheckedChanged += (o, e) => Config.ShowNPCNames = NPCNameCheckBox.Checked;
            gameSettingsSection.AddControl("", NPCNameCheckBox);

            UserHealthCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabUserHealthLabel },
            };
            UserHealthCheckBox.CheckedChanged += (o, e) => Config.ShowUserHealth = UserHealthCheckBox.Checked;
            gameSettingsSection.AddControl("", UserHealthCheckBox);

            MonsterHealthCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabMonsterHealthLabel },
            };
            MonsterHealthCheckBox.CheckedChanged += (o, e) => Config.ShowMonsterHealth = MonsterHealthCheckBox.Checked;
            gameSettingsSection.AddControl("", MonsterHealthCheckBox);

            DamageNumbersCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabDamageNumbersLabel },
            };
            DamageNumbersCheckBox.CheckedChanged += (o, e) => Config.ShowDamageNumbers = DamageNumbersCheckBox.Checked;
            gameSettingsSection.AddControl("", DamageNumbersCheckBox);

            RightClickDeTargetCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabRightClickDeTargetLabel },
                Hint = CEnvir.Language.CommonControlConfigWindowGameTabRightClickDeTargetHint
            };
            RightClickDeTargetCheckBox.CheckedChanged += (o, e) => Config.RightClickDeTarget = RightClickDeTargetCheckBox.Checked;
            gameSettingsSection.AddControl("", RightClickDeTargetCheckBox);

            MonsterBoxVisibleCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabMonsterBoxVisibleLabel },
            };
            MonsterBoxVisibleCheckBox.CheckedChanged += (o, e) => Config.MonsterBoxVisible = MonsterBoxVisibleCheckBox.Checked;
            gameSettingsSection.AddControl("", MonsterBoxVisibleCheckBox);

            ShowTargetOutlineCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabShowTargetOutlineLabel },
            };
            ShowTargetOutlineCheckBox.CheckedChanged += (o, e) => Config.ShowTargetOutline = ShowTargetOutlineCheckBox.Checked;
            gameSettingsSection.AddControl("", ShowTargetOutlineCheckBox);

            ObservableCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowGameTabObservableLabel },
            };
            ObservableCheckBox.CheckedChanged += (o, e) =>
            {
                if (ObservableCheckBox.Checked == Observable) return;

                if (GameScene.Game == null) return;
                if (GameScene.Game.Observer) return;
                if (!GameScene.Game.User.InSafeZone)
                {
                    GameScene.Game.ReceiveChat(CEnvir.Language.SpectatorModeWarningInSafezone, MessageType.System);
                    ObservableCheckBox.Checked = Observable;
                    return;
                }

                CEnvir.Enqueue(new C.ObservableSwitch { Allow = !Observable });
            };
            gameSettingsSection.AddControl("", ObservableCheckBox);

            #endregion

            #region Target Colours

            DXConfigSection targetColoursSection = new(CEnvir.Language.CommonControlConfigWindowUISectionTargetColoursLabel)
            {
                Columns = 2,
                Parent = GameTab,
            };
            GameTab.AddSection(targetColoursSection);

            TargetMonsterLowLevelColourBox = new DXColourControl { AllowNoColour = true };
            TargetMonsterLowLevelColourBox.BackColourChanged += (o, e) => Config.TargetMonsterLowLevelColour = TargetMonsterLowLevelColourBox.BackColour;
            targetColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowTargetColoursTabMonsterLowLabel, TargetMonsterLowLevelColourBox);

            TargetMonsterSameLevelColourBox = new DXColourControl { AllowNoColour = true };
            TargetMonsterSameLevelColourBox.BackColourChanged += (o, e) => Config.TargetMonsterSameLevelColour = TargetMonsterSameLevelColourBox.BackColour;
            targetColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowTargetColoursTabMonsterSameLabel, TargetMonsterSameLevelColourBox);

            TargetMonsterHighLevelColourBox = new DXColourControl { AllowNoColour = true };
            TargetMonsterHighLevelColourBox.BackColourChanged += (o, e) => Config.TargetMonsterHighLevelColour = TargetMonsterHighLevelColourBox.BackColour;
            targetColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowTargetColoursTabMonsterHighLabel, TargetMonsterHighLevelColourBox);

            TargetMonsterFriendlyColourBox = new DXColourControl { AllowNoColour = true };
            TargetMonsterFriendlyColourBox.BackColourChanged += (o, e) => Config.TargetMonsterFriendlyColour = TargetMonsterFriendlyColourBox.BackColour;
            targetColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowTargetColoursTabMonsterFriendlyLabel, TargetMonsterFriendlyColourBox);

            TargetPlayerFriendlyColourBox = new DXColourControl { AllowNoColour = true };
            TargetPlayerFriendlyColourBox.BackColourChanged += (o, e) => Config.TargetPlayerFriendlyColour = TargetPlayerFriendlyColourBox.BackColour;
            targetColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowTargetColoursTabPlayerFriendlyLabel, TargetPlayerFriendlyColourBox);

            TargetPlayerEnemyColourBox = new DXColourControl { AllowNoColour = true };
            TargetPlayerEnemyColourBox.BackColourChanged += (o, e) => Config.TargetPlayerEnemyColour = TargetPlayerEnemyColourBox.BackColour;
            targetColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowTargetColoursTabPlayerEnemyLabel, TargetPlayerEnemyColourBox);

            TargetNPCColourBox = new DXColourControl { AllowNoColour = true };
            TargetNPCColourBox.BackColourChanged += (o, e) => Config.TargetNPCColour = TargetNPCColourBox.BackColour;
            targetColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowTargetColoursTabNPCLabel, TargetNPCColourBox);

            ResetTargetColoursButton = new DXButton
            {
                Size = new Size(80, SmallButtonHeight),
                ButtonType = ButtonType.SmallButton,
                Label = { Text = CEnvir.Language.CommonControlConfigWindowColoursTabResetColoursButtonLabel }
            };

            ResetTargetColoursButton.MouseClick += (o, e) =>
            {
                TargetMonsterLowLevelColourBox.BackColour = Color.LimeGreen;
                TargetMonsterSameLevelColourBox.BackColour = Color.Yellow;
                TargetMonsterHighLevelColourBox.BackColour = Color.Red;
                TargetMonsterFriendlyColourBox.BackColour = Color.Cyan;
                TargetPlayerFriendlyColourBox.BackColour = Color.Cyan;
                TargetPlayerEnemyColourBox.BackColour = Color.Red;
                TargetNPCColourBox.BackColour = Color.Cyan;
            };
            targetColoursSection.AddControl("", ResetTargetColoursButton);
            #endregion

            #endregion

            #region Network

            DXConfigSection networkSettingsSection = new(CEnvir.Language.CommonControlConfigWindowNetworkSectionSettingsLabel)
            {
                Columns = 1,
                Parent = NetworkTab,
            };
            NetworkTab.AddSection(networkSettingsSection);

            UseNetworkConfigCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowNetworkTabUseNetworkConfigLabel },
                Parent = NetworkTab,
                Checked = Config.FullScreen,
            };
            networkSettingsSection.AddControl("", UseNetworkConfigCheckBox);

            IPAddressTextBox = new DXTextBox
            {
                Location = new Point(104, 35),
                Size = new Size(100, 16),
                Parent = NetworkTab,
            };
            networkSettingsSection.AddControl(CEnvir.Language.CommonControlConfigWindowNetworkTabUseIPAddressLabel, IPAddressTextBox);

            PortBox = new DXNumberBox
            {
                Parent = NetworkTab,
                Change = 100,
                MaxValue = ushort.MaxValue,
                Location = new Point(104, 60)
            };

            networkSettingsSection.AddControl(CEnvir.Language.CommonControlConfigWindowNetworkTabUsePortLabel, PortBox);

            #endregion

            #region UI

            #region Settings

            DXConfigSection uiSettingsSection = new(CEnvir.Language.CommonControlConfigWindowUISectionSettingsLabel)
            {
                Columns = 2,
                Parent = UITab,
            };
            UITab.AddSection(uiSettingsSection);

            HideChatBarCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowUITabHideChatBarLabel },
                Hint = "Hide chat bar when not active"
            };
            HideChatBarCheckBox.MouseClick += (o, e) =>
            {
                if (HideChatBarCheckBox.Checked)
                {
                    GameScene.Game.ChatTextBox.Visible = true;
                }
            };
            HideChatBarCheckBox.CheckedChanged += (o, e) => Config.HideChatBar = HideChatBarCheckBox.Checked;
            uiSettingsSection.AddControl("", HideChatBarCheckBox);

            ShiftOpenChatCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowUITabShiftOpenChatLabel },
                Hint = CEnvir.Language.CommonControlConfigWindowUITabShiftOpenChatHint
            };
            ShiftOpenChatCheckBox.CheckedChanged += (o, e) => Config.ShiftOpenChat = ShiftOpenChatCheckBox.Checked;
            uiSettingsSection.AddControl("", ShiftOpenChatCheckBox);

            EscapeCloseAllCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowUITabEscapeCloseAllLabel },
            };
            EscapeCloseAllCheckBox.CheckedChanged += (o, e) => Config.EscapeCloseAll = EscapeCloseAllCheckBox.Checked;
            uiSettingsSection.AddControl("", EscapeCloseAllCheckBox);

            LogChatCheckBox = new DXCheckBox
            {
                Label = { Text = CEnvir.Language.CommonControlConfigWindowUITabLogChatLabel },
            };
            LogChatCheckBox.CheckedChanged += (o, e) => Config.LogChat = LogChatCheckBox.Checked;
            uiSettingsSection.AddControl("", LogChatCheckBox);

            KeyBindButton = new DXButton
            {
                Size = new Size(80, SmallButtonHeight),
                ButtonType = ButtonType.SmallButton,
                Label = { Text = CEnvir.Language.CommonControlConfigWindowUITabKeyBindButtonLabel }
            };
            KeyBindButton.MouseClick += (o, e) => KeyBindWindow.Visible = !KeyBindWindow.Visible;
            uiSettingsSection.AddControl("", KeyBindButton);

            DXConfigSection uiScalingSection = new(CEnvir.Language.CommonControlConfigWindowUISectionScalingLabel)
            {
                Columns = 1,
                Parent = UITab,
            };
            UITab.AddSection(uiScalingSection);

            UIScaleComboBox = new DXComboBox
            {
                Size = new Size(122, DXComboBox.DefaultNormalHeight),
                Border = false,
                Background = { Visible = true }
            };
            foreach (int percent in new[] { 100, 125, 150, 175, 200, 250, 300 })
                new DXListBoxItem
                {
                    Parent = UIScaleComboBox.ListBox,
                    Label = { Text = $"{percent}%" },
                    Item = percent
                };
            UIScaleComboBox.ListBox.SelectItem(Config.UIScalePercent);
            UIScaleComboBox.SelectedItemChanged += (o, e) =>
            {
                if (UIScaleComboBox.SelectedItem is not int percent || Config.UIScalePercent == percent)
                    return;

                float previousScale = Math.Clamp(Config.UIScalePercent / 100F, 1F, 3F);
                Config.UIScalePercent = percent;
                CEnvir.Target.ApplyUIScale(previousScale);
            };
            uiScalingSection.AddControl(CEnvir.Language.CommonControlConfigWindowUITabUIScaleLabel, UIScaleComboBox);
            UpdateScaleControlState();

            FontSizeBar = new DXValueBar(
                Config.MinimumFontSizeModifier,
                Config.MaximumFontSizeModifier,
                0.25F,
                value => value.ToString("+0.##;-0.##;0"))
            {
                Parent = uiScalingSection,
                Hint = CEnvir.Language.CommonControlConfigWindowUITabFontSizeModifierHint,
            };
            FontSizeBar.ValueChanged += (o, e) => Config.FontSizeMod = FontSizeBar.Value;
            uiScalingSection.AddControl(CEnvir.Language.CommonControlConfigWindowUITabFontSizeModifierLabel, FontSizeBar);

            #endregion

            #region Colours

            DXConfigSection uiColoursSection = new(CEnvir.Language.CommonControlConfigWindowUISectionColoursLabel)
            {
                Columns = 2,
                Parent = UITab,
            };
            UITab.AddSection(uiColoursSection);

            LocalColourBox = new DXColourControlPair();
            LocalColourBox.ForeColourPairChanged += (o, e) => Config.LocalTextForeColour = LocalColourBox.ForeColourControl.BackColour;
            LocalColourBox.BackColourPairChanged += (o, e) => Config.LocalTextBackColour = LocalColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabLocalChatLabel, LocalColourBox);

            GMWhisperInColourBox = new DXColourControlPair();
            GMWhisperInColourBox.ForeColourPairChanged += (o, e) => Config.GMWhisperInTextForeColour = GMWhisperInColourBox.ForeColourControl.BackColour;
            GMWhisperInColourBox.BackColourPairChanged += (o, e) => Config.GMWhisperInTextBackColour = GMWhisperInColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabGMWhisperInLabel, GMWhisperInColourBox);

            WhisperInColourBox = new DXColourControlPair();
            WhisperInColourBox.ForeColourPairChanged += (o, e) => Config.WhisperInTextForeColour = WhisperInColourBox.ForeColourControl.BackColour;
            WhisperInColourBox.BackColourPairChanged += (o, e) => Config.WhisperInTextBackColour = WhisperInColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabWhisperInLabel, WhisperInColourBox);

            WhisperOutColourBox = new DXColourControlPair();
            WhisperOutColourBox.ForeColourPairChanged += (o, e) => Config.WhisperOutTextForeColour = WhisperOutColourBox.ForeColourControl.BackColour;
            WhisperOutColourBox.BackColourPairChanged += (o, e) => Config.WhisperOutTextBackColour = WhisperOutColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabWhisperOutLabel, WhisperOutColourBox);

            GroupColourBox = new DXColourControlPair();
            GroupColourBox.ForeColourPairChanged += (o, e) => Config.GroupTextForeColour = GroupColourBox.ForeColourControl.BackColour;
            GroupColourBox.BackColourPairChanged += (o, e) => Config.GroupTextBackColour = GroupColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabGroupChatLabel, GroupColourBox);

            GuildColourBox = new DXColourControlPair();
            GuildColourBox.ForeColourPairChanged += (o, e) => Config.GuildTextForeColour = GuildColourBox.ForeColourControl.BackColour;
            GuildColourBox.BackColourPairChanged += (o, e) => Config.GuildTextBackColour = GuildColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabGuildChatLabel, GuildColourBox);

            ShoutColourBox = new DXColourControlPair();
            ShoutColourBox.ForeColourPairChanged += (o, e) => Config.ShoutTextForeColour = ShoutColourBox.ForeColourControl.BackColour;
            ShoutColourBox.BackColourPairChanged += (o, e) => Config.ShoutTextBackColour = ShoutColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabShoutChatLabel, ShoutColourBox);

            GlobalColourBox = new DXColourControlPair();
            GlobalColourBox.ForeColourPairChanged += (o, e) => Config.GlobalTextForeColour = GlobalColourBox.ForeColourControl.BackColour;
            GlobalColourBox.BackColourPairChanged += (o, e) => Config.GlobalTextBackColour = GlobalColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabGlobalChatLabel, GlobalColourBox);

            ObserverColourBox = new DXColourControlPair();
            ObserverColourBox.ForeColourPairChanged += (o, e) => Config.ObserverTextForeColour = ObserverColourBox.ForeColourControl.BackColour;
            ObserverColourBox.BackColourPairChanged += (o, e) => Config.ObserverTextBackColour = ObserverColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabObserverChatLabel, ObserverColourBox);

            HintColourBox = new DXColourControlPair();
            HintColourBox.ForeColourPairChanged += (o, e) => Config.HintTextForeColour = HintColourBox.ForeColourControl.BackColour;
            HintColourBox.BackColourPairChanged += (o, e) => Config.HintTextBackColour = HintColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabHintTextLabel, HintColourBox);

            SystemColourBox = new DXColourControlPair();
            SystemColourBox.ForeColourPairChanged += (o, e) => Config.SystemTextForeColour = SystemColourBox.ForeColourControl.BackColour;
            SystemColourBox.BackColourPairChanged += (o, e) => Config.SystemTextBackColour = SystemColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabSystemTextLabel, SystemColourBox);

            GainsColourBox = new DXColourControlPair();
            GainsColourBox.ForeColourPairChanged += (o, e) => Config.GainsTextForeColour = GainsColourBox.ForeColourControl.BackColour;
            GainsColourBox.BackColourPairChanged += (o, e) => Config.GainsTextBackColour = GainsColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabGainsTextLabel, GainsColourBox);

            AnnouncementColourBox = new DXColourControlPair();
            AnnouncementColourBox.ForeColourPairChanged += (o, e) => Config.AnnouncementTextForeColour = AnnouncementColourBox.ForeColourControl.BackColour;
            AnnouncementColourBox.BackColourPairChanged += (o, e) => Config.AnnouncementTextBackColour = AnnouncementColourBox.BackColourControl.BackColour;
            uiColoursSection.AddControl(CEnvir.Language.CommonControlConfigWindowColoursTabAnnouncementsLabel, AnnouncementColourBox);

            ResetColoursButton = new DXButton
            {
                Size = new Size(80, SmallButtonHeight),
                ButtonType = ButtonType.SmallButton,
                Label = { Text = CEnvir.Language.CommonControlConfigWindowColoursTabResetColoursButtonLabel }
            };
            ResetColoursButton.MouseClick += (o, e) =>
            {
                LocalColourBox.ForeColourControl.BackColour = Color.White;
                GMWhisperInColourBox.ForeColourControl.BackColour = Color.Red;
                WhisperInColourBox.ForeColourControl.BackColour = Color.Cyan;
                WhisperOutColourBox.ForeColourControl.BackColour = Color.Aquamarine;
                GroupColourBox.ForeColourControl.BackColour = Color.Plum;
                GuildColourBox.ForeColourControl.BackColour = Color.LightPink;
                ShoutColourBox.ForeColourControl.BackColour = Color.Yellow;
                GlobalColourBox.ForeColourControl.BackColour = Color.Lime;
                ObserverColourBox.ForeColourControl.BackColour = Color.Silver;
                HintColourBox.ForeColourControl.BackColour = Color.AntiqueWhite;
                SystemColourBox.ForeColourControl.BackColour = Color.Red;
                GainsColourBox.ForeColourControl.BackColour = Color.GreenYellow;
                AnnouncementColourBox.ForeColourControl.BackColour = Color.DarkBlue;

                LocalColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                GMWhisperInColourBox.BackColourControl.BackColour = Color.FromArgb(255, 255, 255, 255);
                WhisperInColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                WhisperOutColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                GroupColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                GuildColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                ShoutColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                GlobalColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                ObserverColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                HintColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                SystemColourBox.BackColourControl.BackColour = Color.FromArgb(255, 255, 255, 255);
                GainsColourBox.BackColourControl.BackColour = Color.FromArgb(0, 0, 0, 0);
                AnnouncementColourBox.BackColourControl.BackColour = Color.FromArgb(255, 255, 255, 255);
            };
            uiColoursSection.AddControl("", ResetColoursButton);

            #endregion

            #endregion
        }

        #region IDisposable

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                if (ActiveConfig == this)
                    ActiveConfig = null;

                if (TitleLabel != null)
                {
                    if (!TitleLabel.IsDisposed)
                        TitleLabel.Dispose();
                    TitleLabel = null;
                }

                if (CloseButton  != null)
                {
                    if (!CloseButton.IsDisposed)
                        CloseButton.Dispose();

                    CloseButton = null;
                }

                if (TabControl != null)
                {
                    if (!TabControl.IsDisposed)
                        TabControl.Dispose();

                    TabControl = null;
                }

                if (KeyBindWindow != null)
                {
                    if (!KeyBindWindow.IsDisposed)
                        KeyBindWindow.Dispose();

                    KeyBindWindow = null;
                }

                #region Graphics
                if (GraphicsTab != null)
                {
                    if (!GraphicsTab.IsDisposed)
                        GraphicsTab.Dispose();

                    GraphicsTab = null;
                }

                if (FullScreenCheckBox != null)
                {
                    if (!FullScreenCheckBox.IsDisposed)
                        FullScreenCheckBox.Dispose();

                    FullScreenCheckBox = null;
                }

                if (VSyncCheckBox != null)
                {
                    if (!VSyncCheckBox.IsDisposed)
                        VSyncCheckBox.Dispose();

                    VSyncCheckBox = null;
                }

                if (LimitFPSCheckBox != null)
                {
                    if (!LimitFPSCheckBox.IsDisposed)
                        LimitFPSCheckBox.Dispose();

                    LimitFPSCheckBox = null;
                }
                if (SmoothMoveCheckBox != null)
                {
                    if (!SmoothMoveCheckBox.IsDisposed)
                        SmoothMoveCheckBox.Dispose();

                    SmoothMoveCheckBox = null;
                }
                if (ClipMouseCheckBox != null)
                {
                    if (!ClipMouseCheckBox.IsDisposed)
                        ClipMouseCheckBox.Dispose();

                    ClipMouseCheckBox = null;
                }
                if (DebugLabelCheckBox != null)
                {
                    if (!DebugLabelCheckBox.IsDisposed)
                        DebugLabelCheckBox.Dispose();

                    DebugLabelCheckBox = null;
                }

                if (GameSizeComboBox != null)
                {
                    if (!GameSizeComboBox.IsDisposed)
                        GameSizeComboBox.Dispose();

                    GameSizeComboBox = null;
                }

                UIUpscalingComboBox?.Dispose();
                FontRenderingComboBox?.Dispose();
                FontFamilyComboBox?.Dispose();
                TextOutlineComboBox?.Dispose();
                UIUpscalingComboBox = FontRenderingComboBox = FontFamilyComboBox = TextOutlineComboBox = null;
                UpscalingComboBox?.Dispose();
                UpscalingComboBox = null;

                if (WindowScaleComboBox != null)
                {
                    if (!WindowScaleComboBox.IsDisposed)
                        WindowScaleComboBox.Dispose();

                    WindowScaleComboBox = null;
                }

                if (DefaultMonitorComboBox != null)
                {
                    if (!DefaultMonitorComboBox.IsDisposed)
                        DefaultMonitorComboBox.Dispose();

                    DefaultMonitorComboBox = null;
                }

                if (RenderingPipelineComboBox != null)
                {
                    if (!RenderingPipelineComboBox.IsDisposed)
                        RenderingPipelineComboBox.Dispose();

                    RenderingPipelineComboBox = null;
                }

                if (LanguageComboBox != null)
                {
                    if (!LanguageComboBox.IsDisposed)
                        LanguageComboBox.Dispose();

                    LanguageComboBox = null;
                }

                #endregion

                #region Sound

                if (SoundTab != null)
                {
                    if (!SoundTab.IsDisposed)
                        SoundTab.Dispose();

                    SoundTab = null;
                }

                if (SoundSystemBar != null)
                {
                    if (!SoundSystemBar.IsDisposed)
                        SoundSystemBar.Dispose();

                    SoundSystemBar = null;
                }

                if (SoundMusicBar != null)
                {
                    if (!SoundMusicBar.IsDisposed)
                        SoundMusicBar.Dispose();

                    SoundMusicBar = null;
                }

                if (SoundPlayerBar != null)
                {
                    if (!SoundPlayerBar.IsDisposed)
                        SoundPlayerBar.Dispose();

                    SoundPlayerBar = null;
                }

                if (SoundMonsterBar != null)
                {
                    if (!SoundMonsterBar.IsDisposed)
                        SoundMonsterBar.Dispose();

                    SoundMonsterBar = null;
                }

                if (SoundMagicBar != null)
                {
                    if (!SoundMagicBar.IsDisposed)
                        SoundMagicBar.Dispose();

                    SoundMagicBar = null;
                }

                if (BackgroundSoundBox != null)
                {
                    if (!BackgroundSoundBox.IsDisposed)
                        BackgroundSoundBox.Dispose();

                    BackgroundSoundBox = null;
                }
                #endregion

                #region Game

                _Observable = false;
                ObserverableChanged = null;

                if (GameTab != null)
                {
                    if (!GameTab.IsDisposed)
                        GameTab.Dispose();

                    GameTab = null;
                }

                if (ItemNameCheckBox != null)
                {
                    if (!ItemNameCheckBox.IsDisposed)
                        ItemNameCheckBox.Dispose();

                    ItemNameCheckBox = null;
                }

                if (DenseLootCheckBox != null)
                {
                    if (!DenseLootCheckBox.IsDisposed)
                        DenseLootCheckBox.Dispose();

                    DenseLootCheckBox = null;
                }

                if (MonsterNameCheckBox != null)
                {
                    if (!MonsterNameCheckBox.IsDisposed)
                        MonsterNameCheckBox.Dispose();

                    MonsterNameCheckBox = null;
                }

                if (PlayerNameCheckBox != null)
                {
                    if (!PlayerNameCheckBox.IsDisposed)
                        PlayerNameCheckBox.Dispose();

                    PlayerNameCheckBox = null;
                }

                if (NPCNameCheckBox != null)
                {
                    if (!NPCNameCheckBox.IsDisposed)
                        NPCNameCheckBox.Dispose();

                    NPCNameCheckBox = null;
                }

                if (UserHealthCheckBox != null)
                {
                    if (!UserHealthCheckBox.IsDisposed)
                        UserHealthCheckBox.Dispose();

                    UserHealthCheckBox = null;
                }

                if (MonsterHealthCheckBox != null)
                {
                    if (!MonsterHealthCheckBox.IsDisposed)
                        MonsterHealthCheckBox.Dispose();

                    MonsterHealthCheckBox = null;
                }

                if (DamageNumbersCheckBox != null)
                {
                    if (!DamageNumbersCheckBox.IsDisposed)
                        DamageNumbersCheckBox.Dispose();

                    DamageNumbersCheckBox = null;
                }


                if (DrawParticlesCheckBox != null)
                {
                    if (!DrawParticlesCheckBox.IsDisposed)
                        DrawParticlesCheckBox.Dispose();

                    DrawParticlesCheckBox = null;
                }

                if (DrawEffectsCheckBox != null)
                {
                    if (!DrawEffectsCheckBox.IsDisposed)
                        DrawEffectsCheckBox.Dispose();

                    DrawEffectsCheckBox = null;
                }


                if (DisplayHelmetCheckBox != null)
                {
                    if (!DisplayHelmetCheckBox.IsDisposed)
                        DisplayHelmetCheckBox.Dispose();

                    DisplayHelmetCheckBox = null;
                }


                if (HideChatBarCheckBox != null)
                {
                    if (!HideChatBarCheckBox.IsDisposed)
                        HideChatBarCheckBox.Dispose();

                    HideChatBarCheckBox = null;
                }

                if (EscapeCloseAllCheckBox != null)
                {
                    if (!EscapeCloseAllCheckBox.IsDisposed)
                        EscapeCloseAllCheckBox.Dispose();

                    EscapeCloseAllCheckBox = null;
                }

                if (ShiftOpenChatCheckBox != null)
                {
                    if (!ShiftOpenChatCheckBox.IsDisposed)
                        ShiftOpenChatCheckBox.Dispose();

                    ShiftOpenChatCheckBox = null;
                }

                if (RightClickDeTargetCheckBox != null)
                {
                    if (!RightClickDeTargetCheckBox.IsDisposed)
                        RightClickDeTargetCheckBox.Dispose();

                    RightClickDeTargetCheckBox = null;
                }

                if (MonsterBoxVisibleCheckBox != null)
                {
                    if (!MonsterBoxVisibleCheckBox.IsDisposed)
                        MonsterBoxVisibleCheckBox.Dispose();

                    MonsterBoxVisibleCheckBox = null;
                }

                if (LogChatCheckBox != null)
                {
                    if (!LogChatCheckBox.IsDisposed)
                        LogChatCheckBox.Dispose();

                    LogChatCheckBox = null;
                }

                if (DrawParticlesCheckBox != null)
                {
                    if (!DrawParticlesCheckBox.IsDisposed)
                        DrawParticlesCheckBox.Dispose();

                    DrawParticlesCheckBox = null;
                }

                if (DrawWeatherCheckBox != null)
                {
                    if (!DrawWeatherCheckBox.IsDisposed)
                        DrawWeatherCheckBox.Dispose();

                    DrawWeatherCheckBox = null;
                }

                if (ColourGradingCheckBox != null)
                {
                    if (!ColourGradingCheckBox.IsDisposed)
                        ColourGradingCheckBox.Dispose();

                    ColourGradingCheckBox = null;
                }

                if (ShowTargetOutlineCheckBox != null)
                {
                    if (!ShowTargetOutlineCheckBox.IsDisposed)
                        ShowTargetOutlineCheckBox.Dispose();
                    ShowTargetOutlineCheckBox = null;
                }

                if (ObservableCheckBox != null)
                {
                    if (!ObservableCheckBox.IsDisposed)
                        ObservableCheckBox.Dispose();
                    ObservableCheckBox = null;
                }

                if (KeyBindButton != null)
                {
                    if (!KeyBindButton.IsDisposed)
                        KeyBindButton.Dispose();

                    KeyBindButton = null;
                }

                #endregion

                #region UI

                if (UIScaleComboBox != null)
                {
                    if (!UIScaleComboBox.IsDisposed)
                        UIScaleComboBox.Dispose();

                    UIScaleComboBox = null;
                }

                if (FontSizeBar != null)
                {
                    if (!FontSizeBar.IsDisposed)
                        FontSizeBar.Dispose();

                    FontSizeBar = null;
                }

                #endregion

                #region Network

                if (NetworkTab != null)
                {
                    if (!NetworkTab.IsDisposed)
                        NetworkTab.Dispose();

                    NetworkTab = null;
                }

                if (UseNetworkConfigCheckBox != null)
                {
                    if (!UseNetworkConfigCheckBox.IsDisposed)
                        UseNetworkConfigCheckBox.Dispose();

                    UseNetworkConfigCheckBox = null;
                }

                if (IPAddressTextBox != null)
                {
                    if (!IPAddressTextBox.IsDisposed)
                        IPAddressTextBox.Dispose();

                    IPAddressTextBox = null;
                }

                if (PortBox != null)
                {
                    if (!PortBox.IsDisposed)
                        PortBox.Dispose();

                    PortBox = null;
                }
                #endregion

                #region Colours

                if (UITab != null)
                {
                    if (!UITab.IsDisposed)
                        UITab.Dispose();

                    UITab = null;
                }

                if (ResetColoursButton != null)
                {
                    if (!ResetColoursButton.IsDisposed)
                        ResetColoursButton.Dispose();

                    ResetColoursButton = null;
                }

                if (LocalColourBox != null)
                {
                    if (!LocalColourBox.IsDisposed)
                        LocalColourBox.Dispose();

                    LocalColourBox = null;
                }

                if (GMWhisperInColourBox != null)
                {
                    if (!GMWhisperInColourBox.IsDisposed)
                        GMWhisperInColourBox.Dispose();

                    GMWhisperInColourBox = null;
                }

                if (WhisperInColourBox != null)
                {
                    if (!WhisperInColourBox.IsDisposed)
                        WhisperInColourBox.Dispose();

                    WhisperInColourBox = null;
                }

                if (WhisperOutColourBox != null)
                {
                    if (!WhisperOutColourBox.IsDisposed)
                        WhisperOutColourBox.Dispose();

                    WhisperOutColourBox = null;
                }

                if (GroupColourBox != null)
                {
                    if (!GroupColourBox.IsDisposed)
                        GroupColourBox.Dispose();

                    GroupColourBox = null;
                }

                if (GuildColourBox != null)
                {
                    if (!GuildColourBox.IsDisposed)
                        GuildColourBox.Dispose();

                    GuildColourBox = null;
                }

                if (ShoutColourBox != null)
                {
                    if (!ShoutColourBox.IsDisposed)
                        ShoutColourBox.Dispose();

                    ShoutColourBox = null;
                }

                if (GlobalColourBox != null)
                {
                    if (!GlobalColourBox.IsDisposed)
                        GlobalColourBox.Dispose();

                    GlobalColourBox = null;
                }

                if (ObserverColourBox != null)
                {
                    if (!ObserverColourBox.IsDisposed)
                        ObserverColourBox.Dispose();

                    ObserverColourBox = null;
                }

                if (HintColourBox != null)
                {
                    if (!HintColourBox.IsDisposed)
                        HintColourBox.Dispose();

                    HintColourBox = null;
                }

                if (SystemColourBox != null)
                {
                    if (!SystemColourBox.IsDisposed)
                        SystemColourBox.Dispose();

                    SystemColourBox = null;
                }

                if (GainsColourBox != null)
                {
                    if (!GainsColourBox.IsDisposed)
                        GainsColourBox.Dispose();

                    GainsColourBox = null;
                }

                if (AnnouncementColourBox != null)
                {
                    if (!AnnouncementColourBox.IsDisposed)
                        AnnouncementColourBox.Dispose();

                    AnnouncementColourBox = null;
                }

                
                #endregion

                #region Target Colours

                if (TargetMonsterLowLevelColourBox != null)
                {
                    if (!TargetMonsterLowLevelColourBox.IsDisposed)
                        TargetMonsterLowLevelColourBox.Dispose();

                    TargetMonsterLowLevelColourBox = null;
                }

                if (TargetMonsterSameLevelColourBox != null)
                {
                    if (!TargetMonsterSameLevelColourBox.IsDisposed)
                        TargetMonsterSameLevelColourBox.Dispose();

                    TargetMonsterSameLevelColourBox = null;
                }

                if (TargetMonsterHighLevelColourBox != null)
                {
                    if (!TargetMonsterHighLevelColourBox.IsDisposed)
                        TargetMonsterHighLevelColourBox.Dispose();

                    TargetMonsterHighLevelColourBox = null;
                }

                if (TargetNPCColourBox != null)
                {
                    if (!TargetNPCColourBox.IsDisposed)
                        TargetNPCColourBox.Dispose();

                    TargetNPCColourBox = null;
                }

                if (TargetPlayerFriendlyColourBox != null)
                {
                    if (!TargetPlayerFriendlyColourBox.IsDisposed)
                        TargetPlayerFriendlyColourBox.Dispose();
                    TargetPlayerFriendlyColourBox = null;
                }

                if (TargetPlayerEnemyColourBox != null)
                {
                    if (!TargetPlayerEnemyColourBox.IsDisposed)
                        TargetPlayerEnemyColourBox.Dispose();
                    TargetPlayerEnemyColourBox = null;
                }

                if (ResetTargetColoursButton != null)
                {
                    if (!ResetTargetColoursButton.IsDisposed)
                        ResetTargetColoursButton.Dispose();

                    ResetTargetColoursButton = null;
                }

                #endregion
            }
        }

        #endregion
    }

    public sealed class DXConfigTab : DXTab
    {
        public int ScrollOffsetY;

        public List<DXConfigSection> Sections = [];

        public DXConfigTab()
        {
            PassThrough = false;
        }

        public void AddSection(DXConfigSection newSection)
        {
            Sections.Add(newSection);

            int y = 0;

            foreach (var section in Sections)
            {
                section.Location = new Point(0, y);

                y += section.Size.Height;
            }
        }

        public override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);

            var changed = e.Delta / SystemInformation.MouseWheelScrollDelta * 10;

            var tempValue = ScrollOffsetY + changed;

            var totalHeight = Sections.Sum(x => x.Size.Height) + 10;

            var currentBottom = -tempValue + totalHeight;

            if (currentBottom <= Size.Height || tempValue < 0)
            {
                return;
            }

            ScrollOffsetY = tempValue;

            int y = -ScrollOffsetY;

            foreach (DXControl control in Controls)
            {
                if (control is not DXConfigSection) continue;

                control.Location = new Point(0, y);
                y += control.Size.Height;
            }
        }

        protected override void DrawChildControls()
        {
            foreach (DXConfigSection section in Sections)
                DrawConfigChild(section);

            foreach (DXControl control in Controls)
            {
                if (control is DXConfigSection) continue;

                DrawConfigChild(control);
            }
        }

        private static void DrawConfigChild(DXControl control)
        {
            if (control == null || !control.IsVisible || control.DisplayArea.Width <= 0 || control.DisplayArea.Height <= 0)
                return;

            control.Draw();
        }

        #region IDisposable

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                foreach (var section in Sections)
                {
                    if (section != null)
                    {
                        if (!section.IsDisposed)
                            section.Dispose();
                    }
                }
                Sections.Clear();
            }
        }

        #endregion
    }

    public sealed class DXConfigSection : DXControl
    {
        public DXLabel TitleLabel;
        public int Columns;

        public DXImageControl HeaderImage, FooterImage;
        public List<DXImageControl> BodyImages = new();
        private int _activeBodyImageCount;

        public List<ConfigControl> ConfigControls = new();

        public class ConfigControl
        {
            public DXLabel Label { get; set; }
            public DXControl Control { get; set; }
        }

        public DXConfigSection(string title)
        {
            Size = new Size(348, 30);
            PassThrough = true;
            ApplyRenderingMode();

            HeaderImage = new DXImageControl
            {
                Index = 4750,
                LibraryFile = LibraryFile.GameInter,
                Parent = this,
                IsControl = false,
                PassThrough = true,
                Location = new Point(0, 0)
            };

            for (int i = 0; i < 2; i++)
            {
                BodyImages.Add(new DXImageControl
                {
                    Index = 4751,
                    LibraryFile = LibraryFile.GameInter,
                    Parent = this,
                    IsControl = false,
                    PassThrough = true
                });
            }

            FooterImage = new DXImageControl
            {
                Index = 4752,
                LibraryFile = LibraryFile.GameInter,
                Parent = this,
                IsControl = false,
                PassThrough = true,
                Location = new Point(0, HeaderImage.Size.Height)
            };

            TitleLabel = new DXLabel
            {
                Text = title,
                Parent = this,
                Size = new Size(Size.Width, 20),
                PassThrough = true,
                AutoSize = false,
                Font = new Font(Config.FontName, CEnvir.FontSize(9F), FontStyle.Bold),
                DrawFormat = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter,
            };

            ApplyRenderingMode();
        }

        public void AddControl(string label, DXControl control)
        {
            control.Parent = this;

            if (control is DXCheckBox cb)
            {
                cb.Label.ForeColour = Color.FromArgb(169, 124, 67);
                cb.Label.Outline = true;
                cb.Label.AlignRight = true;
                cb.LabelBoxPadding = 2;
            }

            ConfigControls.Add(new ConfigControl
            {
                Label = new DXLabel
                {
                    Text = label,
                    ForeColour = Color.FromArgb(169, 124, 67),
                    Outline = true,
                    AlignRight = true,
                    Parent = this,
                },
                Control = control
            });

            ApplyRenderingMode();
            UpdateControlLocations();
        }

        public void UpdateControlLocations()
        {
            const int sectionWidth = 348;
            const int headerHeight = 25;
            const int controlHeight = 20;
            const int footerHeight = 5;

            LayoutImages();

            int y = headerHeight;

            if (Columns == 1)
            {
                LayoutSingleColumnControls(ref y, controlHeight);
            }
            else if (Columns == 2)
            {
                LayoutTwoColumnControls(ref y, controlHeight);
            }

            Size = new Size(sectionWidth, y + footerHeight);
        }

        private void LayoutImages()
        {
            var imageY = HeaderImage.Size.Height;

            int rowCount = (int)Math.Ceiling(ConfigControls.Count / (double)Columns);
            int bodyCount = rowCount * 5;
            _activeBodyImageCount = bodyCount;

            HeaderImage.Location = new Point(0, 0);

            for (int i = 0; i < bodyCount; i++)
            {
                if (BodyImages.Count < bodyCount)
                {
                    DXImageControl img;
                    BodyImages.Add(img = new DXImageControl
                    {
                        Index = 4751,
                        LibraryFile = LibraryFile.GameInter,
                        Parent = this,
                        IsControl = false,
                        PassThrough = true,
                    });

                    var firstIndex = Controls.IndexOf(BodyImages[0]);

                    Controls.Remove(img);
                    Controls.Insert(firstIndex, img);
                }

                BodyImages[i].Location = new Point(0, imageY);

                imageY += BodyImages[i].Size.Height;
            }

            FooterImage.Location = new Point(0, imageY);
            ApplyRenderingMode();
        }

        protected override void OnBeforeDraw()
        {
            ApplyRenderingMode();
            base.OnBeforeDraw();
        }

        private void ApplyRenderingMode()
        {
            bool useCachedTexture = RenderingPipelineManager.SupportsCachedRenderTargets && (CEnvir.Target?.TextRasterScale ?? 1F) == 1F;

            DrawTexture = useCachedTexture;

            if (HeaderImage != null) HeaderImage.Visible = !useCachedTexture;
            if (FooterImage != null) FooterImage.Visible = !useCachedTexture;
            if (TitleLabel != null) TitleLabel.Visible = !useCachedTexture;

            for (int i = 0; i < BodyImages.Count; i++)
                BodyImages[i].Visible = !useCachedTexture && i < _activeBodyImageCount;

            foreach (ConfigControl control in ConfigControls)
                control.Label.Visible = !useCachedTexture;
        }

        protected override void OnClearTexture()
        {
            if (!DrawTexture) return;

            base.OnClearTexture();

            DrawSectionBackgroundImage(HeaderImage);

            foreach (DXImageControl image in BodyImages)
                DrawSectionBackgroundImage(image);

            DrawSectionBackgroundImage(FooterImage);

            DrawSectionLabel(TitleLabel);

            foreach (ConfigControl control in ConfigControls)
                DrawSectionLabel(control.Label);
        }

        private static void DrawSectionBackgroundImage(DXImageControl image)
        {
            if (image?.Library == null || image.Index < 0) return;

            if (!image.Library.TryGetTexture(image.Index, ImageType.Image, out MirImage mirImage, out RenderTexture texture, out Rectangle? sourceRectangle))
                return;

            Rectangle source = sourceRectangle ?? new Rectangle(0, 0, mirImage.Width, mirImage.Height);
            if (source.Width <= 0 || source.Height <= 0) return;

            RectangleF destination = new RectangleF(image.Location.X, image.Location.Y, source.Width, source.Height);
            RenderingPipelineManager.DrawTexture(texture, source, destination, Color.White);
        }

        private static void DrawSectionLabel(DXLabel label)
        {
            if (label == null || label.Size.Width <= 0 || label.Size.Height <= 0) return;

            label.DrawTextureTo(new RectangleF(label.Location.X, label.Location.Y, label.Size.Width, label.Size.Height));
        }

        private void LayoutSingleColumnControls(ref int y, int controlHeight)
        {
            foreach (var control in ConfigControls)
            {
                GetSingleColumnAlignment(control.Control, out int labelAlignX, out int controlAlignX);

                control.Label.Location = new Point(Size.Width - labelAlignX - control.Label.Size.Width, y);

                control.Control.Location = new Point(Size.Width - controlAlignX - control.Control.Size.Width, y);

                y += controlHeight;
            }
        }

        private void LayoutTwoColumnControls(ref int y, int controlHeight)
        {
            int labelAlignX = 175;
            int controlAlignX = 25;

            int rowItems = 0;
            const int colOffset = 175;

            foreach (var control in ConfigControls)
            {
                if (control.Control is DXColourControlPair || control.Control is DXColourControl)
                {
                    labelAlignX = 70;
                }

                bool isLeftColumn = rowItems == 0;
                int columnOffset = isLeftColumn ? colOffset : 0;

                control.Label.Location = new Point(Size.Width - labelAlignX - columnOffset - control.Label.Size.Width, y);

                control.Control.Location = new Point(Size.Width - controlAlignX - columnOffset - control.Control.Size.Width, y);

                rowItems++;

                if (rowItems == 2)
                {
                    y += controlHeight;
                    rowItems = 0;
                }
            }

            // Handle last partial row
            if (rowItems > 0)
            {
                y += controlHeight;
            }
        }

        private void GetSingleColumnAlignment(DXControl control, out int labelAlignX, out int controlAlignX)
        {
            // Default alignment
            labelAlignX = 230;
            controlAlignX = 100;

            if (control is DXSoundBar)
            {
                labelAlignX = 250;
                controlAlignX = 70;
            }
            else if (control is DXValueBar)
            {
                controlAlignX = 10;
            }
            else if (control is DXCheckBox)
            {
                labelAlignX = 280;
                controlAlignX = 100;
            }
            else if (control is DXButton)
            {
                labelAlignX = 0;
                controlAlignX = (Size.Width - control.Size.Width) / 2;
            }
        }

        protected override void DrawChildControls()
        {
            if (!DrawTexture)
            {
                base.DrawChildControls();
                return;
            }

            foreach (ConfigControl control in ConfigControls)
                DrawConfigChild(control.Control);

            foreach (DXControl control in Controls)
            {
                if (control == HeaderImage || control == FooterImage || control == TitleLabel) continue;
                if (control is DXImageControl image && BodyImages.Contains(image)) continue;
                if (ConfigControls.Any(x => x.Label == control || x.Control == control)) continue;

                DrawConfigChild(control);
            }
        }

        private static void DrawConfigChild(DXControl control)
        {
            if (control == null || !control.IsVisible || control.DisplayArea.Width <= 0 || control.DisplayArea.Height <= 0)
                return;

            control.Draw();
        }

        #region IDisposable

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                if (TitleLabel != null)
                {
                    if (!TitleLabel.IsDisposed)
                        TitleLabel.Dispose();

                    TitleLabel = null;
                }

                if (HeaderImage != null)
                {
                    if (!HeaderImage.IsDisposed)
                        HeaderImage.Dispose();

                    HeaderImage = null;
                }

                foreach (var bodyImage in BodyImages)
                {
                    if (bodyImage != null)
                    {
                        if (!bodyImage.IsDisposed)
                            bodyImage.Dispose();
                    }
                }
                BodyImages.Clear();

                if (FooterImage != null)
                {
                    if (!FooterImage.IsDisposed)
                        FooterImage.Dispose();

                    FooterImage = null;
                }

                foreach (var control in ConfigControls)
                {
                    if (control.Label != null)
                    {
                        if (!control.Label.IsDisposed)
                            control.Label.Dispose();

                        control.Label = null;
                    }

                    if (control.Control != null)
                    {
                        if (!control.Control.IsDisposed)
                            control.Control.Dispose();

                        control.Control = null;
                    }
                }

                ConfigControls.Clear();
            }
        }

        #endregion
    }
}
