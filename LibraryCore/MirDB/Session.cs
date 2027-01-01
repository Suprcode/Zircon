using Library.MirDB;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Library.SystemModels;

namespace MirDB
{
    public sealed class Session
    {
        public const string Extension = @".db";
        public const string TempExtension = @".TMP";
        public const string CompressExtension = @".gz";
        public const string SystemDatabaseInfoName = "System";
        private const string BackupTimestampFormat = "yyyy-MM-dd HH-mm";
        private const string SnapshotTimestampFormat = "yyyy-MM-dd HH-mm-ss-fffffff";
        private static readonly string[] BackupTimestampFormats = [BackupTimestampFormat, SnapshotTimestampFormat];
        private static readonly Regex SystemVersionRegex = new Regex(@"^(?<year>\d{4})\.(?<month>\d{2})\.(?<day>\d{2})\.(?<count>\d+)$", RegexOptions.Compiled);

        public string Root { get; }
        public SessionMode Mode { get; }

        public bool BackUp { get; set; } = true;
        public int BackUpDelay { get; set; }
        public int BackupRetentionDays { get; set; }
        public Action<string> BackupWarning { get; set; }
        private string BackupRoot { get; }

        public string SystemPath => Root + "System" + Extension;
        public string SystemBackupPath => Path.Combine(BackupRoot, "System") + Path.DirectorySeparatorChar;
        public byte[] SystemHeader;
        public bool SystemDatabaseExists { get; private set; }
        public string SystemDatabaseVersion { get; private set; }

        public string UsersPath => Root + "Users" + Extension;
        public string UsersBackupPath => Path.Combine(BackupRoot, "Users") + Path.DirectorySeparatorChar;

        public Assembly[] Assemblies { get; private set; }

        public byte[] UsersHeader;
        private bool SystemVersionPending;
        private bool UsersChangesPending;

        //internal ConcurrentQueue<DBObject> KeyedObjects = new ConcurrentQueue<DBObject>();
        internal Dictionary<Type, DBRelationship> Relationships = new Dictionary<Type, DBRelationship>();

        private Dictionary<Type, ADBCollection> Collections;

        public Session(string connectionString)
        {
            if (string.IsNullOrEmpty(connectionString))
                throw new ArgumentNullException(nameof(connectionString), "Database:DBConnStr is empty");

            var args = connectionString.Split(';').Select(x => x.Split(new char[] { '=' }, 2)).ToDictionary(x => x[0].ToUpperInvariant(), x => x[1]);

            if (!args.ContainsKey("MODE") || !args.ContainsKey("ROOT") || !args.ContainsKey("BACKUP"))
                throw new ArgumentException($"Connection string is not valid");

            if (!Enum.TryParse(args["MODE"], out SessionMode mode))
                throw new ArgumentException($"{args["MODE"]} is not valid option for Mode");

            if (args.ContainsKey("BACKUPDELAY"))
            {
                if (!int.TryParse(args["BACKUPDELAY"], out int backupDelay))
                    throw new ArgumentException($"{args["BACKUPDELAY"]} is not valid number");
                BackUpDelay = backupDelay;
            }

            Root = args["ROOT"];
            BackupRoot = args["BACKUP"];
            Mode = mode;
        }

