using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;

namespace FpsTraining.Stage5
{
    public enum UpdateState5
    {
        Idle,
        Checking,
        UpToDate,
        Available,
        Downloading,
        Verifying,
        Launching,
        Failed
    }

    /// <summary>
    /// Network + filesystem shell for the update button (b23). All
    /// decisions live in UpdateLogic5; this class only moves bytes:
    /// GET the GitHub latest-release JSON, and - only when the user
    /// clicks update - download the installer to
    /// %LOCALAPPDATA%/Dockyard5v5/Updates/*.part (Medium integrity;
    /// the save root is LocalLow/Low and an installer started from
    /// there cannot write %TEMP% - see UpdateLogic5
    /// .ChooseUpdatesDirectory), verify size (+SHA256 when the
    /// API gave a digest), rename, launch it and quit so the
    /// installer can replace the game files. Nothing downloads or
    /// installs on its own; the automatic check on entering the main
    /// menu is a single small GET that only updates the status line.
    /// </summary>
    public sealed class UpdateService5
    {
        private readonly MonoBehaviour _host;
        private readonly Action _beforeQuit;
        private UnityWebRequest _request;
        private Coroutine _job;
        private bool _autoChecked;
        private bool _cancelRequested;
        private float _lastCheckAt = -100f;
        public bool LastCheckWasManual { get; private set; }

        public UpdateState5 State { get; private set; }
        public UpdateOutcome5 FailedOutcome { get; private set; }
        public string FailKeyOverride { get; private set; }
        public GameVersion5 LatestVersion { get; private set; }
        public bool HasLatestVersion { get; private set; }
        public long InstallerBytes { get; private set; }
        public int DownloadPercent { get; private set; }
        public event Action Changed;

        private ReleaseAsset5 _asset;
        private string _downloadedPath = "";

        public UpdateService5(MonoBehaviour host, Action beforeQuit)
        {
            _host = host;
            _beforeQuit = beforeQuit;
            State = UpdateState5.Idle;
            FailKeyOverride = "";
        }

        private void SetState(UpdateState5 state)
        {
            State = state;
            Action handler = Changed;
            if (handler == null) return;
            try { handler(); }
            catch (Exception e) { GameLog.Exception("update", e); }
        }

        /// <summary>True when the last failure happened during
        /// download/verify/launch, so the button retries the update
        /// itself instead of re-checking.</summary>
        public bool DownloadFailed { get; private set; }

        private void Fail(UpdateOutcome5 outcome, string keyOverride)
        {
            Fail(outcome, keyOverride, false);
        }

        private void Fail(UpdateOutcome5 outcome, string keyOverride,
            bool downloadFailed)
        {
            DownloadFailed = downloadFailed;
            FailedOutcome = outcome;
            FailKeyOverride = keyOverride ?? "";
            SetState(UpdateState5.Failed);
        }

        /// <summary>Once per session, when the main menu first shows.
        /// Skipped in probe/sandbox runs so acceptance probes never
        /// touch the network or the human's rate limit.</summary>
        public void AutoCheckOnce()
        {
            if (_autoChecked) return;
            _autoChecked = true;
            CleanupUpdates();
            if (!string.IsNullOrEmpty(Stage5App.SandboxRoot) ||
                ProbeArgs5.AnyProbeRun())
                return;
            Check(false);
        }

        public void Check() { Check(true); }

        private void Check(bool manual)
        {
            if (State == UpdateState5.Checking ||
                State == UpdateState5.Downloading ||
                State == UpdateState5.Verifying ||
                State == UpdateState5.Launching)
                return;
            if (ApplyForcedProbeState()) return;
            if (!string.IsNullOrEmpty(Stage5App.SandboxRoot))
                return; // probes never touch the real network
            LastCheckWasManual = manual;
            // Manual spam guard: the unauthenticated GitHub API is
            // 60 requests/hour per IP (shared on campus NATs).
            if (Time.realtimeSinceStartup - _lastCheckAt < 5f) return;
            _lastCheckAt = Time.realtimeSinceStartup;
            _job = _host.StartCoroutine(CheckRoutine());
        }

