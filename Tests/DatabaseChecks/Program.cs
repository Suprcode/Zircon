using DevExpress.XtraBars;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using Library;
using Library.SystemModels;
using MirDB;
using Server;
using Server.DBModels;
using Server.Envir;
using Server.Views;
using System.IO.Compression;
using System.Reflection;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        string root = Directory.CreateTempSubdirectory("DatabaseChecks-").FullName;
        string original = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = root;
            AppContext.SetData("APP_CONTEXT_BASE_DIRECTORY", root + Path.DirectorySeparatorChar);
            Check(ServerDatabase.Current.Root == Path.Combine(root, "Database") + Path.DirectorySeparatorChar, "isolated Primary path");
            ConfigReader.Load(typeof(Config).Assembly);
            Check(Config.BackupRetentionDays == 30, "default retention");
            RunChecks(root);
            VerifyMapDeletion();
            Console.WriteLine("Database checks passed.");
        }
        finally
        {
            Environment.CurrentDirectory = original;
            Directory.Delete(root, true);
        }
    }

    private static void RunChecks(string root)
    {
        var db = ServerDatabase.Primary.Open(SessionMode.Both);
        SEnvir.BuffInfoList = db.GetCollection<BuffInfo>();
        db.GetCollection<ItemInfo>().CreateNewObject().ItemName = "Primary";
        AccountInfo account = db.GetCollection<AccountInfo>().CreateNewObject();
        account.Password = [];
        account.EMailAddress = "primary@example.invalid";
        CharacterInfo character = db.GetCollection<CharacterInfo>().CreateNewObject();
        character.Account = account;
        character.CharacterName = "Primary";
        db.Save(true);

        var snapshot = ServerDatabase.Primary.Open(SessionMode.ReadOnly);
        snapshot.GetCollection<ItemInfo>()[0].ItemName = "Preview";
        snapshot.GetCollection<CharacterInfo>()[0].CharacterName = "Preview";
        snapshot.Save(true);
        var saved = ServerDatabase.Primary.Open(SessionMode.ReadOnly);
        Check(saved.GetCollection<ItemInfo>()[0].ItemName == "Primary" &&
            saved.GetCollection<CharacterInfo>()[0].CharacterName == "Primary", "stopped preview cannot save either file");

        using (File.Open(db.UsersPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            try
            {
                ServerDatabase.Testing.Open(SessionMode.System);
                throw new InvalidOperationException("Copied locked Users.db.");
            }
            catch (IOException)
            {
                Check(!Directory.Exists(ServerDatabase.Testing.Root), "interrupted first copy left no partial database");
            }
        }

        using var main = new SMain { ShowInTaskbar = false, Opacity = 0 };
        main.Show();
        var toggle = Field<BarButtonItem>(main, "DatabaseButton");
        var reset = Field<BarButtonItem>(main, "ResetTestingButton");
        Check(reset.Visibility == BarItemVisibility.Never && !reset.Enabled, "reset hidden on Primary at startup");
        var primaryIcon = toggle.ImageOptions.LargeImage;
        Check(toggle.Enabled && !toggle.Down && toggle.LargeWidth == 55, "initial ribbon");
        Check(primaryIcon?.Size == new Size(32, 32) && toggle.ImageOptions.Image?.Size == new Size(16, 16), "Primary ribbon icons");
        foreach (Type type in new[] { typeof(AccountView), typeof(CharacterView), typeof(NPCListView), typeof(UserDropView),
            typeof(UserMailView), typeof(UserConquestStatsView), typeof(GameGoldPaymentView), typeof(GameStoreSaleView),
            typeof(ConfigView), typeof(MapInfoView), typeof(ItemInfoView) })
            Invoke(main, "ShowView", type);

        IList<T> Rows<T, TView>(string grid) where TView : Form =>
            (IList<T>)Field<GridControl>(main.Windows.OfType<TView>().Single(), grid).DataSource;
        IList<ItemInfo> Items() => Rows<ItemInfo, ItemInfoView>("ItemInfoGridControl");
        AccountInfo Account() => Rows<AccountInfo, AccountView>("AccountGridControl").Single();
        CharacterInfo Character() => Rows<CharacterInfo, CharacterView>("CharacterGridControl").Single();

        var grid = Field<GridView>(main.Windows.OfType<ItemInfoView>().Single(), "ItemInfoGridView");
        grid.FocusedRowHandle = 0;
        grid.FocusedColumn = grid.Columns[nameof(ItemInfo.ItemName)];
        grid.ShowEditor();
        grid.ActiveEditor.EditValue = "Edited Primary";
        var firstItems = Items();
        var firstAccount = Account();
        var config = main.Windows.OfType<ConfigView>().Single();
        var regions = Field<LookUpEdit>(config, "LairRegionIndexEdit");
        var accountGrid = Field<GridView>(main.Windows.OfType<AccountView>().Single(), "AccountGridView");
        Check(!accountGrid.OptionsBehavior.Editable, "read-only stopped users");
        toggle.PerformClick();
        Check(Config.UseTestingDatabase && toggle.Down && toggle.ImageOptions.LargeImage != primaryIcon, "Testing ribbon");
        Check(reset.Visibility == BarItemVisibility.Always && reset.Enabled && reset.LargeWidth == 55 &&
            reset.ImageOptions.LargeImage?.Size == new Size(32, 32), "reset visible on Testing");
        Check(toggle.ImageOptions.LargeImage?.Size == new Size(32, 32) && toggle.ImageOptions.Image?.Size == new Size(16, 16), "Testing ribbon icons");
        Check(Items() != firstItems && Items()[0].ItemName == "Edited Primary", "saved editor and rebound items");
        Check(Account() != firstAccount && Account().EMailAddress == firstAccount.EMailAddress &&
            Character().Account == Account() && Character().CharacterName == "Primary", "copied and rebound users");
        Check(SMain.Session.Root == ServerDatabase.Testing.Root && main.ActiveMdiChild is ItemInfoView, "active editor");
        Check(regions.Properties.DataSource == SMain.Session.GetCollection<MapRegion>().Binding, "configuration lookups");
        Check(File.ReadAllText(Path.Combine(root, "Server.ini")).Contains("UseTestingDatabase=True"), "saved selection");

        Items()[0].ItemName = "Testing";
        SMain.Session.Save(true);
        typeof(SEnvir).GetMethod("LoadDatabase", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        var live = SEnvir.Session;
        Check(live.GetCollection<ItemInfo>()[0].ItemName == "Testing", "runtime uses Testing definitions");
        SEnvir.Started = true;
        Invoke(main, "InterfaceTimer_Tick", null, EventArgs.Empty);
        Check(!toggle.Enabled && accountGrid.OptionsBehavior.Editable && Account() == live.GetCollection<AccountInfo>()[0], "running server lock and live bindings");
        Invoke(main, "DatabaseButton_ItemClick", null, null);
        Invoke(main, "ResetTestingButton_ItemClick", null, null);
        Check(reset.Visibility == BarItemVisibility.Always && !reset.Enabled && !ServerDatabase.CanChange, "running reset rejected");
        Check(Config.UseTestingDatabase && SMain.Session.Root == live.Root, "running click rejected");
        Character().CharacterName = "Tester";
        live.Save(true);
        SEnvir.Started = false;
        var thread = typeof(SEnvir).GetProperty(nameof(SEnvir.EnvirThread));
        thread.SetValue(null, Thread.CurrentThread);
        Invoke(main, "InterfaceTimer_Tick", null, EventArgs.Empty);
        Invoke(main, "DatabaseButton_ItemClick", null, null);
        Invoke(main, "ResetTestingButton_ItemClick", null, null);
        Check(!toggle.Enabled && !reset.Enabled && Config.UseTestingDatabase, "startup and shutdown lock");
        typeof(SEnvir).GetMethod("StopEnvir", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        Check(SEnvir.MilestoneInfoList == null && Globals.CraftingRecipeInfoList == null && Globals.CraftingLevelInfoList == null,
            "released runtime definitions");
        Invoke(main, "InterfaceTimer_Tick", null, EventArgs.Empty);
        Check(toggle.Enabled && Character() != live.GetCollection<CharacterInfo>()[0] && Character().CharacterName == "Tester", "stopped snapshot");

        toggle.PerformClick();
        Check(!Config.UseTestingDatabase && Items()[0].ItemName == "Edited Primary" &&
            Character().CharacterName == "Primary", "isolated Primary data");
        toggle.PerformClick();
        Check(Items()[0].ItemName == "Testing" && Character().CharacterName == "Tester", "Testing was not reseeded");

        var before = SMain.Session;
        var primaryUsers = Path.Combine(ServerDatabase.Primary.Root, "Users.db");
        byte[] goodUsers = File.ReadAllBytes(primaryUsers);
        File.WriteAllBytes(primaryUsers, []);
        try
        {
            Invoke(main, "SwitchDatabase", ServerDatabase.Primary);
            throw new InvalidOperationException("Corrupt Users.db accepted.");
        }
        catch (TargetInvocationException ex) when (ex.InnerException is EndOfStreamException)
        {
            Check(Config.UseTestingDatabase && SMain.Session == before && Character().CharacterName == "Tester", "broken destination kept Testing open");
        }
        byte[] oldSystem = File.ReadAllBytes(before.SystemPath), oldUsers = File.ReadAllBytes(before.UsersPath);
        bool TestingUnchanged() => oldSystem.SequenceEqual(File.ReadAllBytes(before.SystemPath)) &&
            oldUsers.SequenceEqual(File.ReadAllBytes(before.UsersPath));
        Items()[0].ItemName = "Unsaved Testing";
        AnswerReset(reset, DialogResult.No);
        Check(TestingUnchanged() && Items()[0].ItemName == "Unsaved Testing" && SMain.Session == before, "cancelled reset preserved files and edits");
        try
        {
            ServerDatabase.ResetTesting();
            throw new InvalidOperationException("Reset accepted a broken Primary.");
        }
        catch (EndOfStreamException)
        {
            Check(TestingUnchanged(), "invalid Primary left Testing untouched");
        }
        File.WriteAllBytes(primaryUsers, goodUsers);

        try
        {
            ServerDatabase.ResetTesting(() => throw new ApplicationException("Simulated reload failure"));
            throw new InvalidOperationException("Reset ignored a reload failure.");
        }
        catch (ApplicationException)
        {
            Check(TestingUnchanged(), "failed reload restored both Testing files");
        }

        using (File.Open(before.SystemPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try
            {
                ServerDatabase.ResetTesting();
                throw new InvalidOperationException("Replaced a locked testing database.");
            }
            catch (IOException)
            {
                Check(TestingUnchanged(), "locked System.db rolled back Users.db");
            }
        }
        string other = Path.Combine(before.Root, "other.txt");
        File.WriteAllText(other, "preserve");
        var primarySystem = Path.Combine(ServerDatabase.Primary.Root, "System.db");
        byte[] goodSystem = File.ReadAllBytes(primarySystem);
        AnswerReset(reset, DialogResult.Yes);
        Check(Config.UseTestingDatabase && toggle.Down && SMain.Session != before &&
            Items()[0].ItemName == "Edited Primary" && Character().CharacterName == "Primary" &&
            Account() == Character().Account, "reset reloaded active Testing editors and users");
        Check(File.ReadAllBytes(primarySystem).SequenceEqual(goodSystem) && File.ReadAllBytes(primaryUsers).SequenceEqual(goodUsers)
            && File.ReadAllBytes(before.SystemPath).SequenceEqual(goodSystem) && File.ReadAllBytes(before.UsersPath).SequenceEqual(goodUsers)
            && File.ReadAllText(other) == "preserve", "reset copied both files and preserved Primary and unrelated files");
        string archive = Directory.GetFiles(before.SystemBackupPath, "System ????-??-?? ??-??-??-???????.db.gz").OrderDescending().First();
        string usersArchive = Path.Combine(before.UsersBackupPath, Path.GetFileName(archive).Replace("System ", "Users "));
        Check(ReadBackup(archive).SequenceEqual(oldSystem) && ReadBackup(usersArchive).SequenceEqual(oldUsers), "paired pre-reset backups");

        toggle.PerformClick();
        Check(reset.Visibility == BarItemVisibility.Never && !reset.Enabled, "reset hidden after switching back to Primary");
        Invoke(main, "ResetTestingButton_ItemClick", null, null);
        Items()[0].ItemName = "Latest Primary";
        toggle.PerformClick();
        Check(reset.Visibility == BarItemVisibility.Always && reset.Enabled, "reset visible again after returning to Testing");
        AnswerReset(reset, DialogResult.Yes);
        Check(Items()[0].ItemName == "Latest Primary" && Character().CharacterName == "Primary", "reset copied latest Primary edits");

        VerifyBackups(root, ServerDatabase.Primary.Open(SessionMode.Both), "Primary");
        VerifyBackups(root, ServerDatabase.Testing.Open(SessionMode.Both), "Testing");

        var retention = Field<SpinEdit>(config, "BackupRetentionEdit");
        Check(retention.Value == 30, "default retention in settings");
        retention.Value = 7;
        config.SaveSettings();
        Check(SMain.Session.BackupRetentionDays == 7, "saved retention setting");
        var sync = ServerDatabase.Current.Open(SessionMode.Users);
        string expired = Path.Combine(sync.SystemBackupPath, $"System {DateTime.UtcNow.AddDays(-8):yyyy-MM-dd HH-mm}.db.gz");
        string recent = Path.Combine(sync.SystemBackupPath, $"System {DateTime.UtcNow.AddDays(-6):yyyy-MM-dd HH-mm}.db.gz");
        File.WriteAllText(expired, "expired");
        File.WriteAllText(recent, "recent");
        string oldSnapshot = Path.Combine(sync.SystemBackupPath, "System 2001-01-02 03-04-05-0000000.db.gz");
        File.WriteAllText(oldSnapshot, "expired");
        sync.ReplaceSystemDatabase(File.ReadAllBytes(sync.SystemPath));
        Check(!File.Exists(expired) && !File.Exists(oldSnapshot) && File.Exists(recent), "custom retention on scheduled and reset backups");
        File.WriteAllText(expired, "keep");
        sync.BackupRetentionDays = 0;
        sync.ReplaceSystemDatabase(File.ReadAllBytes(sync.SystemPath));
        Check(File.Exists(expired), "zero retention keeps all archives");

        Config.UseTestingDatabase = false;
        Config.BackupRetentionDays = 30;
        ConfigReader.Load(typeof(Config).Assembly);
        Check(Config.UseTestingDatabase && Config.BackupRetentionDays == 7, "selection and retention reload");
    }

    private static void VerifyMapDeletion()
    {
        var db = ServerDatabase.Primary.Open(SessionMode.System);
        var maps = db.GetCollection<MapInfo>();
        var empty = maps.CreateNewObject();
        var linked = maps.CreateNewObject();
        var keep = maps.CreateNewObject();
        var floor = db.GetCollection<DungeonMapInfo>().CreateNewObject();
        floor.Dungeon = db.GetCollection<DungeonInfo>().CreateNewObject();
        floor.Map = linked;
        var regions = db.GetCollection<MapRegion>();
        var origin = regions.CreateNewObject();
        origin.Map = keep;
        var destination = regions.CreateNewObject();
        destination.Map = linked;
        var movement = db.GetCollection<MovementInfo>().CreateNewObject();
        movement.SourceRegion = origin;
        movement.DestinationRegion = destination;
        db.Save(true);

        Check(linked.Dungeon == floor.Dungeon && empty.Dungeon == null, "map dungeon lookup before deletion");
        empty.Delete();
        linked.Delete();
        Check(maps.Binding.Single() == keep && floor.Map == null && floor.Dungeon != null, "map deletion clears the writable dungeon link");
        Check(regions.Binding.Single() == origin && origin.SourceMovements.Count == 0 &&
            db.GetCollection<MovementInfo>().Count == 0, "map deletion cascades through regions and movements");
        db.Save(true);

        var saved = ServerDatabase.Primary.Open(SessionMode.ReadOnly);
        Check(saved.GetCollection<MapInfo>().Binding.Single().Index == keep.Index &&
            saved.GetCollection<MapRegion>().Binding.Single().Map.Index == keep.Index &&
            saved.GetCollection<MovementInfo>().Count == 0 &&
            saved.GetCollection<DungeonMapInfo>().Binding.Single().Map == null, "map deletion survives reload");
    }

    private static void AnswerReset(BarButtonItem reset, DialogResult answer)
    {
        bool prompted = false;
        bool safeDefault = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 50 };
        timer.Tick += (_, _) =>
        {
            var prompt = Application.OpenForms.Cast<Form>().FirstOrDefault(form => form.Text == "Reset Testing");
            if (prompt == null) return;
            prompted = true;
            safeDefault = prompt.AcceptButton?.DialogResult == DialogResult.No ||
                prompt.ActiveControl is IButtonControl { DialogResult: DialogResult.No };
            prompt.DialogResult = answer;
        };
        timer.Start();
        reset.PerformClick();
        Check(prompted && safeDefault, "reset requires confirmation and defaults to No");
    }

    private static byte[] ReadBackup(string archive)
    {
        using var stream = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static void VerifyBackups(string root, Session db, string name)
    {
        string folder = Path.Combine(root, "Backup", name);
        var paths = new[] { (db.SystemPath, "System"), (db.UsersPath, "Users") };
        foreach (var (_, kind) in paths)
        {
            string dir = Directory.CreateDirectory(Path.Combine(folder, kind)).FullName;
            File.WriteAllText(Path.Combine(dir, $"{kind} 2001-01-02 03-04.db.gz"), "old");
            File.WriteAllText(Path.Combine(dir, $"{kind} manual.db.gz"), "keep");
        }
        byte[] system = File.ReadAllBytes(db.SystemPath), users = File.ReadAllBytes(db.UsersPath);
        db.GetCollection<ItemInfo>()[0].ItemName = "Changed";
        db.GetCollection<CharacterInfo>()[0].CharacterName = "Changed";
        db.Save(true);
        foreach (var (path, kind) in paths)
        {
            string dir = Path.Combine(folder, kind);
            Check(!File.Exists(Path.Combine(dir, $"{kind} 2001-01-02 03-04.db.gz")), $"{name} {kind} expiry");
            Check(File.Exists(Path.Combine(dir, $"{kind} manual.db.gz")), "manual file preserved");
            string archive = Directory.GetFiles(dir, $"{kind} ????-??-?? ??-??.db.gz").OrderDescending().First();
            Check(ReadBackup(archive).SequenceEqual(path == db.SystemPath ? system : users), $"{name} {kind} backup contents");
        }
    }

    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static T Field<T>(object target, string field) => (T)target.GetType().GetField(field, Private).GetValue(target);
    private static void Invoke(SMain target, string method, params object[] args) =>
        typeof(SMain).GetMethod(method, Private).Invoke(target, args);
    private static void Check(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
        Console.WriteLine("PASS " + reason);
    }
}
