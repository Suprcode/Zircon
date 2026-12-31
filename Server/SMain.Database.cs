using DevExpress.XtraBars;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Library;
using MirDB;
using PluginCore;
using Server.Envir;
using Server.Views;
using System;
using System.Linq;
using System.Windows.Forms;

namespace Server
{
    public partial class SMain
    {
        private Session userSession;
        private bool switchingDatabase;
        private bool CanSwitchDatabase => !switchingDatabase && ServerDatabase.CanChange;

        private static Session OpenEditor(ServerDatabase database)
        {
            Session editor = database.Open(SessionMode.System);
            CurrencyInfoView.AddDefaultCurrencies(editor);
            return editor;
        }

        private void UpdateDatabaseButton()
        {
            var current = ServerDatabase.Current;
            DatabaseButton.Down = Config.UseTestingDatabase;
            ResetTestingButton.Visibility = Config.UseTestingDatabase ? BarItemVisibility.Always : BarItemVisibility.Never;
            DatabaseButton.Caption = $"{current.Name} Database";
            DatabaseButton.ImageOptions.Image = Config.UseTestingDatabase ? Properties.Resources.managedatasource_16x16 : Properties.Resources.database_16x16;
            DatabaseButton.ImageOptions.LargeImage = Config.UseTestingDatabase ? Properties.Resources.managedatasource_32x32 : Properties.Resources.database_32x32;
            DatabaseButton.Hint = Config.UseTestingDatabase
                ? "Switch to Primary while the server is stopped."
                : "Switch to Testing while the server is stopped.";
            Text = $"Zircon Server — {current.Name} Database";
        }

        private void DatabaseButton_ItemClick(object sender, ItemClickEventArgs e)
        {
            RunDatabaseChange("Database switch", () =>
                SwitchDatabase(Config.UseTestingDatabase ? ServerDatabase.Primary : ServerDatabase.Testing));
        }

