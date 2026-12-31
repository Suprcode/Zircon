using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using Library;
using Library.SystemModels;
using MirDB;
using PluginCore;
using Server.DBModels;
using Server.Envir;
using Server.Views;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;

namespace Server
{
    public partial class SMain : DevExpress.XtraBars.Ribbon.RibbonForm
    {
        public List<Control> Windows = new List<Control>();
        public static Session Session;
        private static readonly string CacheFilePath = Path.Combine(Application.StartupPath, "Server.cache.json");
        private static HashSet<Type> UserDatabaseReferenceTypes;

        public SMain()
        {
            InitializeComponent();
        }

        private void SetupPlugin()
        {
            PluginLoader.Instance.Log += PluginLoader_Log;
            PluginLoader.Instance.View += PluginLoader_ShowView;
            PluginLoader.Instance.MapViewer += PluginLoader_MapViewer;

            PluginLoader.LoadPlugins(this.ribbonPage3, SMain.Session);
        }

        private void PluginLoader_Log(object sender, PluginCore.LogEventArgs e)
        {
            SEnvir.Log(e.Message);
        }

        private void PluginLoader_ShowView(object sender, ShowViewEventArgs e)
        {
            ShowView(e.View);
        }

        private void PluginLoader_MapViewer(object sender, ShowMapViewerEventArgs e)
        {
            if (string.IsNullOrEmpty(e.MapPath)) return;

            if (MapViewer.CurrentViewer == null)
            {
                MapViewer.CurrentViewer = new MapViewer();
                MapViewer.CurrentViewer.Show();
            }

            MapViewer.CurrentViewer.BringToFront();

            if (!System.IO.File.Exists(e.MapPath))
            {
                XtraMessageBox.Show("Map file does not exist.");
                return;
            }

            MapViewer.CurrentViewer.MapPath = e.MapPath;
        }

        private void SMain_Load(object sender, EventArgs e)
        {
            try
            {
                if (!string.IsNullOrEmpty(Config.EncryptionKey))
                    SEnvir.CryptoKey = Convert.FromBase64String(Config.EncryptionKey);
            }
            catch (Exception)
            {
                throw new ApplicationException($"Invalid format encryption key, expected a base64 with 32 bytes");
            }

            if (Config.EncryptionEnabled && SEnvir.CryptoKey == null)
                throw new ApplicationException($"Encryption is enabled but not specified key [System] => DatabaseKey");

            if (Config.EncryptionEnabled)
                Encryption.SetKey(SEnvir.CryptoKey);

            LoadUserCache();

            ShowView(typeof(SystemLogView));

            Session = OpenEditor(ServerDatabase.Current);
            UpdateDatabaseButton();

            SetupPlugin();

            UpdateInterface();

            Application.Idle += Application_Idle;
        }

