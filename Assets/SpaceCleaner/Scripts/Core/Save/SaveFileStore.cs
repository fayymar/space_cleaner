using System;
using System.IO;
using System.Text;

namespace SpaceCleaner.Core
{
    public enum SaveLoadSource
    {
        /// <summary>No save exists: start a new game.</summary>
        None = 0,
        Main = 1,

        /// <summary>The main file was damaged; the previous save (backup) was used.</summary>
        Backup = 2,

        /// <summary>Both files exist but neither could be read.</summary>
        Corrupt = 3,
    }

    /// <summary>
    /// Writes saves atomically: the new data goes to a temporary file first, then replaces
    /// the main file while the previous main file becomes the backup. A crash in the middle
    /// leaves either the old or the new save intact, never a half-written one.
    /// </summary>
    public sealed class SaveFileStore
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public SaveFileStore(string mainPath)
        {
            if (string.IsNullOrEmpty(mainPath))
            {
                throw new ArgumentException("Path is required.", nameof(mainPath));
            }

            MainPath = mainPath;
        }

        public string MainPath { get; }
        public string BackupPath => MainPath + ".bak";
        public string TempPath => MainPath + ".tmp";

        public bool HasAnySave => File.Exists(MainPath) || File.Exists(BackupPath);

        public void Save(SaveData data)
        {
            string text = SaveSerializer.Serialize(data);
            string dir = Path.GetDirectoryName(Path.GetFullPath(MainPath));
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var stream = new FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Utf8NoBom.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }

            if (File.Exists(MainPath))
            {
                // Only keep the current main as backup if it is itself readable;
                // otherwise we would overwrite a good backup with a broken file.
                if (IsReadable(MainPath))
                {
                    File.Replace(TempPath, MainPath, BackupPath, true);
                }
                else
                {
                    File.Delete(MainPath);
                    File.Move(TempPath, MainPath);
                }
            }
            else
            {
                File.Move(TempPath, MainPath);
            }
        }

        public SaveLoadSource TryLoad(out SaveData data, out string error)
        {
            data = null;
            error = null;
            bool mainExists = File.Exists(MainPath);
            bool backupExists = File.Exists(BackupPath);
            if (!mainExists && !backupExists)
            {
                return SaveLoadSource.None;
            }

            string mainError = null;
            if (mainExists && TryRead(MainPath, out data, out mainError))
            {
                return SaveLoadSource.Main;
            }

            string backupError = null;
            if (backupExists && TryRead(BackupPath, out data, out backupError))
            {
                error = "Main save unreadable (" + (mainError ?? "missing") + "); loaded backup.";
                return SaveLoadSource.Backup;
            }

            data = null;
            error = "Main: " + (mainError ?? "missing") + " Backup: " + (backupError ?? "missing");
            return SaveLoadSource.Corrupt;
        }

        public void DeleteAll()
        {
            foreach (string p in new[] { MainPath, BackupPath, TempPath })
            {
                if (File.Exists(p))
                {
                    File.Delete(p);
                }
            }
        }

        private static bool IsReadable(string path) => TryRead(path, out _, out _);

        private static bool TryRead(string path, out SaveData data, out string error)
        {
            try
            {
                string text = File.ReadAllText(path, Utf8NoBom);
                return SaveSerializer.TryDeserialize(text, out data, out error);
            }
            catch (IOException e)
            {
                data = null;
                error = e.Message;
                return false;
            }
            catch (UnauthorizedAccessException e)
            {
                data = null;
                error = e.Message;
                return false;
            }
        }
    }
}