        private void ResetTestingButton_ItemClick(object sender, ItemClickEventArgs e)
        {
            if (!Config.UseTestingDatabase || !CanSwitchDatabase) return;

            const string message = "Replace Testing’s System.db and Users.db with copies from Primary, including accounts and characters?\n\n" +
                "The current Testing files will be backed up first. Unsaved Testing edits will be discarded.";
            if (XtraMessageBox.Show(this, message, "Reset Testing", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            RunDatabaseChange("Reset Testing", () =>
            {
                ServerDatabase.ResetTesting(() => ReloadDatabase(ServerDatabase.Testing));
                SEnvir.Log("Reset Testing from Primary. Both System.db and Users.db were copied.");
            });
        }

        private void RunDatabaseChange(string title, Action change)
        {
            if (!CanSwitchDatabase)
            {
                UpdateDatabaseButton();
                return;
            }

            switchingDatabase = true;
            StartServerButton.Enabled = DatabaseButton.Enabled = ResetTestingButton.Enabled = false;
            UseWaitCursor = true;
            try
            {
                change();
            }
            catch (Exception ex)
            {
                SEnvir.Log(ex.ToString());
                XtraMessageBox.Show(this, $"{ServerDatabase.Current.Name} is active.\n\n{ex.GetBaseException().Message}",
                    title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                UseWaitCursor = false;
                switchingDatabase = false;
                UpdateDatabaseButton();
                UpdateInterface();
            }
        }

        private void SaveEditorChanges()
        {
            foreach (Control window in Windows)
                PostGridEdits(window);
            MapViewer.CurrentViewer?.Save();
            Session.Save(true);
        }

        private void SwitchDatabase(ServerDatabase target)
        {
            SaveEditorChanges();
            ReloadDatabase(target);
            SEnvir.Log($"Switched to {target.Name} database.");
        }

        private void ReloadDatabase(ServerDatabase target)
        {
            // Verify both files before changing the selection or closing any tabs.
            Session editor = OpenEditor(target);
            Session users = target.Open(SessionMode.ReadOnly);
            Type active = ActiveMdiChild?.GetType();
            var editors = Windows.OfType<Form>().Where(view =>
                view is not (SystemLogView or ChatLogView or DiagnosticView or ConfigView or IUserDatabaseView)).ToArray();

            try
            {
                foreach (Form view in editors)
                {
                    view.Close();
                    if (!view.IsDisposed)
                        throw new InvalidOperationException($"Close {view.Text} before switching databases.");
                }

                if (MapViewer.CurrentViewer?.MapRegion != null)
                    MapViewer.CurrentViewer.Close();
                SelectDatabase(target, editor, users);
            }
            finally
            {
                // Constructors populate both the main grids and their lookup editors.
                foreach (Form view in editors)
                {
                    if (!view.IsDisposed) continue;
                    try
                    {
                        ShowView(view.GetType());
                    }
                    catch (Exception ex)
                    {
                        SEnvir.Log($"Could not reopen {view.GetType().Name}: {ex}");
                    }
                }
                if (Windows.FirstOrDefault(view => view.GetType() == active) is { } selected)
                    tabbedView1.ActivateDocument(selected);
            }
        }

        private void SelectDatabase(ServerDatabase target, Session editor, Session users)
        {
            bool previous = Config.UseTestingDatabase;
            Session oldEditor = Session, oldUsers = userSession;
            try
            {
                Config.UseTestingDatabase = target == ServerDatabase.Testing;
                BindDatabase(editor, users);
                if (previous != Config.UseTestingDatabase)
                    ConfigReader.Save(typeof(Config).Assembly);
            }
            catch
            {
                Config.UseTestingDatabase = previous;
                BindDatabase(oldEditor, oldUsers);
                throw;
            }

            ImportReferenceResolver.ClearContext();
            ImportReferenceResolver.SetDeferredResolution(true);
        }

        private void BindDatabase(Session editor, Session users)
        {
            Session = editor;
            foreach (var plugin in PluginLoader.Instance.Plugins)
                plugin.Session = editor;
            foreach (var config in Windows.OfType<ConfigView>())
                config.ReloadRegions();
            BindUserViews(users);
        }

        private static void PostGridEdits(Control control)
        {
            if (control is GridControl grid && grid.FocusedView is GridView view)
            {
                if ((view.IsEditing && !view.PostEditor()) || !view.UpdateCurrentRow())
                    throw new InvalidOperationException("Finish the current grid edit before switching databases.");
                return;
            }

            foreach (Control child in control.Controls)
                PostGridEdits(child);
        }

        private Session GetUserSession()
        {
            return userSession ??= SEnvir.Started && SEnvir.Session is { } live
                ? live
                : ServerDatabase.Current.Open(SessionMode.ReadOnly);
        }

        private void RefreshUserViews()
        {
            if (userSession == null) return;

            try
            {
                if (SEnvir.Started && SEnvir.Session is { } live && userSession != live)
                    BindUserViews(live);
                else if (!SEnvir.Started && SEnvir.EnvirThread == null)
                    BindUserViews(ServerDatabase.Current.Open(SessionMode.ReadOnly));
            }
            catch (Exception ex)
            {
                // Never leave an editable grid attached to a stopped simulation.
                foreach (var view in Windows.OfType<Form>().Where(view => view is IUserDatabaseView).ToArray())
                    view.Close();
                ReportUserDatabaseError(ex);
            }
        }

        private void ReportUserDatabaseError(Exception ex)
        {
            SEnvir.Log(ex.ToString());
            XtraMessageBox.Show(this, ex.GetBaseException().Message, $"Unable to load {ServerDatabase.Current.Name} users",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void BindUserViews(Session users)
        {
            userSession = Windows.OfType<IUserDatabaseView>().Any() ? users : null;
            foreach (var view in Windows.OfType<IUserDatabaseView>())
                view.BindUsers(users);
        }
    }
}
