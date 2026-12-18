using System;
using System.IO;
using UnityEngine;

namespace FpsTraining.Stage5
{
    public enum SaveLoadStatus
    {
        /// <summary>No file yet. The caller holds fresh defaults; this is
        /// also the only status that means "new save" for first-run.</summary>
        Missing = 0,
        Loaded = 1,
        /// <summary>An older schema was read and migrated in memory.</summary>
        Migrated = 2,
        /// <summary>Unreadable / invalid. The original was backed up and
        /// the caller holds defaults; nothing was overwritten.</summary>
        CorruptBackedUp = 3,
        /// <summary>Written by a newer build. Backed up, defaults in
        /// memory, original left alone so the newer build still works.</summary>
        NewerVersion = 4
    }

    /// <summary>
    /// The one disk discipline for stage-5 files, same rules MatchSave
    /// and SessionHistory already follow: write a temp file then replace,
    /// so a crash mid-write leaves the old file whole; a corrupt file is
    /// copied to .corrupt.bak and reported, never silently overwritten.
    /// Every path is a parameter - production passes persistentDataPath,
    /// tests and probes pass an isolated directory, and nothing here can
    /// touch a human save by accident because it does not know one.
    /// </summary>
    public static class SaveStore
    {
        public const string CorruptSuffix = ".corrupt.bak";
        public const string TempSuffix = ".tmp";

        public static string DefaultDirectory
        {
            get { return Application.persistentDataPath; }
        }

        /// <summary>The human save root. Probes and batch runs must
        /// never resolve to it - that is the accident stage 4 already
        /// had once, so isolation is a checkable API, not a convention.</summary>
        public static string HumanRoot
        {
            get { return Application.persistentDataPath; }
        }

        /// <summary>True when path is set, absolute-or-resolvable, and
        /// neither the human root nor inside it.</summary>
        public static bool IsIsolatedFromHuman(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string candidate = Normalize(path);
            string human = Normalize(HumanRoot);
            if (candidate.Length == 0 || human.Length == 0) return false;
            if (string.Equals(candidate, human,
                    StringComparison.OrdinalIgnoreCase))
                return false;
            return !candidate.StartsWith(human + "/",
                StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The probe/batch entry gate (5-0): call this BEFORE starting,
        /// with the sandbox root from the command line or test setup.
        /// No sandbox, or a sandbox that is really the human root,
        /// returns false and the caller must refuse to start - not
        /// throw halfway through a human flow, and never fall back to
        /// persistentDataPath. On success root is the directory every
        /// save, log and probe output of that run must live under.
        /// </summary>
        public static bool TryResolveSandboxRoot(string sandboxPath,
            out string root, out string error)
        {
            root = "";
            if (string.IsNullOrEmpty(sandboxPath))
            {
                error = "probe/batch run without a sandbox save path; " +
                        "refusing to start";
                return false;
            }
            if (!IsIsolatedFromHuman(sandboxPath))
            {
                error = "sandbox path '" + sandboxPath +
                        "' is the human save root or inside it; " +
                        "refusing to start";
                return false;
            }
            try
            {
                root = Path.GetFullPath(sandboxPath);
                Directory.CreateDirectory(root);
            }
            catch (Exception e)
            {
                error = "sandbox path unusable: " + e.Message;
                root = "";
                return false;
            }
            error = "";
            return true;
        }

        private static string Normalize(string path)
        {
            try
            {
                return Path.GetFullPath(path)
                    .Replace('\\', '/').TrimEnd('/');
            }
            catch (Exception)
            {
                return "";
            }
        }

        public static bool WriteAtomic(string path, string contents,
            out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(path))
            {
                error = "no path";
                return false;
            }
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);
                string temp = path + TempSuffix;
                File.WriteAllText(temp, contents ?? "");
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
                return true;
            }
            catch (Exception e)
            {
                error = e.Message;
                GameLog.Error("save", "write failed for " + path + ": " +
                                      e.Message);
                return false;
            }
        }

        /// <summary>Null when missing; error set only on a real IO
        /// failure, so "no file" and "disk said no" stay distinct.</summary>
        public static string ReadText(string path, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return null;
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception e)
            {
                error = e.Message;
                return null;
            }
        }

        /// <summary>Copy the bad file aside. Returns the backup path, or
        /// "" when even the copy failed (the caller still falls back).</summary>
        public static string BackupCorrupt(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return "";
            string backup = path + CorruptSuffix;
            try
            {
                File.Copy(path, backup, true);
                return backup;
            }
            catch (Exception e)
            {
                GameLog.Error("save", "could not back up " + path + ": " +
                                      e.Message);
                return "";
            }
        }

        /// <summary>Cheap shape check before JsonUtility, which is happy
        /// to turn some garbage into a default object and call it a day.
        /// A save must at least be one JSON object.</summary>
        public static bool LooksLikeJsonObject(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            int first = 0;
            while (first < json.Length && char.IsWhiteSpace(json[first]))
                first++;
            int last = json.Length - 1;
            while (last > first && char.IsWhiteSpace(json[last]))
                last--;
            return first < json.Length && json[first] == '{' &&
                   last > first && json[last] == '}';
        }
    }
}
