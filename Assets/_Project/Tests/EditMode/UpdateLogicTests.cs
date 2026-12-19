using System.Collections.Generic;
using FpsTraining.Stage5;
using NUnit.Framework;

namespace FpsTraining.Tests
{
    /// <summary>b23 update check: version parse/compare, GitHub
    /// Release asset selection, download-URL allow-list and download
    /// verification. The security-relevant property: only the exact
    /// Dockyard5v5-&lt;tag version&gt;-Setup.exe from this repo's
    /// release download path can ever be selected, and a newer tag
    /// without that asset is "no installer", never a guess.</summary>
    public sealed class UpdateLogicTests
    {
        private static ReleaseAsset5 Asset(GameVersion5 v, long size,
            string digest)
        {
            string name = UpdateLogic5.ExpectedAssetName(v);
            return new ReleaseAsset5
            {
                Name = name,
                DownloadUrl = UpdateLogic5.DownloadUrlPrefix +
                    v.ToTag() + "/" + name,
                Size = size,
                Digest = digest ?? ""
            };
        }

        [Test]
        public void VersionParsingAcceptsShippedShapes()
        {
            GameVersion5 v;
            Assert.IsTrue(UpdateLogic5.TryParseVersion(
                "0.5.0_b23", out v));
            Assert.AreEqual("0.5.0_b23", v.ToString());
            Assert.AreEqual("v0.5.0-b23", v.ToTag());
            Assert.IsTrue(UpdateLogic5.TryParseVersion(
                "v0.5.0-b23", out v));
            Assert.AreEqual(23, v.Build);
            Assert.IsTrue(UpdateLogic5.TryParseVersion("0.5.0", out v));
            Assert.AreEqual(0, v.Build, "no build suffix = build 0");
            Assert.IsTrue(UpdateLogic5.TryParseVersion("1.2", out v));
            Assert.AreEqual("1.2.0_b0", v.ToString());
            Assert.IsTrue(UpdateLogic5.TryParseVersion(
                " v2.10.3_b100 ", out v));
            Assert.AreEqual(10, v.Minor);
        }

        [Test]
        public void VersionParsingRejectsJunk()
        {
            GameVersion5 v;
            string[] bad = { "", null, "v", "0.5.0.1",
                "0.5.0-beta", "0.5.0_b", "0.5.0_b-1", "-1.2.3",
                "0.5.x_b23", "0.5.0_b23_extra", "0.5.0 b23",
                "9999999.0.0", "0.5.0_b9999999", "v0.5.0-rc1",
                "0..5", ".5.0", "0.5.", "latest" };
            for (int i = 0; i < bad.Length; i++)
            {
                Assert.IsFalse(UpdateLogic5.TryParseVersion(bad[i], out v),
                    "should reject: " + (bad[i] ?? "null"));
            }
        }

        [Test]
        public void VersionComparisonOrdersBuildLast()
        {
            GameVersion5 a, b;
            UpdateLogic5.TryParseVersion("0.5.0_b22", out a);
            UpdateLogic5.TryParseVersion("0.5.0_b23", out b);
            Assert.IsTrue(a.CompareTo(b) < 0);
            UpdateLogic5.TryParseVersion("0.5.1_b1", out a);
            Assert.IsTrue(a.CompareTo(b) > 0,
                "patch beats build number");
            UpdateLogic5.TryParseVersion("0.5.0", out a);
            UpdateLogic5.TryParseVersion("0.5.0_b0", out b);
            Assert.AreEqual(0, a.CompareTo(b));
            UpdateLogic5.TryParseVersion("1.0.0_b1", out a);
            UpdateLogic5.TryParseVersion("0.9.9_b999", out b);
            Assert.IsTrue(a.CompareTo(b) > 0);
        }

        [Test]
        public void EvaluateUpToDateNeverDowngrades()
        {
            GameVersion5 older = new GameVersion5(0, 5, 0, 22);
            List<ReleaseAsset5> assets = new List<ReleaseAsset5>
                { Asset(older, 1000, "") };
            UpdateEvaluation5 eval = UpdateLogic5.Evaluate(
                "0.5.0_b23", "v0.5.0-b22", assets);
            Assert.AreEqual(UpdateOutcome5.UpToDate, eval.Outcome);
            Assert.IsNull(eval.Asset);
            eval = UpdateLogic5.Evaluate("0.5.0_b23", "v0.5.0-b23",
                assets);
            Assert.AreEqual(UpdateOutcome5.UpToDate, eval.Outcome);
            // Pre-b23 build reporting plain 0.5.0 sees b23 as newer.
            GameVersion5 b23 = new GameVersion5(0, 5, 0, 23);
            eval = UpdateLogic5.Evaluate("0.5.0", "v0.5.0-b23",
                new List<ReleaseAsset5> { Asset(b23, 1000, "") });
            Assert.AreEqual(UpdateOutcome5.UpdateAvailable,
                eval.Outcome);
        }