        public Session(SessionMode mode, string root = @".\Database\", string backup = @".\Backup\")
        {
            Root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, root));
            BackupRoot = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, backup));

            Mode = mode;
        }

        public void Initialize(params Assembly[] assemblies)
        {
            Assemblies = assemblies;

            if (!Directory.Exists(Root))
                Directory.CreateDirectory(Root);

            Collections = new Dictionary<Type, ADBCollection>();

            List<Type> types = assemblies
                .Select(x => x.GetTypes())
                .SelectMany(x => x)
                .ToList();

            Type collectionType = typeof(DBCollection<>);

            foreach (Type type in types)
            {
                if (!type.IsSubclassOf(typeof(DBObject))) continue;

                Collections[type] = (ADBCollection)Activator.CreateInstance(collectionType.MakeGenericType(type), this);
            }

            InitializeSystem();

            if ((Mode & (SessionMode.Users | SessionMode.ReadOnly)) != 0)
                InitializeUsers();

            Parallel.ForEach(Relationships, x => x.Value.ConsumeKeys(this));

            Relationships = null;

            foreach (KeyValuePair<Type, ADBCollection> pair in Collections)
                pair.Value.OnLoaded();

            bool migrationPending = Collections.Values.Any(x => !x.ReadOnly && x.HasMigrations() &&
                (x.IsSystemData ? (Mode & SessionMode.System) == SessionMode.System : (Mode & SessionMode.Users) == SessionMode.Users));

            if (migrationPending)
                Save(true);
        }

        private void InitializeSystem()
        {
            List<DBMapping> mappings = new List<DBMapping>();
            if ((Mode & SessionMode.System) == SessionMode.System)
            {
                foreach (KeyValuePair<Type, ADBCollection> pair in Collections)
                {
                    if (!pair.Value.IsSystemData) continue;

                    mappings.Add(pair.Value.Mapping);
                }

                using (MemoryStream stream = new MemoryStream())
                using (BinaryWriter writer = new BinaryWriter(stream))
                {
                    writer.Write(mappings.Count);
                    foreach (DBMapping mapping in mappings)
                        mapping.Save(writer);

                    SystemHeader = stream.ToArray();
                }

                mappings.Clear();
            }

            SystemDatabaseExists = File.Exists(SystemPath);

            if (!SystemDatabaseExists) return;

            using (FileStream file = File.OpenRead(SystemPath))
            using (BinaryReader reader = Library.Encryption.GetReader(file))
            {
                int count = reader.ReadInt32();

                for (int i = 0; i < count; i++)
                    mappings.Add(new DBMapping(Assemblies, reader));

                List<Task> loadingTasks = new List<Task>();
                foreach (DBMapping mapping in mappings)
                {
                    byte[] data = reader.ReadBytes(reader.ReadInt32());

                    ADBCollection value;
                    if (mapping.Type == null || !Collections.TryGetValue(mapping.Type, out value)) continue;

                    loadingTasks.Add(Task.Run(() => value.Load(data, mapping)));
                }

                if (loadingTasks.Count > 0)
                    Task.WaitAll(loadingTasks.ToArray());
            }

            SystemDatabaseVersion = GetSystemDatabaseInfo()?.Version;

            if (string.IsNullOrWhiteSpace(SystemDatabaseVersion) && (Mode & SessionMode.System) == SessionMode.System)
            {
                SetSystemVersion(GetNextSystemVersion(SystemDatabaseVersion, DateTime.Now));
                SystemVersionPending = true;
            }
        }
        private void InitializeUsers()
        {
            List<DBMapping> mappings = new List<DBMapping>();

            foreach (KeyValuePair<Type, ADBCollection> pair in Collections)
            {
                if (pair.Value.IsSystemData) continue;

                mappings.Add(pair.Value.Mapping);
            }

            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(mappings.Count);
                foreach (DBMapping mapping in mappings)
                    mapping.Save(writer);

                UsersHeader = stream.ToArray();
            }
            mappings.Clear();

            if (!File.Exists(UsersPath)) return;

            using (FileStream file = File.OpenRead(UsersPath))
            using (BinaryReader reader = Library.Encryption.GetReader(file))
            {
                int count = reader.ReadInt32();

                for (int i = 0; i < count; i++)
                    mappings.Add(new DBMapping(Assemblies, reader));

                List<Task> loadingTasks = new List<Task>();
                foreach (DBMapping mapping in mappings)
                {
                    byte[] data = reader.ReadBytes(reader.ReadInt32());

                    ADBCollection value;
                    if (mapping.Type == null || !Collections.TryGetValue(mapping.Type, out value)) continue;

                    loadingTasks.Add(Task.Run(() => value.Load(data, mapping)));
                }

                if (loadingTasks.Count > 0)
                    Task.WaitAll(loadingTasks.ToArray());
            }
        }

        public void Save(bool commit)
        {
            bool systemChanged = HasSystemChanges();
            bool usersChanged = HasUserChanges();
            bool versionAlreadyPending = SystemVersionPending;
            SystemVersionPending |= systemChanged;
            UsersChangesPending |= usersChanged;

            if ((Mode & SessionMode.System) == SessionMode.System && ((systemChanged && !versionAlreadyPending) || string.IsNullOrWhiteSpace(SystemDatabaseVersion)))
            {
                BumpSystemVersion();
                SystemVersionPending = true;
            }

            Parallel.ForEach(Collections, x =>
            {
                if (x.Value.IsSystemData ? SystemVersionPending : UsersChangesPending)
                    x.Value.SaveObjects();
            });

            if (commit)
                Commit(SystemVersionPending, UsersChangesPending);
        }
        public void Commit()
        {
            if ((Mode & SessionMode.System) == SessionMode.System && string.IsNullOrWhiteSpace(SystemDatabaseVersion))
            {
                BumpSystemVersion();
                Parallel.ForEach(Collections, x => x.Value.SaveObjects());
                SystemVersionPending = true;
            }

            Commit(HasSystemChanges() || SystemVersionPending, HasUserChanges() || UsersChangesPending);
        }
        private void Commit(bool systemChanged, bool usersChanged)
        {
            SaveSystem(systemChanged);
            SaveUsers(usersChanged);
            SystemVersionPending = false;
            UsersChangesPending = false;
        }

        private void SaveSystem(bool systemChanged)
        {
            if ((Mode & SessionMode.System) != SessionMode.System || !systemChanged) return;

            if (!Directory.Exists(Root))
                Directory.CreateDirectory(Root);

            using (BinaryWriter writer = Library.Encryption.GetWriter(File.Create(SystemPath + TempExtension)))
            {
                writer.Write(SystemHeader);

                foreach (KeyValuePair<Type, ADBCollection> pair in Collections)
                {
                    if (!pair.Value.IsSystemData) continue;
                    byte[] data = pair.Value.GetSaveData();

                    writer.Write(data.Length);
                    writer.Write(data);
                }
            }

            ReplaceDatabase(SystemPath, SystemBackupPath, SystemPath + TempExtension);
        }
        private void SaveUsers(bool usersChanged)
        {
            if ((Mode & SessionMode.Users) != SessionMode.Users || !usersChanged) return;

            if (!Directory.Exists(Root))
                Directory.CreateDirectory(Root);

            using (BinaryWriter writer = Library.Encryption.GetWriter(File.Create(UsersPath + TempExtension)))
            {
                writer.Write(UsersHeader);

                foreach (KeyValuePair<Type, ADBCollection> pair in Collections)
                {
                    if (pair.Value.IsSystemData) continue;

                    byte[] data = pair.Value.GetSaveData();

                    writer.Write(data.Length);
                    writer.Write(data);
                }
            }
            ReplaceDatabase(UsersPath, UsersBackupPath, UsersPath + TempExtension);
        }

        public void ReplaceSystemDatabase(byte[] data)
        {
            string temporaryPath = SystemPath + ".sync" + TempExtension;
            File.WriteAllBytes(temporaryPath, data);
            ReplaceDatabase(SystemPath, SystemBackupPath, temporaryPath);
        }

        private void ReplaceDatabase(string path, string backupDirectory, string temporaryPath)
        {
            if (BackUp)
                BackupFile(path, backupDirectory, DateTime.UtcNow, false);

            File.Move(temporaryPath, path, true);
        }

        // Give both files the same timestamp, separate from the rolling save interval.
        public void BackupDatabases()
        {
            DateTime now = DateTime.UtcNow;
            BackupFile(SystemPath, SystemBackupPath, now, true);
            BackupFile(UsersPath, UsersBackupPath, now, true);
        }

        private void BackupFile(string path, string directory, DateTime now, bool snapshot)
        {
            Directory.CreateDirectory(directory);
            if (!File.Exists(path)) return;

            string prefix = Path.GetFileNameWithoutExtension(path) + " ";
            string timestamp = snapshot ? now.ToString(SnapshotTimestampFormat, CultureInfo.InvariantCulture) : ToBackUpFileName(now);
            string archive = Path.Combine(directory, prefix + timestamp + Extension + CompressExtension);
            using (FileStream sourceStream = File.OpenRead(path))
            using (FileStream destStream = File.Create(archive + TempExtension))
            using (GZipStream compress = new GZipStream(destStream, CompressionMode.Compress))
                sourceStream.CopyTo(compress);

            File.Move(archive + TempExtension, archive, overwrite: !snapshot);
            PruneBackups(directory, prefix, now);
        }

        private void PruneBackups(string directory, string prefix, DateTime now)
        {
            int days = BackupRetentionDays;
            if (days <= 0) return;

            const string suffix = Extension + CompressExtension;
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory, prefix + "*" + suffix))
                {
                    string name = Path.GetFileName(file);
                    if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(suffix, StringComparison.Ordinal)) continue;
                    if (!DateTime.TryParseExact(name[prefix.Length..^suffix.Length], BackupTimestampFormats,
                        CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime timestamp)) continue;
                    if ((now - timestamp).TotalDays <= days) continue;

                    try
                    {
                        File.Delete(file);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        BackupWarning?.Invoke($"Could not remove old backup {file}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                BackupWarning?.Invoke($"Could not check old backups in {directory}: {ex.Message}");
            }
        }

        public DBCollection<T> GetCollection<T>() where T : DBObject, new()
        {
            return (DBCollection<T>)Collections[typeof(T)];
        }
        public ADBCollection GetCollection(Type type)
        {
            return Collections[type];
        }
        internal DBObject GetObject(Type type, int index)
        {
            return Collections[type].GetObjectByIndex(index);
        }
        public DBObject GetObject(Type type, string fieldName, object value)
        {
            return Collections[type].GetObjectbyFieldName(fieldName, value);
        }

        public T InsertObjectAfter<T>(int insertAfterIndex) where T : DBObject, new()
        {
            DBCollection<T> collection = GetCollection<T>();

            if (insertAfterIndex < 0 || insertAfterIndex > collection.Index)
                throw new ArgumentOutOfRangeException(nameof(insertAfterIndex), $"Value must be between 0 and {collection.Index}");

            List<DBObject> shiftedObjects = new List<DBObject>();

            for (int i = collection.Binding.Count - 1; i >= 0; i--)
            {
                T ob = collection.Binding[i];

                if (ob.Index <= insertAfterIndex) continue;

                shiftedObjects.Add(ob);

                int oldIndex = ob.Index;
                ob.Index = oldIndex + 1;
                ob.OnChanged(oldIndex, ob.Index, nameof(DBObject.Index));
            }

            collection.Index++;

            int targetIndex = insertAfterIndex + 1;
            int insertPosition = 0;

            while (insertPosition < collection.Binding.Count && collection.Binding[insertPosition].Index < targetIndex)
                insertPosition++;

            T newObject = new T
            {
                Collection = collection,
                Index = targetIndex
            };

            newObject.OnCreated();

            collection.Binding.Insert(insertPosition, newObject);

            if (shiftedObjects.Count > 0)
                MarkReferencesModified(shiftedObjects);

            return newObject;
        }

        private void MarkReferencesModified(List<DBObject> updatedObjects)
        {
            HashSet<DBObject> changedObjects = [.. updatedObjects];

            foreach (ADBCollection collection in Collections.Values)
            {
                foreach (DBObject ob in collection.GetObjects())
                {
                    foreach (DBValue value in collection.Mapping.Properties)
                    {
                        if (value.Property == null) continue;
                        if (!value.Property.PropertyType.IsSubclassOf(typeof(DBObject))) continue;

                        if (value.Property.GetValue(ob) is DBObject link && changedObjects.Contains(link))
                            ob.OnChanged(link, link, value.Property.Name);
                    }
                }
            }
        }

        internal T CreateObject<T>() where T : DBObject, new()
        {
            return (T)Collections[typeof(T)].CreateObject();
        }

        private bool HasSystemChanges()
        {
            if ((Mode & SessionMode.System) != SessionMode.System) return false;

            foreach (KeyValuePair<Type, ADBCollection> pair in Collections)
            {
                if (!pair.Value.IsSystemData) continue;
                if (pair.Value.HasChanges()) return true;
            }

            return false;
        }

        private bool HasUserChanges()
        {
            if ((Mode & SessionMode.Users) != SessionMode.Users) return false;

            foreach (KeyValuePair<Type, ADBCollection> pair in Collections)
            {
                if (pair.Value.IsSystemData) continue;
                if (pair.Value.HasChanges()) return true;
            }

            return false;
        }

        public string RefreshSystemVersion()
        {
            SystemDatabaseExists = File.Exists(SystemPath);
            SystemDatabaseVersion = ReadSystemVersionFromFile();

            return SystemDatabaseVersion;
        }

        public void BumpSystemVersion()
        {
            SetSystemVersion(GetNextSystemVersion(SystemDatabaseVersion, DateTime.Now));
        }

        private SystemDatabaseInfo GetSystemDatabaseInfo()
        {
            if (Collections == null) return null;
            if (!Collections.TryGetValue(typeof(SystemDatabaseInfo), out ADBCollection collection)) return null;

            return collection.GetObjects().OfType<SystemDatabaseInfo>().FirstOrDefault(x => x.Name == SystemDatabaseInfoName);
        }

        private void SetSystemVersion(string version)
        {
            if (!Collections.TryGetValue(typeof(SystemDatabaseInfo), out ADBCollection collection)) return;

            SystemDatabaseInfo info = collection.GetObjects().OfType<SystemDatabaseInfo>().FirstOrDefault(x => x.Name == SystemDatabaseInfoName);

            if (info == null)
            {
                info = (SystemDatabaseInfo)collection.CreateObject();
                info.Name = SystemDatabaseInfoName;
            }

            info.Version = version;
            SystemDatabaseVersion = version;
        }

        private string ReadSystemVersionFromFile()
        {
            if (!SystemDatabaseExists || Assemblies == null) return null;

            try
            {
                Session session = new Session(SessionMode.None, Root, BackupRoot) { BackUp = false };
                session.Initialize(Assemblies);

                return session.GetSystemDatabaseInfo()?.Version;
            }
            catch
            {
                return null;
            }
        }

        private static string GetNextSystemVersion(string currentVersion, DateTime time)
        {
            int count = 1;
            Match match = string.IsNullOrWhiteSpace(currentVersion) ? Match.Empty : SystemVersionRegex.Match(currentVersion);

            if (match.Success &&
                int.Parse(match.Groups["year"].Value) == time.Year &&
                int.Parse(match.Groups["month"].Value) == time.Month &&
                int.Parse(match.Groups["day"].Value) == time.Day)
            {
                count = int.Parse(match.Groups["count"].Value) + 1;
            }

            return $"{time.Year:0000}.{time.Month:00}.{time.Day:00}.{count}";
        }

        public string ToBackUpFileName(DateTime time)
        {
            if (BackUpDelay > 0)
                time = new DateTime(time.Ticks - (time.Ticks % (BackUpDelay * TimeSpan.TicksPerMinute)));

            return time.ToString(BackupTimestampFormat, CultureInfo.InvariantCulture);
        }

        internal void Delete(DBObject ob)
        {
            if (ob.IsDeleted) return;

            Collections[ob.ThisType].Delete(ob);

            ob.OnDeleted();

            PropertyInfo[] properties = ob.ThisType.GetProperties(BindingFlags.FlattenHierarchy | BindingFlags.Public | BindingFlags.Instance | BindingFlags.GetProperty | BindingFlags.SetProperty);

            //Remove Internal Reference
            foreach (PropertyInfo property in properties)
            {
                AssociationAttribute link = property.GetCustomAttribute<AssociationAttribute>();

                if (property.PropertyType.IsSubclassOf(typeof(DBObject)))
                {
                    if (link != null && link.Aggregate)
                    {
                        DBObject tempOb = (DBObject)property.GetValue(ob);

                        tempOb?.Delete();
                        continue;
                    }

                    if (property.CanWrite)
                        property.SetValue(ob, null);
                    continue;
                }

                if (!property.PropertyType.IsGenericType || property.PropertyType.GetGenericTypeDefinition() != typeof(DBBindingList<>)) continue;

                IBindingList list = (IBindingList)property.GetValue(ob);

                if (link != null && link.Aggregate)
                {
                    for (int i = list.Count - 1; i >= 0; i--)
                        ((DBObject)list[i]).Delete();
                    continue;
                }

                list.Clear();
            }

        }
        internal void FastDelete(DBObject ob)
        {
            if (ob.IsDeleted) return;

            ob.IsTemporary = true;

            ob.OnDeleted();
        }
    }
}