        private void Application_Idle(object sender, EventArgs e)
        {
            try
            {
                //temp - move this in to a timer??
                MapViewer.CurrentViewer?.Process();

                while (AppStillIdle)
                {
                    Thread.Sleep(1);
                }
            }
            catch (Exception ex)
            {
                SEnvir.Log(ex.ToString());
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveUserCache();

            base.OnFormClosing(e);

            Session.BackUpDelay = 0;
            Session?.Save(true);

            if (SEnvir.EnvirThread == null) return;

            SEnvir.Started = false;

            while (SEnvir.EnvirThread != null) Thread.Sleep(1);
        }

        private void ShowView(Type type)
        {
            foreach (Control item in Windows)
                if (item.GetType() == type)
                {
                    tabbedView1.ActivateDocument(item);
                    return;
                }

            Form view = (Form)Activator.CreateInstance(type);
            try
            {
                if (view is IUserDatabaseView userView)
                    userView.BindUsers(GetUserSession());

                view.MdiParent = this;
                view.Disposed += View_Disposed;
                view.Tag = type.Name;
                Windows.Add(view);
                view.Show();
            }
            catch (Exception ex)
            {
                view.Dispose();
                if (view is not IUserDatabaseView) throw;
                ReportUserDatabaseError(ex);
            }
        }

        private void View_Disposed(object sender, EventArgs e)
        {
            Windows.Remove((Control)sender);
            if (sender is IUserDatabaseView && !Windows.OfType<IUserDatabaseView>().Any())
                userSession = null;
        }

        private void InterfaceTimer_Tick(object sender, EventArgs e)
        {
            UpdateInterface();
            RefreshUserViews();

            if (!SEnvir.Started && SEnvir.EnvirThread == null)
                InterfaceTimer.Enabled = false;
        }

        private void UpdateInterface()
        {
            StartServerButton.Enabled = DatabaseButton.Enabled = CanSwitchDatabase;
            ResetTestingButton.Enabled = Config.UseTestingDatabase && CanSwitchDatabase;
            StopServerButton.Enabled = SEnvir.Started;

            ConnectionLabel.Caption = string.Format(@"Connections: {0:#,##0}", SEnvir.Connections.Count);
            ObjectLabel.Caption = string.Format(@"Objects: {0} of {1:#,##0}", SEnvir.ActiveObjects.Count, SEnvir.Objects.Count);
            ProcessLabel.Caption = string.Format(@"Process Count: {0:#,##0}", SEnvir.ProcessObjectCount);
            LoopLabel.Caption = string.Format(@"Loop Count: {0:#,##0}", SEnvir.LoopCount);
            EMailsSentLabel.Caption = string.Format(@"E-Mails Sent: {0:#,##0}", EmailService.EMailsSent);

            ConDelay.Caption = string.Format(@"Con Delay: {0:#,##0}ms", SEnvir.ConDelay);
            SaveDelay.Caption = string.Format(@"Save Delay: {0:#,##0}ms", SEnvir.SaveDelay);

            const decimal KB = 1024;
            const decimal MB = KB * 1024;
            const decimal GB = MB * 1024;

            if (SEnvir.TotalBytesReceived > GB)
                TotalDownloadLabel.Caption = string.Format(@"Downloaded: {0:#,##0.0}GB", SEnvir.TotalBytesReceived / GB);
            else if (SEnvir.TotalBytesReceived > MB)
                TotalDownloadLabel.Caption = string.Format(@"Downloaded: {0:#,##0.0}MB", SEnvir.TotalBytesReceived / MB);
            else if (SEnvir.TotalBytesReceived > KB)
                TotalDownloadLabel.Caption = string.Format(@"Downloaded: {0:#,##0}KB", SEnvir.TotalBytesReceived / KB);
            else
                TotalDownloadLabel.Caption = string.Format(@"Downloaded: {0:#,##0}B", SEnvir.TotalBytesReceived);

            if (SEnvir.TotalBytesSent > GB)
                TotalUploadLabel.Caption = string.Format(@"Uploaded: {0:#,##0.0}GB", SEnvir.TotalBytesSent / GB);
            else if (SEnvir.TotalBytesSent > MB)
                TotalUploadLabel.Caption = string.Format(@"Uploaded: {0:#,##0.0}MB", SEnvir.TotalBytesSent / MB);
            else if (SEnvir.TotalBytesSent > KB)
                TotalUploadLabel.Caption = string.Format(@"Uploaded: {0:#,##0}KB", SEnvir.TotalBytesSent / KB);
            else
                TotalUploadLabel.Caption = string.Format(@"Uploaded: {0:#,##0}B", SEnvir.TotalBytesSent);


            if (SEnvir.DownloadSpeed > GB)
                DownloadSpeedLabel.Caption = string.Format(@"D/L Speed: {0:#,##0.0}GBps", SEnvir.DownloadSpeed / GB);
            else if (SEnvir.DownloadSpeed > MB)
                DownloadSpeedLabel.Caption = string.Format(@"D/L Speed: {0:#,##0.0}MBps", SEnvir.DownloadSpeed / MB);
            else if (SEnvir.DownloadSpeed > KB)
                DownloadSpeedLabel.Caption = string.Format(@"D/L Speed: {0:#,##0}KBps", SEnvir.DownloadSpeed / KB);
            else
                DownloadSpeedLabel.Caption = string.Format(@"D/L Speed: {0:#,##0}Bps", SEnvir.DownloadSpeed);

            if (SEnvir.UploadSpeed > GB)
                UploadSpeedLabel.Caption = string.Format(@"U/L Speed: {0:#,##0.0}GBps", SEnvir.UploadSpeed / GB);
            else if (SEnvir.UploadSpeed > MB)
                UploadSpeedLabel.Caption = string.Format(@"U/L Speed: {0:#,##0.0}MBps", SEnvir.UploadSpeed / MB);
            else if (SEnvir.UploadSpeed > KB)
                UploadSpeedLabel.Caption = string.Format(@"U/L Speed: {0:#,##0}KBps", SEnvir.UploadSpeed / KB);
            else
                UploadSpeedLabel.Caption = string.Format(@"U/L Speed: {0:#,##0}Bps", SEnvir.UploadSpeed);
        }

        private void StartServerButton_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            if (!CanSwitchDatabase) return;

            try
            {
                InterfaceTimer.Enabled = true;
                SEnvir.StartServer();
                UpdateInterface();
            }
            catch (Exception ex)
            {
                SEnvir.Log($"Exception: " + ex.ToString(), true);
            }
        }