        [Test]
        public void EvaluateAvailableSelectsExactInstaller()
        {
            GameVersion5 b24 = new GameVersion5(0, 5, 0, 24);
            ReleaseAsset5 good = Asset(b24, 104857600,
                "sha256:" + new string('a', 64));
            List<ReleaseAsset5> assets = new List<ReleaseAsset5>
            {
                new ReleaseAsset5 { Name = "notes.txt",
                    DownloadUrl = "https://example.com/notes.txt",
                    Size = 10 },
                good,
                Asset(new GameVersion5(0, 5, 0, 23), 999, "")
            };
            UpdateEvaluation5 eval = UpdateLogic5.Evaluate(
                "0.5.0_b23", "v0.5.0-b24", assets);
            Assert.AreEqual(UpdateOutcome5.UpdateAvailable,
                eval.Outcome);
            Assert.AreSame(good, eval.Asset);
            Assert.AreEqual("0.5.0_b24", eval.Latest.ToString());
        }

        [Test]
        public void EvaluateNewerTagWithoutInstallerIsNotAGuess()
        {
            UpdateEvaluation5 eval = UpdateLogic5.Evaluate(
                "0.5.0_b23", "v0.5.0-b24",
                new List<ReleaseAsset5>());
            Assert.AreEqual(UpdateOutcome5.NoInstallerAsset,
                eval.Outcome);
            eval = UpdateLogic5.Evaluate("0.5.0_b23", "not-a-version",
                new List<ReleaseAsset5>());
            Assert.AreEqual(UpdateOutcome5.BadResponse, eval.Outcome);
            eval = UpdateLogic5.Evaluate("junk", "v0.5.0-b24",
                new List<ReleaseAsset5>());
            Assert.AreEqual(UpdateOutcome5.BadResponse, eval.Outcome);
        }

        [Test]
        public void AssetSelectionRefusesHostileOrSloppyAssets()
        {
            GameVersion5 b24 = new GameVersion5(0, 5, 0, 24);
            string name = UpdateLogic5.ExpectedAssetName(b24);
            string goodUrl = UpdateLogic5.DownloadUrlPrefix +
                "v0.5.0-b24/" + name;
            string[] badUrls =
            {
                "http://github.com/yes458/Dockyard5v5/releases/" +
                    "download/v0.5.0-b24/" + name,
                "https://github.com/evil/Dockyard5v5/releases/" +
                    "download/v0.5.0-b24/" + name,
                "https://github.com/yes458/Dockyard5v5/releases/" +
                    "download/v0.5.0-b23/" + name,
                goodUrl + "?token=1",
                goodUrl + "/extra",
                "https://github.com.evil.com/yes458/Dockyard5v5/" +
                    "releases/download/v0.5.0-b24/" + name,
                "https://github.com/yes458/Dockyard5v5/releases/" +
                    "download/v0.5.0-b24%2f..%2f" + name,
                ""
            };
            for (int i = 0; i < badUrls.Length; i++)
            {
                ReleaseAsset5 a = new ReleaseAsset5
                {
                    Name = name, DownloadUrl = badUrls[i],
                    Size = 1000, Digest = ""
                };
                Assert.IsNull(UpdateLogic5.SelectInstallerAsset(
                    new List<ReleaseAsset5> { a }, b24),
                    "should refuse URL: " + badUrls[i]);
            }
            // Size bounds and malformed digest.
            Assert.IsNull(UpdateLogic5.SelectInstallerAsset(
                new List<ReleaseAsset5> { Asset(b24, 0, "") }, b24));
            Assert.IsNull(UpdateLogic5.SelectInstallerAsset(
                new List<ReleaseAsset5>
                {
                    Asset(b24, UpdateLogic5.MaxInstallerBytes + 1, "")
                }, b24));
            Assert.IsNull(UpdateLogic5.SelectInstallerAsset(
                new List<ReleaseAsset5>
                {
                    Asset(b24, 1000, "sha256:not-hex")
                }, b24), "present-but-malformed digest refuses");
            Assert.IsNotNull(UpdateLogic5.SelectInstallerAsset(
                new List<ReleaseAsset5> { Asset(b24, 1000, null) },
                b24), "absent digest is allowed (size+HTTPS only)");
        }