        private IEnumerator CheckRoutine()
        {
            SetState(UpdateState5.Checking);
            using (UnityWebRequest req =
                   UnityWebRequest.Get(UpdateLogic5.LatestReleaseApiUrl))
            {
                req.timeout = 15;
                req.SetRequestHeader("User-Agent",
                    "Dockyard5v5/" + Application.version);
                req.SetRequestHeader("Accept",
                    "application/vnd.github+json");
                req.SetRequestHeader("X-GitHub-Api-Version",
                    "2022-11-28");
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success)
                {
                    long code = req.responseCode;
                    GameLog.Warn("update", "check failed http=" + code +
                        " result=" + req.result + " error=" + req.error);
                    // 403 is only "rate limited" when GitHub says the
                    // quota is actually exhausted; other 403s are a
                    // plain reachability failure to the player.
                    string remaining =
                        req.GetResponseHeader("X-RateLimit-Remaining");
                    if (code == 403 && remaining != "0")
                        Fail(UpdateOutcome5.NetworkError, "");
                    else
                        Fail(UpdateLogic5.ClassifyHttpStatus(code), "");
                    yield break;
                }
                ReleaseDto dto = null;
                try
                {
                    dto = JsonUtility.FromJson<ReleaseDto>(
                        req.downloadHandler.text);
                }
                catch (Exception e)
                {
                    GameLog.Warn("update", "release JSON parse: " +
                        e.Message);
                }
                if (dto == null || string.IsNullOrEmpty(dto.tag_name))
                {
                    Fail(UpdateOutcome5.BadResponse, "");
                    yield break;
                }
                List<ReleaseAsset5> assets = new List<ReleaseAsset5>();
                if (dto.assets != null)
                {
                    for (int i = 0; i < dto.assets.Length; i++)
                    {
                        AssetDto a = dto.assets[i];
                        if (a == null) continue;
                        assets.Add(new ReleaseAsset5
                        {
                            Name = a.name ?? "",
                            DownloadUrl = a.browser_download_url ?? "",
                            Size = a.size,
                            Digest = a.digest ?? "",
                            State = a.state ?? ""
                        });
                    }
                }
                UpdateEvaluation5 eval = UpdateLogic5.Evaluate(
                    Application.version, dto.tag_name, assets);
                GameLog.Info("update", "check current=" +
                    Application.version + " latestTag=" + dto.tag_name +
                    " outcome=" + eval.Outcome);
                if (eval.HasLatest)
                {
                    LatestVersion = eval.Latest;
                    HasLatestVersion = true;
                }
                switch (eval.Outcome)
                {
                    case UpdateOutcome5.UpToDate:
                        _asset = null;
                        SetState(UpdateState5.UpToDate);
                        break;
                    case UpdateOutcome5.UpdateAvailable:
                        _asset = eval.Asset;
                        InstallerBytes = eval.Asset.Size;
                        SetState(UpdateState5.Available);
                        break;
                    default:
                        Fail(eval.Outcome, "");
                        break;
                }
            }
        }

