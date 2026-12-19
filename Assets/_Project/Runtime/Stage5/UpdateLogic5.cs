using System;
using System.Collections.Generic;
using System.IO;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// Pure update-check logic (b23): version parsing/comparison,
    /// GitHub Release asset selection, download-URL allow-listing and
    /// download verification. No UnityEngine, no IO, no network - the
    /// network/UI shell is UpdateService5, and everything decidable
    /// without a socket is decided (and EditMode-tested) here.
    ///
    /// Version shape everywhere: major.minor.patch_bBUILD, e.g.
    /// 0.5.0_b23 (Application.version, installer file name). The git
    /// tag for the same build is v0.5.0-b23. A version with no build
    /// suffix parses as build 0, so a pre-b23 build reporting plain
    /// "0.5.0" still compares older than 0.5.0_b23.
    /// </summary>
    public struct GameVersion5 : IComparable<GameVersion5>
    {
        public int Major;
        public int Minor;
        public int Patch;
        public int Build;

        public GameVersion5(int major, int minor, int patch, int build)
        {
            Major = major; Minor = minor; Patch = patch; Build = build;
        }

        public int CompareTo(GameVersion5 other)
        {
            int c = Major.CompareTo(other.Major);
            if (c != 0) return c;
            c = Minor.CompareTo(other.Minor);
            if (c != 0) return c;
            c = Patch.CompareTo(other.Patch);
            if (c != 0) return c;
            return Build.CompareTo(other.Build);
        }

        public override string ToString()
        {
            return Major + "." + Minor + "." + Patch + "_b" + Build;
        }

        public string ToTag()
        {
            return "v" + Major + "." + Minor + "." + Patch + "-b" + Build;
        }
    }

    public enum UpdateOutcome5
    {
        UpToDate,
        UpdateAvailable,
        NoRelease,       // 404: repo has no published release yet
        RateLimited,     // 403/429 from the unauthenticated API
        NetworkError,    // DNS/TLS/timeout/5xx - retryable
        BadResponse,     // 200 but unparseable tag / shape
        NoInstallerAsset // release exists, no acceptable Setup.exe
    }

    /// <summary>One release asset as the API describes it, already
    /// lifted out of the JSON DTO so this file stays Unity-free.</summary>
    public sealed class ReleaseAsset5
    {
        public string Name = "";
        public string DownloadUrl = "";
        public long Size;
        public string Digest = ""; // "sha256:<hex>" or "" when absent
        public string State = "";  // API asset state, "uploaded" when ready
    }

    public sealed class UpdateEvaluation5
    {
        public UpdateOutcome5 Outcome;
        public GameVersion5 Latest;
        public bool HasLatest;
        public ReleaseAsset5 Asset; // set only for UpdateAvailable
    }

    public static class UpdateLogic5
    {
        public const string RepoOwner = "yes458";
        public const string RepoName = "Dockyard5v5";
        public const string LatestReleaseApiUrl =
            "https://api.github.com/repos/" + RepoOwner + "/" + RepoName +
            "/releases/latest";
        public const string DownloadUrlPrefix =
            "https://github.com/" + RepoOwner + "/" + RepoName +
            "/releases/download/";
        /// <summary>Hard ceiling for an installer we are willing to
        /// download and run. The real one is ~100 MB; 2 GiB leaves
        /// years of growth while still refusing absurd assets.</summary>
        public const long MaxInstallerBytes = 2L * 1024 * 1024 * 1024;

        // ---- version parsing ------------------------------------------

        /// <summary>Accepts: optional v/V, 2-3 numeric core parts,
        /// optional build suffix _bN / -bN. Rejects everything else
        /// (prerelease words, signs, spaces inside, huge numbers) so a
        /// malformed tag can never compare as "newer".</summary>
        public static bool TryParseVersion(string text,
            out GameVersion5 version)
        {
            version = new GameVersion5(0, 0, 0, 0);
            if (string.IsNullOrEmpty(text)) return false;
            string s = text.Trim();
            if (s.Length == 0 || s.Length > 32) return false;
            if (s[0] == 'v' || s[0] == 'V') s = s.Substring(1);
            if (s.Length == 0) return false;

            int build = 0;
            int sep = -1;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '_' || s[i] == '-')
                {
                    if (sep >= 0) return false; // second separator
                    sep = i;
                }
            }
            string core = s;
            if (sep >= 0)
            {
                core = s.Substring(0, sep);
                string suffix = s.Substring(sep + 1);
                if (suffix.Length < 2 ||
                    (suffix[0] != 'b' && suffix[0] != 'B'))
                    return false;
                if (!TryParsePart(suffix.Substring(1), out build))
                    return false;
            }
            string[] parts = core.Split('.');
            if (parts.Length < 2 || parts.Length > 3) return false;
            int major, minor, patch = 0;
            if (!TryParsePart(parts[0], out major)) return false;
            if (!TryParsePart(parts[1], out minor)) return false;
            if (parts.Length == 3 && !TryParsePart(parts[2], out patch))
                return false;
            version = new GameVersion5(major, minor, patch, build);
            return true;
        }

        private static bool TryParsePart(string text, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 6)
                return false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch < '0' || ch > '9') return false;
                value = value * 10 + (ch - '0');
            }
            return true;
        }

        public static string ExpectedAssetName(GameVersion5 version)
        {
            return "Dockyard5v5-" + version + "-Setup.exe";
        }

        // ---- asset / URL validation ------------------------------------

        /// <summary>File name we are willing to write to disk and
        /// execute: exact installer shape, safe charset, no path
        /// separators, no traversal, no hidden double extensions.</summary>
        public static bool IsSafeAssetName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 96)
                return false;
            if (!name.StartsWith("Dockyard5v5-", StringComparison.Ordinal))
                return false;
            if (!name.EndsWith("-Setup.exe", StringComparison.Ordinal))
                return false;
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                bool ok = (ch >= 'a' && ch <= 'z') ||
                          (ch >= 'A' && ch <= 'Z') ||
                          (ch >= '0' && ch <= '9') ||
                          ch == '.' || ch == '_' || ch == '-';
                if (!ok) return false;
            }
            if (name.Contains("..")) return false;
            // The version segment between prefix and suffix must parse
            // and round-trip, so "Dockyard5v5-junk-Setup.exe" and
            // "Dockyard5v5-0.5.0_b23.exe-Setup.exe" both fail.
            string middle = name.Substring("Dockyard5v5-".Length,
                name.Length - "Dockyard5v5-".Length - "-Setup.exe".Length);
            GameVersion5 parsed;
            return TryParseVersion(middle, out parsed) &&
                   ExpectedAssetName(parsed) == name;
        }

        /// <summary>The only download URLs ever followed:
        /// https://github.com/yes458/Dockyard5v5/releases/download/
        /// &lt;tag-of-this-version&gt;/&lt;exact asset name&gt;
        /// No query, fragment, percent-encoding, backslash or extra
        /// path segment - anything clever is refused, not normalized.</summary>
        public static bool IsAllowedDownloadUrl(string url,
            GameVersion5 version, string assetName)
        {
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(assetName))
                return false;
            if (!url.StartsWith(DownloadUrlPrefix, StringComparison.Ordinal))
                return false;
            string rest = url.Substring(DownloadUrlPrefix.Length);
            string expected = version.ToTag() + "/" + assetName;
            return rest == expected;
        }

        /// <summary>GitHub redirects release downloads to its asset
        /// storage; UnityWebRequest follows redirects internally and
        /// cannot veto a hop. What can be checked is the final URL
        /// after the download: it must still be HTTPS on github.com
        /// or a githubusercontent.com host, never a downgrade or a
        /// third-party host. Checked before verification/launch, so
        /// a redirected-to-elsewhere file is deleted, not run.</summary>
        public static bool IsAllowedFinalDownloadUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            if (!url.StartsWith("https://", StringComparison.Ordinal))
                return false;
            string rest = url.Substring("https://".Length);
            int slash = rest.IndexOf('/');
            string host = slash >= 0 ? rest.Substring(0, slash) : rest;
            int colon = host.IndexOf(':');
            if (colon >= 0) host = host.Substring(0, colon);
            host = host.ToLowerInvariant();
            return host == "github.com" ||
                   host.EndsWith(".githubusercontent.com",
                       StringComparison.Ordinal);
        }

        /// <summary>Normalize an API digest ("sha256:&lt;hex&gt;") to
        /// lowercase hex, or "" when absent/malformed. A malformed
        /// digest is treated as absent for display, but selection
        /// refuses an asset whose digest is present-yet-malformed
        /// (see SelectInstallerAsset) - silently ignoring a broken
        /// integrity field is how tampered downloads slip through.</summary>
        public static string NormalizeDigest(string digest)
        {
            if (string.IsNullOrEmpty(digest)) return "";
            string d = digest.Trim();
            if (!d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                return "";
            string hex = d.Substring("sha256:".Length).Trim().ToLowerInvariant();
            if (hex.Length != 64) return "";
            for (int i = 0; i < hex.Length; i++)
            {
                char ch = hex[i];
                bool ok = (ch >= '0' && ch <= '9') ||
                          (ch >= 'a' && ch <= 'f');
                if (!ok) return "";
            }
            return hex;
        }

        /// <summary>Pick the one installer asset for this release
        /// version, or null. Exact expected name only - a release
        /// carrying some other Setup.exe is a publishing mistake and
        /// must surface as NoInstallerAsset, not a guess.</summary>
        public static ReleaseAsset5 SelectInstallerAsset(
            IList<ReleaseAsset5> assets, GameVersion5 version)
        {
            if (assets == null) return null;
            string expected = ExpectedAssetName(version);
            ReleaseAsset5 found = null;
            for (int i = 0; i < assets.Count; i++)
            {
                ReleaseAsset5 a = assets[i];
                if (a == null || a.Name != expected) continue;
                if (found != null) return null; // duplicate: refuse
                found = a;
                if (!IsSafeAssetName(a.Name)) return null;
                if (!IsAllowedDownloadUrl(a.DownloadUrl, version, a.Name))
                    return null;
                if (a.Size <= 0 || a.Size > MaxInstallerBytes)
                    return null;
                if (!string.IsNullOrEmpty(a.Digest) &&
                    NormalizeDigest(a.Digest).Length == 0)
                    return null;
                if (!string.IsNullOrEmpty(a.State) &&
                    a.State != "uploaded")
                    return null; // still uploading / failed upload
            }
            return found;
        }

        // ---- whole-response evaluation ---------------------------------

        /// <summary>Map an HTTP status (0 = transport failure before
        /// any response) to an outcome for non-200 answers.</summary>
        public static UpdateOutcome5 ClassifyHttpStatus(long statusCode)
        {
            if (statusCode == 404) return UpdateOutcome5.NoRelease;
            if (statusCode == 403 || statusCode == 429)
                return UpdateOutcome5.RateLimited;
            return UpdateOutcome5.NetworkError;
        }

        /// <summary>Decide what a parsed latest-release response means
        /// for this build. Never downgrades: latest &lt;= current is
        /// UpToDate even if the release carries an installer.</summary>
        public static UpdateEvaluation5 Evaluate(string currentVersionText,
            string latestTag, IList<ReleaseAsset5> assets)
        {
            UpdateEvaluation5 result = new UpdateEvaluation5();
            GameVersion5 current, latest;
            if (!TryParseVersion(currentVersionText, out current))
            {
                result.Outcome = UpdateOutcome5.BadResponse;
                return result;
            }
            if (!TryParseVersion(latestTag, out latest))
            {
                result.Outcome = UpdateOutcome5.BadResponse;
                return result;
            }
            result.Latest = latest;
            result.HasLatest = true;
            if (latest.CompareTo(current) <= 0)
            {
                result.Outcome = UpdateOutcome5.UpToDate;
                return result;
            }
            ReleaseAsset5 asset = SelectInstallerAsset(assets, latest);
            if (asset == null)
            {
                result.Outcome = UpdateOutcome5.NoInstallerAsset;
                return result;
            }
            result.Asset = asset;
            result.Outcome = UpdateOutcome5.UpdateAvailable;
            return result;
        }

        // ---- download verification --------------------------------------

        public static int ProgressPercent(long downloaded, long total)
        {
            if (total <= 0) return 0;
            if (downloaded <= 0) return 0;
            if (downloaded >= total) return 100;
            return (int)(downloaded * 100L / total);
        }

        /// <summary>Final gate before the installer is launched: exact
        /// size match always; SHA256 match whenever the API gave a
        /// digest. actualSha256Hex may be "" only when no digest was
        /// expected.</summary>
        public static bool VerifyDownload(long actualSize,
            long expectedSize, string actualSha256Hex,
            string expectedDigest)
        {
            if (expectedSize <= 0 || actualSize != expectedSize)
                return false;
            string expected = NormalizeDigest(expectedDigest);
            if (expected.Length == 0)
                return string.IsNullOrEmpty(expectedDigest);
            if (string.IsNullOrEmpty(actualSha256Hex)) return false;
            return string.Equals(actualSha256Hex.Trim().ToLowerInvariant(),
                expected, StringComparison.Ordinal);
        }

        // ---- installer download directory ------------------------------
        // b25 fix for the b23->b24 in-game update failure: the
        // installer used to download under Application
        // .persistentDataPath, which on Windows is
        // %USERPROFILE%\AppData\LocalLow\<company>\<product>.
        // LocalLow carries a Low mandatory integrity label, and a
        // process started from a Low-labelled exe runs at Low
        // integrity: Inno Setup then cannot create its is-*.tmp
        // directory under the Medium-integrity %TEMP% (Error 5,
        // access denied) and could not write the Medium install
        // directory either. Redirecting TMP into LocalLow would not
        // fix the install-dir write, so the installer itself must
        // live at Medium integrity: %LOCALAPPDATA%\Dockyard5v5
        // \Updates. Sandbox/probe runs stay inside the sandbox.

        /// <summary>True when any path segment is LocalLow (the
        /// Low-integrity tree). Segment-exact, case-insensitive,
        /// either separator.</summary>
        public static bool IsLocalLowPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string[] segments = path.Split('\\', '/');
            for (int i = 0; i < segments.Length; i++)
                if (string.Equals(segments[i], "LocalLow",
                        StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>Where the downloaded installer may live so it
        /// can actually run: sandbox first (probes), then
        /// &lt;LocalApplicationData&gt;/Dockyard5v5/Updates
        /// (Medium integrity on Windows), then
        /// &lt;temp&gt;/Dockyard5v5/Updates, then a non-LocalLow
        /// save root. Every candidate is refused when it sits
        /// under LocalLow; when nothing safe remains this returns
        /// "" and the caller must fail the update instead of
        /// downloading an installer that cannot launch (review
        /// b25: the save-root fallback must never re-enter
        /// LocalLow).</summary>
        public static string ChooseUpdatesDirectory(string sandboxRoot,
            string localApplicationData, string saveRoot,
            string tempPath)
        {
            if (!string.IsNullOrEmpty(sandboxRoot))
                return Path.Combine(sandboxRoot, "Updates");
            if (IsUsableBase(localApplicationData))
                return Path.Combine(localApplicationData,
                    "Dockyard5v5", "Updates");
            if (IsUsableBase(tempPath))
                return Path.Combine(tempPath,
                    "Dockyard5v5", "Updates");
            if (IsUsableBase(saveRoot))
                return Path.Combine(saveRoot, "Updates");
            return "";
        }

        private static bool IsUsableBase(string path)
        {
            return !string.IsNullOrEmpty(path) &&
                   Path.IsPathRooted(path) &&
                   !IsLocalLowPath(path);
        }

        /// <summary>Path equality for the legacy-cleanup guard:
        /// separator- and case-insensitive, trailing separators
        /// ignored, so "C:\\A\\Updates\\" equals
        /// "c:/a/updates". Null/empty never equals anything.</summary>
        public static bool PathsEqual(string a, string b)
        {
            string na = NormalizePath(a);
            string nb = NormalizePath(b);
            return na.Length > 0 &&
                   string.Equals(na, nb,
                       StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string s = path.Trim().Replace('/', '\\');
            while (s.Length > 3 && s.EndsWith("\\",
                       StringComparison.Ordinal))
                s = s.Substring(0, s.Length - 1);
            return s;
        }

        /// <summary>Localization key for an outcome's status line.
        /// UpdateAvailable/Downloading carry a version/percent arg and
        /// are formatted by the UI; the rest are plain.</summary>
        public static string StatusKey(UpdateOutcome5 outcome)
        {
            switch (outcome)
            {
                case UpdateOutcome5.UpToDate: return "update.uptodate";
                case UpdateOutcome5.UpdateAvailable:
                    return "update.available";
                case UpdateOutcome5.NoRelease: return "update.no_release";
                case UpdateOutcome5.RateLimited:
                    return "update.rate_limited";
                case UpdateOutcome5.NoInstallerAsset:
                    return "update.no_installer";
                case UpdateOutcome5.BadResponse:
                    return "update.bad_response";
                default: return "update.network_error";
            }
        }
    }
}