        [Test]
        public void AssetNameShapeIsStrict()
        {
            Assert.IsTrue(UpdateLogic5.IsSafeAssetName(
                "Dockyard5v5-0.5.0_b23-Setup.exe"));
            string[] bad = { "../Dockyard5v5-0.5.0_b23-Setup.exe",
                "Dockyard5v5-0.5.0_b23-Setup.exe.exe",
                "Dockyard5v5-junk-Setup.exe",
                "Dockyard5v5-0.5.0_b23-setup.exe",
                "Other-0.5.0_b23-Setup.exe",
                "Dockyard5v5-0.5.0_b23-Setup.exe ",
                "Dockyard5v5-0.5.0_b23\\-Setup.exe", "", null };
            for (int i = 0; i < bad.Length; i++)
                Assert.IsFalse(UpdateLogic5.IsSafeAssetName(bad[i]),
                    "should reject: " + (bad[i] ?? "null"));
        }

        [Test]
        public void FinalDownloadUrlMustStayOnGitHub()
        {
            Assert.IsTrue(UpdateLogic5.IsAllowedFinalDownloadUrl(
                "https://release-assets.githubusercontent.com/" +
                "github-production-release-asset/1/2?sig=x"));
            Assert.IsTrue(UpdateLogic5.IsAllowedFinalDownloadUrl(
                "https://github.com/yes458/Dockyard5v5/releases/" +
                "download/v0.5.0-b23/Dockyard5v5-0.5.0_b23-Setup.exe"));
            string[] bad = {
                "http://release-assets.githubusercontent.com/x",
                "https://evilgithubusercontent.com/x",
                "https://githubusercontent.com.evil.com/x",
                "https://example.com/x", "", null };
            for (int i = 0; i < bad.Length; i++)
                Assert.IsFalse(
                    UpdateLogic5.IsAllowedFinalDownloadUrl(bad[i]),
                    "should reject: " + (bad[i] ?? "null"));
        }

        [Test]
        public void HttpClassification()
        {
            Assert.AreEqual(UpdateOutcome5.NoRelease,
                UpdateLogic5.ClassifyHttpStatus(404));
            Assert.AreEqual(UpdateOutcome5.RateLimited,
                UpdateLogic5.ClassifyHttpStatus(403));
            Assert.AreEqual(UpdateOutcome5.RateLimited,
                UpdateLogic5.ClassifyHttpStatus(429));
            Assert.AreEqual(UpdateOutcome5.NetworkError,
                UpdateLogic5.ClassifyHttpStatus(0));
            Assert.AreEqual(UpdateOutcome5.NetworkError,
                UpdateLogic5.ClassifyHttpStatus(500));
        }

        [Test]
        public void DownloadVerification()
        {
            string digest = "sha256:" + new string('b', 64);
            Assert.IsTrue(UpdateLogic5.VerifyDownload(
                1000, 1000, new string('b', 64), digest));
            Assert.IsTrue(UpdateLogic5.VerifyDownload(
                1000, 1000, new string('B', 64), digest),
                "hex case-insensitive");
            Assert.IsFalse(UpdateLogic5.VerifyDownload(
                999, 1000, new string('b', 64), digest), "size");
            Assert.IsFalse(UpdateLogic5.VerifyDownload(
                1000, 1000, new string('c', 64), digest), "hash");
            Assert.IsFalse(UpdateLogic5.VerifyDownload(
                1000, 1000, "", digest), "missing hash when expected");
            Assert.IsTrue(UpdateLogic5.VerifyDownload(
                1000, 1000, "", ""), "no digest published");
            Assert.IsFalse(UpdateLogic5.VerifyDownload(
                1000, 1000, "", "sha256:broken"));
            Assert.AreEqual(0, UpdateLogic5.ProgressPercent(0, 100));
            Assert.AreEqual(42, UpdateLogic5.ProgressPercent(42, 100));
            Assert.AreEqual(100, UpdateLogic5.ProgressPercent(150, 100));
            Assert.AreEqual(0, UpdateLogic5.ProgressPercent(10, 0));
        }