        private void StopServerButton_ItemClick(object sender, DevExpress.XtraBars.ItemClickEventArgs e)
        {
            SEnvir.Started = false;
            UpdateInterface();
        }

        private void LogNavButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(SystemLogView));
        }

        private void ChatLogNavButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(ChatLogView));
        }

        private void ConfigButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(ConfigView));
        }

        private void MapInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(MapInfoView));
        }
        private void InstanceInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(InstanceInfoView));
        }
        private void DungeonInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(DungeonInfoView));
        }
        private void MonsterInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(MonsterInfoView));
        }

        public static void SetUpView(GridView view)
        {
            view.BestFitColumns();
            view.KeyPress += PasteData_KeyPress;
            view.KeyDown += DeleteRows_KeyDown;
            view.OptionsSelection.MultiSelect = true;
            view.OptionsSelection.MultiSelectMode = GridMultiSelectMode.CellSelect;
        }

        public static void InsertRowAfterFocusedObject<T>(GridView view) where T : DBObject, new()
        {
            var collection = Session.GetCollection<T>();
            string title = $"Insert {typeof(T)}";

            if (view.GetFocusedRow() is not T focusedObject)
            {
                XtraMessageBox.Show($"Please select a {typeof(T)} to insert after.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string description = focusedObject.ToString();

            if (string.IsNullOrWhiteSpace(description))
                description = focusedObject.Index.ToString();

            DialogResult result = XtraMessageBox.Show($"Do you want to insert row after {description}?", title, MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (result != DialogResult.Yes) return;

            bool shiftsExistingRows = collection.Binding.Any(x => x.Index > focusedObject.Index);

            T newObject = Session.InsertObjectAfter<T>(focusedObject.Index);

            if (shiftsExistingRows)
                ShiftUserDatabaseReferencesAfterInsert<T>(focusedObject.Index);

            view.RefreshData();

            int bindingIndex = collection.Binding.IndexOf(newObject);
            int rowHandle = view.GetRowHandle(bindingIndex);

            view.FocusedRowHandle = rowHandle;
            view.SelectRow(rowHandle);
        }

        private static void ShiftUserDatabaseReferencesAfterInsert<T>(int insertAfterIndex) where T : DBObject, new()
        {
            if (typeof(T).GetCustomAttribute<UserObjectAttribute>() != null) return;
            if (!UserDatabaseReferencesType(typeof(T))) return;

            Session userSession = ServerDatabase.Current.Open(SessionMode.Users);

            DBCollection<T> userCollection = userSession.GetCollection<T>();

            // The users database only contains system objects that are referenced by
            // user records. If it has no references above the insertion point, there
            // is nothing to renumber and its collection index may legitimately be
            // lower than the system database's index.
            if (!userCollection.Binding.Any(x => x.Index > insertAfterIndex)) return;

            userSession.InsertObjectAfter<T>(insertAfterIndex);
            userSession.Save(true);
        }

        private static bool UserDatabaseReferencesType(Type type)
        {
            if (UserDatabaseReferenceTypes == null)
                UserDatabaseReferenceTypes = GetUserDatabaseReferenceTypes();

            return UserDatabaseReferenceTypes.Contains(type);
        }

        private static HashSet<Type> GetUserDatabaseReferenceTypes()
        {
            HashSet<Type> referenceTypes = [];

            Assembly[] assemblies =
            [
                Assembly.GetAssembly(typeof(ItemInfo)),
                Assembly.GetAssembly(typeof(AccountInfo))
            ];

            IEnumerable<Type> userTypes = assemblies
                .Where(x => x != null)
                .SelectMany(x => x.GetTypes())
                .Where(x => x.IsSubclassOf(typeof(DBObject)) && x.GetCustomAttribute<UserObjectAttribute>() != null);

            foreach (Type userType in userTypes)
            {
                PropertyInfo[] properties = userType.GetProperties(BindingFlags.FlattenHierarchy | BindingFlags.Public | BindingFlags.Instance | BindingFlags.GetProperty | BindingFlags.SetProperty);

                foreach (PropertyInfo property in properties)
                {
                    if (property.GetCustomAttribute<IgnorePropertyAttribute>() != null) continue;
                    if (!property.PropertyType.IsSubclassOf(typeof(DBObject))) continue;
                    if (property.PropertyType.GetCustomAttribute<UserObjectAttribute>() != null) continue;

                    referenceTypes.Add(property.PropertyType);
                }
            }

            return referenceTypes;
        }

        private static void DeleteRows_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Delete || !((GridView)sender).OptionsBehavior.Editable) return;

            if (XtraMessageBox.Show("Delete rows?", "Confirmation", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;

            GridView view = (GridView)sender;
            //view.DeleteSelectedRows();

            int[] rows = view.GetSelectedRows();

            List<DBObject> objects = new List<DBObject>();

            foreach (int index in rows)
                objects.Add((DBObject)view.GetRow(index));

            foreach (DBObject ob in objects)
                ob?.Delete();
        }
        private static void PasteData_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == 0x16 && ((GridView)sender).OptionsBehavior.Editable)
            {
                e.Handled = true;

                GridView view = (GridView)sender;
                string data = Clipboard.GetText();
                string[] copied = data.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);

                var rows = view.GetSelectedRows();

                if (rows.Length == 0)
                {
                    //Pasting Column
                    for (int i = 1; i < copied.Length; i++) //Avoid Header
                    {
                        view.AddNewRow();
                        string[] row = copied[i].Split('\t');


                        for (int c = 0; c < row.Length; c++)
                        {
                            if (c >= view.Columns.Count) break;

                            GridColumn column = view.GetVisibleColumn(view.FocusedColumn.VisibleIndex + c);

                            if (column.ColumnType.IsSubclassOf(typeof(DBObject)))
                            {
                                RepositoryItemLookUpEdit tmep = column.ColumnEdit as
                                    RepositoryItemLookUpEdit;

                                if (tmep == null) return;

                                view.SetRowCellValue(view.FocusedRowHandle, column, Session.GetObject(column.ColumnType, tmep.DisplayMember, row[c]));

                            }
                            else if (column.ColumnType == typeof(bool))
                                view.SetRowCellValue(view.FocusedRowHandle, column, row[c] == "Checked");
                            else if (column.ColumnType == typeof(decimal) && row[c].EndsWith("%"))
                                view.SetRowCellValue(view.FocusedRowHandle, column, decimal.Parse(row[c].TrimEnd('%', ' ')) / 100M);
                            else
                                view.SetRowCellValue(view.FocusedRowHandle, column, row[c]);
                        }
                    }
                    return;
                }

                for (int i = 0; i < rows.Length; i++)
                {
                    //Could paste multiple cells;
                    if (i + 1 >= copied.Length) break;
                    string[] row = copied[i + 1].Split('\t');

                    var cells = view.GetSelectedCells(rows[i]);

                    if (cells.Length != row.Length)
                    {
                        XtraMessageBox.Show("Column Count does not Copied Column Count");
                        return;
                    }

                    for (int c = 0; c < cells.Length; c++)
                    {
                        GridColumn column = view.Columns[cells[c].FieldName];

                        if (column.ColumnType.IsSubclassOf(typeof(DBObject)))
                        {
                            RepositoryItemLookUpEdit tmep = column.ColumnEdit as RepositoryItemLookUpEdit;

                            if (tmep == null) return;

                            view.SetRowCellValue(rows[i], column, Session.GetObject(column.ColumnType, tmep.DisplayMember, row[c]));

                        }
                        else if (column.ColumnType == typeof(bool))
                            view.SetRowCellValue(rows[i], column, row[c] == "Checked");
                        else if (column.ColumnType == typeof(decimal) && row[c].EndsWith("%"))
                            view.SetRowCellValue(rows[i], column, decimal.Parse(row[c].TrimEnd('%', ' ')) / 100M);
                        else
                            view.SetRowCellValue(rows[i], column, row[c]);
                    }
                }

            }
        }

        private void ItemInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(ItemInfoView));
        }

        private void NPCInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(NPCInfoView));
        }

        private void NPCPageButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(NPCPageView));
        }

        private void MagicInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(MagicInfoView));
        }

        private void CurrencyInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(CurrencyInfoView));
        }

        private void HelpInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(HelpInfoView));
        }

        private void CharacterInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(CharacterView));
        }

        private void AccountInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(AccountView));
        }

        private void MovementInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(MovementInfoView));
        }


        private void ItemInfoStatButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(ItemInfoStatView));
        }

        private void SetInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(SetInfoView));

        }

        private void StoreInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(StoreInfoView));
        }

        private void BaseStatButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(BaseStatView));
        }

        #region Idle Check
        private static bool AppStillIdle
        {
            get
            {
                PeekMsg msg;
                return !PeekMessage(out msg, IntPtr.Zero, 0, 0, 0);
            }
        }


        [SuppressUnmanagedCodeSecurity]
        [DllImport("User32.dll", CharSet = CharSet.Auto)]
        private static extern bool PeekMessage(out PeekMsg msg, IntPtr hWnd, uint messageFilterMin,
                                               uint messageFilterMax, uint flags);

        [StructLayout(LayoutKind.Sequential)]
        private struct PeekMsg
        {
            private readonly IntPtr hWnd;
            private readonly Message msg;
            private readonly IntPtr wParam;
            private readonly IntPtr lParam;
            private readonly uint time;
            private readonly Point p;
        }
        #endregion

        private void SafeZoneInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(SafeZoneInfoView));
        }

        private void RespawnInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(RespawnInfoView));
        }

        private void MapRegionButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(MapRegionView));
        }

        private void DropInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(DropInfoView));
        }

        private void UserDropButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(UserDropView));
        }

        private void QuestInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(QuestInfoView));
        }

        private void MilestoneInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(MilestoneInfoView));
        }

        private void CompanionInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(CompanionInfoView));
        }

        private void EventInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(EventInfoView));
        }

        private void MonsterInfoStatButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(MonsterInfoStatView));
        }

        private void CastleInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(CastleInfoView));
        }

        private void PaymentButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(GameGoldPaymentView));
        }

        private void StoreSalesButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(GameStoreSaleView));
        }

        private void DiagnosticButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(DiagnosticView));
        }

        private void OrphanDiagnosticsButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(OrphanDiagnosticView));
        }

        private void navBarItem3_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(UserConquestStatsView));
        }

        private void navBarItem4_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(UserMailView));
        }

        private void WeaponCraftInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(WeaponCraftStatInfoView));
        }

        private void CraftingInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(CraftingInfoView));
        }

        private void FishingInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(FishingInfoView));
        }

        private void DisciplineInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(DisciplineInfoView));
        }

        private void navBarItem5_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(NPCListView));
        }

        private void FameInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(FameInfoView));
        }

        private void BundleInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(BundleInfoView));
        }

        private void LootBoxInfoButton_LinkClicked(object sender, DevExpress.XtraNavBar.NavBarLinkEventArgs e)
        {
            ShowView(typeof(LootBoxInfoView));
        }

        private void LoadUserCache()
        {
            try
            {
                if (!File.Exists(CacheFilePath)) return;

                var cache = JsonSerializer.Deserialize<ServerUserCache>(File.ReadAllText(CacheFilePath));

                if (cache == null) return;

                if (!string.IsNullOrEmpty(cache.SkinName))
                {
                    UserLookAndFeel.Default.SetSkinStyle(cache.SkinName);
                    DLookAndFeel.LookAndFeel.SkinName = cache.SkinName;
                }

                WindowState = cache.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;

                if (cache.ExpandedGroups != null)
                {
                    foreach (DevExpress.XtraNavBar.NavBarGroup group in navBarControl1.Groups)
                        group.Expanded = cache.ExpandedGroups.Contains(group.Name);
                }
            }
            catch (Exception ex)
            {
                SEnvir.Log($"Failed to load UI cache: {ex}");
            }
        }

        private void SaveUserCache()
        {
            try
            {
                var cache = new ServerUserCache
                {
                    SkinName = string.IsNullOrEmpty(UserLookAndFeel.Default.SkinName) ? DLookAndFeel.LookAndFeel.SkinName : UserLookAndFeel.Default.SkinName,
                    ExpandedGroups = navBarControl1.Groups.Cast<DevExpress.XtraNavBar.NavBarGroup>().Where(x => x.Expanded).Select(x => x.Name).ToList(),
                    Maximized = WindowState == FormWindowState.Maximized
                };

                File.WriteAllText(CacheFilePath, JsonSerializer.Serialize(cache, new JsonSerializerOptions
                {
                    WriteIndented = true
                }));
            }
            catch (Exception ex)
            {
                SEnvir.Log($"Failed to save UI cache: {ex}");
            }
        }

        private class ServerUserCache
        {
            public string SkinName { get; set; }
            public List<string> ExpandedGroups { get; set; } = new List<string>();
            public bool Maximized { get; set; }
        }
    }
}
