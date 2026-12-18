using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// A small rotating file log under persistentDataPath/Logs plus
    /// global exception capture. Design rules, in order: logging must
    /// never crash or hang the game (every write is guarded, one lock,
    /// append-and-close, no queue to deadlock on), an exception must
    /// leave a trace even when nobody is watching the console, and the
    /// files must stay bounded (512 KB per file, 4 files - project
    /// defaults, not measurements).
    ///
    /// Info/Warn/Error write the file only. They deliberately do not call
    /// Debug.Log, because Application.logMessageReceived feeds Unity's
    /// own warnings and exceptions back into this file and a logger that
    /// logs itself is a loop. Callers that want the console too say so
    /// themselves.
    ///
    /// Before Initialize, calls are no-ops, so pure logic and EditMode
    /// tests can call GameLog freely without writing anywhere.
    /// </summary>
    public static class GameLog
    {
        public const int MaxBytesPerFile = 512 * 1024;
        public const int MaxFiles = 4;
        public const string FileName = "game.log";

        private static readonly object Gate = new object();
        private static string _directory = "";
        private static bool _hooked;

        public static bool IsInitialized
        {
            get { return !string.IsNullOrEmpty(_directory); }
        }

        public static string LogDirectory
        {
            get
            {
                return IsInitialized
                    ? _directory
                    : Path.Combine(Application.persistentDataPath, "Logs");
            }
        }

        public static string CurrentFile
        {
            get { return Path.Combine(LogDirectory, FileName); }
        }

        /// <summary>directory null = persistentDataPath/Logs. Probes and
        /// tests pass an isolated directory. Safe to call again; hooks
        /// are installed once.</summary>
        public static void Initialize(string directory)
        {
            lock (Gate)
            {
                _directory = string.IsNullOrEmpty(directory)
                    ? Path.Combine(Application.persistentDataPath, "Logs")
                    : directory;
                try { Directory.CreateDirectory(_directory); }
                catch (Exception) { _directory = ""; return; }
                if (!_hooked)
                {
                    _hooked = true;
                    Application.logMessageReceived += OnUnityLog;
                    AppDomain.CurrentDomain.UnhandledException +=
                        OnUnhandledException;
                }
            }
            Info("boot", "log started, version " + Application.version +
                         ", unity " + Application.unityVersion);
        }

        /// <summary>Detach and stop writing. For tests that initialized
        /// into a temp directory and do not want the next test's
        /// warnings landing in it.</summary>
        public static void Shutdown()
        {
            lock (Gate)
            {
                if (_hooked)
                {
                    _hooked = false;
                    Application.logMessageReceived -= OnUnityLog;
                    AppDomain.CurrentDomain.UnhandledException -=
                        OnUnhandledException;
                }
                _directory = "";
            }
        }

        public static void Info(string tag, string message)
        {
            Write("INFO", tag, message);
        }

        public static void Warn(string tag, string message)
        {
            Write("WARN", tag, message);
        }

        public static void Error(string tag, string message)
        {
            Write("ERROR", tag, message);
        }

        public static void Exception(string tag, Exception exception)
        {
            if (exception == null) return;
            Write("ERROR", tag, exception.GetType().Name + ": " +
                                exception.Message + "\n" +
                                exception.StackTrace);
        }

        private static void OnUnityLog(string condition, string stackTrace,
            LogType type)
        {
            // Plain Debug.Log chatter stays in Unity's own player log;
            // this file is for what needs finding later.
            if (type == LogType.Log) return;
            string level = type == LogType.Warning ? "WARN" : "ERROR";
            Write(level, "unity", string.IsNullOrEmpty(stackTrace)
                ? condition : condition + "\n" + stackTrace);
        }

        private static void OnUnhandledException(object sender,
            UnhandledExceptionEventArgs args)
        {
            // Record and get out of the way: never try to keep a dying
            // process alive, never show UI from here.
            Exception e = args.ExceptionObject as Exception;
            if (e != null) Exception("unhandled", e);
            else Error("unhandled", Convert.ToString(args.ExceptionObject));
        }

        private static void Write(string level, string tag, string message)
        {
            if (!IsInitialized) return;
            lock (Gate)
            {
                if (!IsInitialized) return;
                try
                {
                    RotateIfNeeded();
                    StringBuilder line = new StringBuilder(160);
                    line.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
                    line.Append(' ').Append(level);
                    line.Append(" [").Append(tag ?? "-").Append("] ");
                    line.Append(message ?? "");
                    line.Append('\n');
                    File.AppendAllText(CurrentFile, line.ToString(),
                        Encoding.UTF8);
                }
                catch (Exception)
                {
                    // A full disk or a locked file must not take the game
                    // with it. The next write tries again.
                }
            }
        }

        private static void RotateIfNeeded()
        {
            string current = CurrentFile;
            if (!File.Exists(current)) return;
            if (new FileInfo(current).Length < MaxBytesPerFile) return;
            // game.log.3 falls off the end, everything else shifts up.
            for (int i = MaxFiles - 1; i >= 1; i--)
            {
                string from = i == 1 ? current : current + "." + (i - 1);
                string to = current + "." + i;
                if (!File.Exists(from)) continue;
                if (File.Exists(to)) File.Delete(to);
                File.Move(from, to);
            }
        }
    }
}