        [Test]
        public void UpdatesDirectoryAvoidsLocalLow()
        {
            // b25: installer must live at Medium integrity
            // (%LOCALAPPDATA%), never under the LocalLow save root
            // where it would run Low and Inno Setup could not
            // create its is-*.tmp directory (Error 5).
            string dir = UpdateLogic5.ChooseUpdatesDirectory("",
                @"C:\Users\player\AppData\Local",
                @"C:\Users\player\AppData\LocalLow\FpsTraining\Game",
                @"C:\Users\player\AppData\Local\Temp");
            Assert.AreEqual(
                System.IO.Path.Combine(
                    @"C:\Users\player\AppData\Local",
                    "Dockyard5v5", "Updates"), dir);
            Assert.IsFalse(UpdateLogic5.IsLocalLowPath(dir));
        }

        [Test]
        public void UpdatesDirectorySandboxAndFallback()
        {
            Assert.AreEqual(
                System.IO.Path.Combine(@"D:\probe\sandbox", "Updates"),
                UpdateLogic5.ChooseUpdatesDirectory(
                    @"D:\probe\sandbox",
                    @"C:\Users\player\AppData\Local",
                    @"C:\Users\player\AppData\LocalLow\Game",
                    @"C:\Users\player\AppData\Local\Temp"),
                "sandbox wins for probes");
            Assert.AreEqual(
                System.IO.Path.Combine(@"D:\save", "Updates"),
                UpdateLogic5.ChooseUpdatesDirectory("", "", @"D:\save",
                    ""),
                "no LocalApplicationData/temp: save-root fallback");
            Assert.AreEqual(
                System.IO.Path.Combine(
                    @"C:\Users\player\AppData\Local\Temp",
                    "Dockyard5v5", "Updates"),
                UpdateLogic5.ChooseUpdatesDirectory("",
                    @"C:\Users\player\AppData\LocalLow",
                    @"C:\Users\player\AppData\LocalLow\Game",
                    @"C:\Users\player\AppData\Local\Temp"),
                "LocalLow candidates refused, temp used");
            Assert.AreEqual("",
                UpdateLogic5.ChooseUpdatesDirectory("", "",
                    @"C:\Users\player\AppData\LocalLow\Game", ""),
                "everything LocalLow: refuse, never fall back in");
            Assert.AreEqual(
                System.IO.Path.Combine(@"D:\save", "Updates"),
                UpdateLogic5.ChooseUpdatesDirectory("",
                    @"relative\Local", @"D:\save", ""),
                "relative LocalApplicationData refused");
        }

        [Test]
        public void LocalLowPathDetection()
        {
            Assert.IsTrue(UpdateLogic5.IsLocalLowPath(
                @"C:\Users\p\AppData\LocalLow\FpsTraining\Game\Updates"));
            Assert.IsTrue(UpdateLogic5.IsLocalLowPath(
                "C:/Users/p/AppData/locallow/Game"));
            Assert.IsFalse(UpdateLogic5.IsLocalLowPath(
                @"C:\Users\p\AppData\Local\Dockyard5v5\Updates"));
            Assert.IsFalse(UpdateLogic5.IsLocalLowPath(
                @"D:\LocalLowell\Updates"), "segment-exact");
            Assert.IsFalse(UpdateLogic5.IsLocalLowPath(""));
            Assert.IsFalse(UpdateLogic5.IsLocalLowPath(null));
        }

        [Test]
        public void PathsEqualNormalization()
        {
            Assert.IsTrue(UpdateLogic5.PathsEqual(
                @"C:\A\Updates\", "c:/a/updates"));
            Assert.IsTrue(UpdateLogic5.PathsEqual(
                @"C:\A\Updates", @"C:\A\Updates"));
            Assert.IsFalse(UpdateLogic5.PathsEqual(
                @"C:\A\Updates", @"C:\A\Updates2"));
            Assert.IsFalse(UpdateLogic5.PathsEqual("", ""));
            Assert.IsFalse(UpdateLogic5.PathsEqual(null, @"C:\A"));
        }

        [Test]
        public void EveryOutcomeHasAStatusKey()
        {
            foreach (UpdateOutcome5 outcome in
                     System.Enum.GetValues(typeof(UpdateOutcome5)))
            {
                string key = UpdateLogic5.StatusKey(outcome);
                Assert.IsTrue(key.StartsWith("update."),
                    outcome + " -> " + key);
            }
        }
    }
}