        /// <summary>User clicked "update to X". Reuses an already
        /// downloaded+verified installer when present (e.g. the
        /// launch failed last time), otherwise downloads first.</summary>
        public void StartUpdate()
        {
            if (_asset == null) return;
            if (State != UpdateState5.Available &&
                !(State == UpdateState5.Failed && DownloadFailed))
                return;
            if (ApplyForcedProbeState()) return;
            if (Application.isEditor)
            {
                // Never download/launch an installer from the editor;
                // it would overwrite the real install mid-development.
                Fail(UpdateOutcome5.BadResponse, "update.launch_failed");
                return;
            }
            string dir;
            try { dir = UpdatesDirectory(); }
            catch (Exception e)
            {
                GameLog.Exception("update", e);
                Fail(UpdateOutcome5.NetworkError,
                    "update.save_failed", true);
                return;
            }
            try
            {
                DriveInfo drive = new DriveInfo(
                    Path.GetPathRoot(dir));
                if (drive.AvailableFreeSpace <
                    _asset.Size + _asset.Size / 5)
                {
                    Fail(UpdateOutcome5.NetworkError,
                        "update.save_failed", true);
                    return;
                }
            }
            catch (Exception) { /* space check is best-effort */ }
            // Local file name is built from the parsed version, not
            // trusted from the server (selection already required
            // asset.Name to equal exactly this).
            string finalPath = Path.GetFullPath(Path.Combine(dir,
                UpdateLogic5.ExpectedAssetName(LatestVersion)));
            if (!finalPath.StartsWith(
                    Path.GetFullPath(dir) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            {
                Fail(UpdateOutcome5.BadResponse, "update.save_failed", true);
                return;
            }
            if (File.Exists(finalPath) &&
                VerifyFile(finalPath, _asset))
            {
                _downloadedPath = finalPath;
                LaunchInstaller();
                return;
            }
            _cancelRequested = false;
            _job = _host.StartCoroutine(DownloadRoutine(finalPath));
        }

        public void CancelDownload()
        {
            if (State != UpdateState5.Downloading) return;
            _cancelRequested = true;
            if (_request != null) _request.Abort();
            else
            {
                _cancelRequested = false;
                SetState(UpdateState5.Available);
            }
        }

        private static string UpdatesDirectory()
        {
            string dir = UpdateLogic5.ChooseUpdatesDirectory(
                Stage5App.SandboxRoot,
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                Stage5App.SaveRoot, Path.GetTempPath());
            if (string.IsNullOrEmpty(dir))
                throw new IOException(
                    "no non-LocalLow updates directory available");
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>Pre-b25 download location under the save root
        /// (LocalLow). Installers left there can never launch
        /// successfully (Low integrity), so cleanup removes them
        /// and the next update re-downloads to the new location.</summary>
        private static string LegacyUpdatesDirectory()
        {
            if (!string.IsNullOrEmpty(Stage5App.SandboxRoot))
                return "";
            return Path.Combine(Stage5App.SaveRoot, "Updates");
        }

        private IEnumerator DownloadRoutine(string finalPath)
        {
            string partPath = finalPath + ".part";
            DownloadPercent = 0;
            SetState(UpdateState5.Downloading);
            try
            {
                if (File.Exists(partPath)) File.Delete(partPath);
            }
            catch (Exception e) { GameLog.Exception("update", e); }

            using (UnityWebRequest req =
                   UnityWebRequest.Get(_asset.DownloadUrl))
            {
                _request = req;
                req.downloadHandler = new DownloadHandlerFile(partPath)
                {
                    removeFileOnAbort = true
                };
                // No total timeout (100 MB on a slow line is legal);
                // a 30 s no-progress stall is the failure signal.
                req.timeout = 0;
                req.redirectLimit = 5;
                req.SetRequestHeader("User-Agent",
                    "Dockyard5v5/" + Application.version);
                UnityWebRequestAsyncOperation op = req.SendWebRequest();
                ulong lastBytes = 0;
                float lastProgressAt = Time.realtimeSinceStartup;
                bool stalled = false;
                while (!op.isDone)
                {
                    ulong got = req.downloadedBytes;
                    if ((long)got > _asset.Size)
                    {
                        // Server sending more than the API declared:
                        // stop writing to disk immediately.
                        GameLog.Warn("update",
                            "download exceeded declared size");
                        req.Abort();
                        _request = null;
                        TryDelete(partPath);
                        Fail(UpdateOutcome5.BadResponse,
                            "update.verify_failed", true);
                        yield break;
                    }
                    if (got != lastBytes)
                    {
                        lastBytes = got;
                        lastProgressAt = Time.realtimeSinceStartup;
                        int pct = UpdateLogic5.ProgressPercent(
                            (long)got, _asset.Size);
                        if (pct != DownloadPercent)
                        {
                            DownloadPercent = pct;
                            Action handler = Changed;
                            if (handler != null)
                            {
                                try { handler(); }
                                catch (Exception e)
                                {
                                    GameLog.Exception("update", e);
                                }
                            }
                        }
                    }
                    else if (Time.realtimeSinceStartup - lastProgressAt >
                             30f)
                    {
                        stalled = true;
                        req.Abort();
                        break;
                    }
                    yield return null;
                }
                string finalUrl = req.url;
                _request = null;
                if (!_cancelRequested &&
                    req.result == UnityWebRequest.Result.Success &&
                    !UpdateLogic5.IsAllowedFinalDownloadUrl(finalUrl))
                {
                    GameLog.Warn("update",
                        "download final URL refused: " + finalUrl);
                    TryDelete(partPath);
                    Fail(UpdateOutcome5.BadResponse,
                        "update.verify_failed", true);
                    yield break;
                }
                if (_cancelRequested)
                {
                    GameLog.Info("update", "download cancelled by user");
                    SetState(UpdateState5.Available);
                    yield break;
                }
                if (stalled || req.result != UnityWebRequest.Result.Success)
                {
                    GameLog.Warn("update", "download failed http=" +
                        req.responseCode + " result=" + req.result +
                        " stalled=" + stalled + " error=" + req.error);
                    TryDelete(partPath);
                    Fail(UpdateLogic5.ClassifyHttpStatus(
                        req.responseCode) == UpdateOutcome5.NoRelease
                        ? UpdateOutcome5.NetworkError
                        : UpdateLogic5.ClassifyHttpStatus(
                            req.responseCode), "", true);
                    yield break;
                }
            }

            DownloadPercent = 100;
            SetState(UpdateState5.Verifying);
            yield return null; // let the status line paint
            if (!VerifyFile(partPath, _asset))
            {
                GameLog.Warn("update",
                    "download verification failed for " + _asset.Name);
                TryDelete(partPath);
                Fail(UpdateOutcome5.BadResponse, "update.verify_failed", true);
                yield break;
            }
            try
            {
                if (File.Exists(finalPath)) File.Delete(finalPath);
                File.Move(partPath, finalPath);
            }
            catch (Exception e)
            {
                GameLog.Exception("update", e);
                Fail(UpdateOutcome5.NetworkError, "update.save_failed", true);
                yield break;
            }
            _downloadedPath = finalPath;
            LaunchInstaller();
        }

        private static bool VerifyFile(string path, ReleaseAsset5 asset)
        {
            try
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists) return false;
                string sha = "";
                if (UpdateLogic5.NormalizeDigest(asset.Digest).Length > 0)
                {
                    using (FileStream stream = File.OpenRead(path))
                    using (SHA256 hash = SHA256.Create())
                    {
                        byte[] digest = hash.ComputeHash(stream);
                        sha = BitConverter.ToString(digest)
                            .Replace("-", "").ToLowerInvariant();
                    }
                }
                return UpdateLogic5.VerifyDownload(info.Length,
                    asset.Size, sha, asset.Digest);
            }
            catch (Exception e)
            {
                GameLog.Exception("update", e);
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception) { /* next attempt overwrites */ }
        }

        /// <summary>Hand over to the installer and quit. The
        /// installer (same AppId, CloseApplications=yes) replaces the
        /// game in place; the save root is outside the install dir
        /// and is not touched. Interactive wizard on purpose: the
        /// user sees and confirms the install.</summary>
        private void LaunchInstaller()
        {
            SetState(UpdateState5.Launching);
            try { if (_beforeQuit != null) _beforeQuit(); }
            catch (Exception e) { GameLog.Exception("update", e); }
            try
            {
                Process.Start(new ProcessStartInfo(_downloadedPath)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(
                        _downloadedPath)
                });
            }
            catch (Exception e)
            {
                GameLog.Exception("update", e);
                Fail(UpdateOutcome5.NetworkError, "update.launch_failed", true);
                return;
            }
            GameLog.Info("update", "installer launched: " +
                _downloadedPath + " (localLow=" +
                UpdateLogic5.IsLocalLowPath(_downloadedPath) +
                "); quitting");
            Application.Quit();
        }

