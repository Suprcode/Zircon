using Library.SystemModels;
using MirDB;
using Server.DBModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Server.Envir
{
    public sealed class ServerDatabase
    {
        public static readonly ServerDatabase Primary = new("Primary", "Database");
        public static readonly ServerDatabase Testing = new("Testing", Path.Combine("Database", "Testing"));
        public static ServerDatabase Current => Config.UseTestingDatabase ? Testing : Primary;
        public static bool CanChange => !SEnvir.Started && SEnvir.EnvirThread == null && !SEnvir.Saving;

        public string Name { get; }
        public string Root { get; }
        private string BackupRoot { get; }

        private ServerDatabase(string name, string directory)
        {
            Name = name;
            Root = Path.Combine(AppContext.BaseDirectory, directory) + Path.DirectorySeparatorChar;
            BackupRoot = Path.Combine(AppContext.BaseDirectory, "Backup", name) + Path.DirectorySeparatorChar;
        }

        private Session CreateSession(SessionMode mode)
        {
            return new Session(mode, Root, BackupRoot)
            {
                BackUpDelay = 60,
                BackupRetentionDays = Config.BackupRetentionDays,
                BackupWarning = message => SEnvir.Log(message)
            };
        }

        public Session Open(SessionMode mode)
        {
            Session session = CreateSession(mode);
            if (!File.Exists(session.SystemPath))
            {
                if (File.Exists(session.UsersPath))
                    throw new InvalidDataException($"{Name} has Users.db but no System.db. Restore its matching System.db before loading.");

                if (this == Testing)
                    CopyPrimary(session, reset: false);
            }

            session.Initialize(typeof(ItemInfo).Assembly, typeof(AccountInfo).Assembly);
            return session;
        }

        public static void ResetTesting(Action reload = null)
        {
            if (!CanChange) throw new InvalidOperationException("Stop the server before resetting Testing.");
            CopyPrimary(Testing.CreateSession(SessionMode.None), reset: true, reload);
        }

        private static void CopyPrimary(Session target, bool reset, Action reload = null)
        {
            var source = Primary.CreateSession(SessionMode.None);
            string staging = Path.Combine(Primary.Root, Path.GetRandomFileName()) + Path.DirectorySeparatorChar;
            var copy = new Session(SessionMode.ReadOnly, staging);
            Directory.CreateDirectory(staging);
            try
            {
                File.Copy(source.SystemPath, copy.SystemPath);
                if (reset || File.Exists(source.UsersPath))
                    File.Copy(source.UsersPath, copy.UsersPath);

                if (reset)
                {
                    // Check both copies before touching Testing. A reset always requires both files.
                    copy.Initialize(typeof(ItemInfo).Assembly, typeof(AccountInfo).Assembly);
                    if (!CanChange) throw new InvalidOperationException("Stop the server before resetting Testing.");
                    target.BackupDatabases();
                }

                if (!reset && !Directory.Exists(target.Root))
                    Directory.Move(staging, target.Root);
                else
                    InstallTestingFiles(copy, target, reset, reload);
            }
            finally
            {
                if (Directory.Exists(staging))
                {
                    File.Delete(copy.SystemPath);
                    File.Delete(copy.UsersPath);
                    // Preserve the originals if restoring them failed.
                    if (!Directory.EnumerateFileSystemEntries(staging).Any())
                        Directory.Delete(staging);
                }
            }
        }

        private static void InstallTestingFiles(Session copy, Session target, bool reset, Action reload)
        {
            // Only replace the database files. Leave Store and other content alone.
            Directory.CreateDirectory(target.Root);
            var undo = new Stack<Action>();
            void Install(string staged, string destination)
            {
                if (reset && File.Exists(destination))
                {
                    string previous = staged + ".previous";
                    File.Replace(staged, destination, previous);
                    undo.Push(() => File.Move(previous, destination, true));
                }
                else
                {
                    File.Move(staged, destination);
                    undo.Push(() => File.Delete(destination));
                }
            }

            try
            {
                if (File.Exists(copy.UsersPath))
                    Install(copy.UsersPath, target.UsersPath);
                Install(copy.SystemPath, target.SystemPath);
                reload?.Invoke();
            }
            catch
            {
                while (undo.TryPop(out var restore))
                    restore();
                throw;
            }

            File.Delete(copy.SystemPath + ".previous");
            File.Delete(copy.UsersPath + ".previous");
        }
    }
}