        /// <summary>Remove stale .part files and installers at or
        /// below the current version, so Updates/ does not grow
        /// forever. Best-effort, never throws into the menu.</summary>
        private void CleanupUpdates()
        {
            CleanupLegacyUpdates();
            try
            {
                string dir = UpdateLogic5.ChooseUpdatesDirectory(
                    Stage5App.SandboxRoot,
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    Stage5App.SaveRoot, Path.GetTempPath());
                if (string.IsNullOrEmpty(dir) ||
                    !Directory.Exists(dir)) return;
                GameVersion5 current;
                bool haveCurrent = UpdateLogic5.TryParseVersion(
                    Application.version, out current);
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    if (name.EndsWith(".part",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        TryDelete(files[i]);
                        continue;
                    }
                    if (!haveCurrent ||
                        !UpdateLogic5.IsSafeAssetName(name))
                        continue;
                    string middle = name.Substring(
                        "Dockyard5v5-".Length,
                        name.Length - "Dockyard5v5-".Length -
                        "-Setup.exe".Length);
                    GameVersion5 v;
                    if (UpdateLogic5.TryParseVersion(middle, out v) &&
                        v.CompareTo(current) <= 0)
                        TryDelete(files[i]);
                }
            }
            catch (Exception e) { GameLog.Exception("update", e); }
        }

        /// <summary>Delete every installer/.part the pre-b25 build
        /// left in the LocalLow Updates folder, whatever its
        /// version: launched from there it runs at Low integrity
        /// and Inno Setup dies creating its temp directory, so
        /// keeping it only invites a repeat of the b24 failure.
        /// Only exact Dockyard5v5-*-Setup.exe names (and their
        /// .part) are touched. Best-effort, never throws.</summary>
        private void CleanupLegacyUpdates()
        {
            try
            {
                string dir = LegacyUpdatesDirectory();
                if (string.IsNullOrEmpty(dir) ||
                    !Directory.Exists(dir))
                    return;
                // Never self-delete: if the chosen directory ever
                // resolves to the legacy one, the normal cleanup
                // rules own it (review b25).
                string chosen = UpdateLogic5.ChooseUpdatesDirectory(
                    Stage5App.SandboxRoot,
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    Stage5App.SaveRoot, Path.GetTempPath());
                if (UpdateLogic5.PathsEqual(dir, chosen))
                    return;
                string[] files = Directory.GetFiles(dir);
                int removed = 0;
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    string baseName = name.EndsWith(".part",
                        StringComparison.OrdinalIgnoreCase)
                        ? name.Substring(0, name.Length - 5) : name;
                    if (!UpdateLogic5.IsSafeAssetName(baseName))
                        continue;
                    TryDelete(files[i]);
                    if (!File.Exists(files[i])) removed++;
                }
                if (removed > 0)
                    GameLog.Info("update", "removed " + removed +
                        " legacy LocalLow installer file(s) from " +
                        dir);
            }
            catch (Exception e) { GameLog.Exception("update", e); }
        }

        // ---- probe seam -------------------------------------------------
        // Sandbox-only forced states so the menu capture probe can
        // photograph up-to-date / available / failed / downloading
        // without network and without touching the human save. In a
        // real run (no sandbox root) this is inert.

        public static string ForcedProbeState = "";

        private bool ApplyForcedProbeState()
        {
            if (string.IsNullOrEmpty(ForcedProbeState) ||
                string.IsNullOrEmpty(Stage5App.SandboxRoot))
                return false;
            GameVersion5 current;
            if (!UpdateLogic5.TryParseVersion(Application.version,
                    out current))
                current = new GameVersion5(0, 5, 0, 23);
            switch (ForcedProbeState)
            {
                case "uptodate":
                    LatestVersion = current;
                    HasLatestVersion = true;
                    SetState(UpdateState5.UpToDate);
                    return true;
                case "available":
                    LatestVersion = new GameVersion5(current.Major,
                        current.Minor, current.Patch, current.Build + 1);
                    HasLatestVersion = true;
                    InstallerBytes = 104857600;
                    _asset = new ReleaseAsset5
                    {
                        Name = UpdateLogic5.ExpectedAssetName(
                            LatestVersion),
                        DownloadUrl = "",
                        Size = InstallerBytes,
                        Digest = ""
                    };
                    SetState(UpdateState5.Available);
                    return true;
                case "downloading":
                    LatestVersion = new GameVersion5(current.Major,
                        current.Minor, current.Patch, current.Build + 1);
                    HasLatestVersion = true;
                    InstallerBytes = 104857600;
                    DownloadPercent = 42;
                    SetState(UpdateState5.Downloading);
                    return true;
                case "failed":
                    Fail(UpdateOutcome5.NetworkError, "");
                    return true;
                default:
                    return false;
            }
        }

        [Serializable]
        private sealed class ReleaseDto
        {
            public string tag_name;
            public AssetDto[] assets;
        }

        [Serializable]
        private sealed class AssetDto
        {
            public string name;
            public long size;
            public string browser_download_url;
            public string digest;
            public string state;
        }
    }
}
