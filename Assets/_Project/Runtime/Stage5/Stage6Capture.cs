using System.Collections;
using System.IO;
using System.Text;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using UnityEngine;
using UnityEngine.UI;

namespace FpsTraining.Stage5
{
    /// <summary>Stage-6 capture probe: team-buy UI, player-carrier HUD,
    /// first-person spectate hands+weapon. Sandbox only.</summary>
    public sealed class Stage6Capture : MonoBehaviour
    {
        public const string Flag = "-stage6Capture";
        private string _sandbox;
        private readonly StringBuilder _log = new StringBuilder();
        private bool _pass = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() { ProbeArgs5.Bootstrap<Stage6Capture>(Flag, null); }

        private void Start()
        {
            if (!ProbeArgs5.TryGate("Stage6Capture", out _sandbox))
            { Application.Quit(ProbeArgs5.ExitRefused); return; }
            StartCoroutine(Run());
        }

        private Button Find(string id)
        {
            Button[] b = FindObjectsOfType<Button>();
            for (int i = 0; i < b.Length; i++)
                if (b[i].gameObject.activeInHierarchy && b[i].gameObject.name == id) return b[i];
            return null;
        }

        private IEnumerator Click(string id)
        {
            float w = 0f;
            while (w < 60f)
            {
                Button b = Find(id);
                if (b != null) { b.onClick.Invoke(); yield break; }
                yield return null; w += Time.unscaledDeltaTime;
            }
            _log.AppendLine("MISSING=" + id); _pass = false;
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(_sandbox, name));
            yield return null; yield return null;
        }

        private IEnumerator Run()
        {
            ProbeArgs5.Systems systems = new ProbeArgs5.Systems();
            yield return ProbeArgs5.WaitForSystems(systems, 30f);
            if (!systems.Ready) { Finish(false); yield break; }
            MatchMode mode = systems.Match;
            if (!mode.SetProbeSandboxRoot(_sandbox)) { Finish(false); yield break; }
            yield return Click("menu.match");
            yield return Click("setup.start");
            float w = 0f;
            while ((mode.Match == null || mode.Match.Phase != MatchPhase.BuyPhase) && w < 120f)
            { yield return null; w += Time.unscaledDeltaTime; }
            _pass &= mode.Match != null && mode.Match.Phase == MatchPhase.BuyPhase;
            _log.AppendLine("carrierAtStart=" +
                (mode.Match != null && mode.Match.Spike != null
                    ? mode.Match.Spike.CarrierPlayerId : -99));
            mode.DebugVerb("credits");
            // b19 gift staging: rich Alpha bot payer so the human's
            // right-click request really reserves + fulfils, and a
            // poor-bot AwaitHumanPayer request for the click card.
            bool giftDelivered = false;
            mode.Match.GiftDelivered += (payer, recipient, item) =>
            {
                giftDelivered = true;
                _log.AppendLine("giftDelivered payer=" + payer +
                    " recipient=" + recipient + " item=" + item);
            };
            mode.Match.AddCredits(1, 6000);
            mode.SetBuyOpen(true);
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("stage6-teambuy.png");
            mode.RequestWeaponForSelf("Ghost");
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("stage6-request-marker.png");
            float gw = 0f;
            while (!giftDelivered && gw < 10f &&
                   mode.Match.Phase == MatchPhase.BuyPhase)
            { yield return null; gw += Time.unscaledDeltaTime; }
            _log.AppendLine("giftNoticeWaited=" + gw.ToString("F1"));
            _pass &= giftDelivered;
            yield return Shot("stage6-gift-notice.png");
            // Real AwaitHumanPayer asks come from poor bots; stage the
            // same poverty or refund-reopen correctly does not apply.
            mode.Match.PlayerById(2).Credits = 500;
            WeaponRequest staged = mode.Match.DebugStageHumanPayerRequest(
                2, "Vandal");
            _log.AppendLine("humanPayerRequestStaged=" + (staged != null));
            _pass &= staged != null;
            mode.SetBuyOpen(true);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("stage6-request-card.png");
            // b21: click the REAL teammate card. b19 only photographed
            // it; the user had never seen player->bot gifting work.
            // Assert human credits deducted by the request price, bot
            // primary delivered, request fulfilled by payer 0; a
            // second click refunds (toggle, never double-charge); a
            // third click charges nothing again.
            if (staged != null)
            {
                mode.Match.AddCredits(0, 6000);
                int humanBefore = mode.Match.PlayerById(0).Credits;
                int price = staged.Price;
                _log.AppendLine("giftClick humanBefore=" + humanBefore +
                    " price=" + price + " botPrimaryBefore=" +
                    (mode.Match.PlayerById(2).Primary != null
                        ? mode.Match.PlayerById(2).Primary.WeaponId
                        : "none"));
                yield return Click("teammate-card-2");
                yield return new WaitForSecondsRealtime(0.5f);
                int humanAfter = mode.Match.PlayerById(0).Credits;
                string botPrimary = mode.Match.PlayerById(2).Primary != null
                    ? mode.Match.PlayerById(2).Primary.WeaponId : "none";
                _log.AppendLine("giftClick humanAfter=" + humanAfter +
                    " botPrimaryAfter=" + botPrimary +
                    " requestState=" + staged.State +
                    " fulfilledBy=" + staged.FulfilledByPayerId);
                _pass &= humanAfter == humanBefore - price;
                _pass &= botPrimary == "Vandal";
                _pass &= staged.State == WeaponRequestState.Fulfilled;
                _pass &= staged.FulfilledByPayerId == 0;
                yield return Shot("stage6-gift-clicked.png");
                yield return Click("teammate-card-2");
                yield return new WaitForSecondsRealtime(0.5f);
                int humanRefunded = mode.Match.PlayerById(0).Credits;
                _log.AppendLine("giftRefund humanAfter=" + humanRefunded +
                    " botPrimaryAfter=" +
                    (mode.Match.PlayerById(2).Primary != null
                        ? mode.Match.PlayerById(2).Primary.WeaponId
                        : "none") +
                    " requestState=" + staged.State);
                _pass &= humanRefunded == humanBefore;
                _pass &= mode.Match.PlayerById(2).Primary == null;
                // Round 1 is a pistol round: refund-reopen correctly
                // does not apply here (EditMode covers reopen in
                // round 2). A third click must not double-charge.
                yield return Click("teammate-card-2");
                yield return new WaitForSecondsRealtime(0.5f);
                _log.AppendLine("giftThirdClick humanAfter=" +
                    mode.Match.PlayerById(0).Credits +
                    " botPrimaryAfter=" +
                    (mode.Match.PlayerById(2).Primary != null
                        ? mode.Match.PlayerById(2).Primary.WeaponId
                        : "none") +
                    " requestState=" + staged.State);
                _pass &= mode.Match.PlayerById(0).Credits == humanBefore;
                _pass &= mode.Match.PlayerById(2).Primary == null;
                yield return Shot("stage6-gift-refunded.png");
            }
            mode.SetBuyOpen(false);
            if (mode.Spike != null && mode.Spike.Controller != null)
                mode.Spike.Controller.SetCarrier(0);
            yield return new WaitForSecondsRealtime(0.5f);
            int carrier = mode.Match.Spike.CarrierPlayerId;
            _log.AppendLine("carrierForcedPlayer=" + carrier);
            _pass &= carrier == 0;
            yield return Shot("stage6-player-spike-hud.png");
            mode.DebugVerb("end-phase");
            yield return new WaitForSecondsRealtime(2f);
            yield return WallbangShots(mode);
            mode.DebugVerb("kill-self");
            yield return new WaitForSecondsRealtime(3f);
            int target = mode.SpectateId;
            _log.AppendLine("spectateTarget=" + target +
                " mode=" + (mode.Presentation5 != null && mode.Presentation5.Spectate != null
                    ? mode.Presentation5.Spectate.CurrentMode.ToString() : "null"));
            _pass &= target > 0;
            yield return Shot("stage6-spectate-fp.png");
            Finish(_pass);
        }

        /// <summary>b22 wallbang presentation staging (sandbox):
        /// real solver traces on the built Dockyard design points
        /// for the bullet-hole / crater decals, a through-wall kill
        /// through the real damage door for the kill-feed icon, and
        /// the drill staging for the hold-4 plant prompt. Decals go
        /// through EffectsPool.SpawnPenetrationFeedback exactly as
        /// a fired shot presents them.</summary>
        private IEnumerator WallbangShots(MatchMode mode)
        {
            // Sandbox staging only: the teleports put the human in
            // enemy sightlines and Rival bots killed the photographer
            // mid-staging on the first b22 run. God-health for the
            // shots; kill-self after still works (debug verb).
            if (mode.Human != null)
                mode.Human.Health = 100000;
            PenetrationTrace trace = new PenetrationTrace();
            // A1 office partition, Medium: penetrated, small hole.
            PenetrationDesignPoint a1 = PenetrationDesignPoints.All[0];
            Vector3 from = mode.Map.ToWorld(a1.FromLocal);
            Vector3 to = mode.Map.ToWorld(a1.ToLocal);
            mode.Motor.Teleport(new Vector3(from.x, from.y - 1.1f,
                from.z));
            yield return new WaitForSecondsRealtime(0.6f);
            Vector3 eye = mode.Motor.SimulationPosition +
                Vector3.up * 1.62f;
            LookAt(mode, to);
            WeaponData vandal = mode.Weapons.WeaponById("Vandal");
            PenetrationSolver.Trace(trace, eye, (to - eye).normalized,
                60f, vandal, PenetrationConfig.Current, null,
                float.MaxValue, HitZone.Body,
                PenetrationSolver.SkipTeamAll);
            _log.AppendLine("wallbangA1 penetrations=" +
                trace.PenetrationCount + " segments=" +
                trace.SegmentCount + " decal=" +
                (trace.SegmentCount > 0
                    ? trace.Segments[0].DecalKind.ToString() : "-"));
            _pass &= trace.PenetrationCount >= 1;
            if (mode.PresentationEffects != null)
                mode.PresentationEffects.SpawnPenetrationFeedback(
                    trace, (to - eye).normalized);
            yield return FrameDecal(mode, trace, (to - eye).normalized);
            yield return Shot("stage6-wallbang-hole.png");

            // A3 back wall, Low tier vs Hard: stopped, crater.
            PenetrationDesignPoint a3 = PenetrationDesignPoints.All[2];
            from = mode.Map.ToWorld(a3.FromLocal);
            to = mode.Map.ToWorld(a3.ToLocal);
            mode.Motor.Teleport(new Vector3(from.x, from.y - 0.9f,
                from.z));
            yield return new WaitForSecondsRealtime(0.6f);
            eye = mode.Motor.SimulationPosition + Vector3.up * 1.62f;
            LookAt(mode, to);
            WeaponData pistol =
                mode.Weapons.WeaponById("StartingPistol");
            PenetrationSolver.Trace(trace, eye, (to - eye).normalized,
                60f, pistol, PenetrationConfig.Current, null,
                float.MaxValue, HitZone.Body,
                PenetrationSolver.SkipTeamAll);
            _log.AppendLine("wallbangA3Low penetrations=" +
                trace.PenetrationCount + " stopped=" +
                trace.StoppedBySurface + " decal=" +
                (trace.SegmentCount > 0
                    ? trace.Segments[0].DecalKind.ToString() : "-"));
            _pass &= trace.PenetrationCount == 0 &&
                trace.StoppedBySurface;
            if (mode.PresentationEffects != null)
                mode.PresentationEffects.SpawnPenetrationFeedback(
                    trace, (to - eye).normalized);
            yield return FrameDecal(mode, trace, (to - eye).normalized);
            yield return Shot("stage6-wallbang-crater.png");

            // Through-wall kill feed icon via the real damage door.
            int victim = -1;
            for (int i = 0; i < mode.Match.Players.Count; i++)
                if (mode.Match.Players[i].Alive &&
                    mode.Match.Players[i].Team != MatchTeam.Alpha)
                { victim = mode.Match.Players[i].PlayerId; break; }
            _log.AppendLine("wallbangKillVictim=" + victim);
            if (victim > 0)
            {
                ActorDamageResult result = mode.ApplyActorDamage(
                    new ActorDamageRequest
                    {
                        AttackerId = 0,
                        AttackerTeam = MatchTeam.Alpha,
                        VictimId = victim,
                        WeaponId = "Vandal",
                        RawDamage = 999,
                        Zone = HitZone.Body,
                        Distance = 12f,
                        Tick = mode.CurrentTick,
                        Point = mode.Motor.SimulationPosition,
                        Direction = Vector3.forward,
                        Source = BulletSource.Penetrating
                    });
                _log.AppendLine("wallbangKill applied=" +
                    result.Applied + " killed=" + result.Killed);
                _pass &= result.Killed;
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("stage6-wallbang-killfeed.png");
            }

            // Hold-4 plant prompt: drill staging puts the human in
            // the A site with the device out.
            mode.Spike.StartDrill();
            yield return new WaitForSecondsRealtime(0.8f);
            int site;
            bool inSite = mode.Spike.SiteAt(
                mode.Motor.SimulationPosition, out site);
            _log.AppendLine("plantPrompt equipped=" +
                mode.Spike.HumanEquipped + " inSite=" + inSite +
                " site=" + site + " key=" +
                mode.Spike.PlantKeyLabel());
            _pass &= mode.Spike.HumanEquipped && inSite;
            yield return Shot("stage6-plant-prompt.png");
        }

        /// <summary>Step the camera to 2.2 m from the first
        /// segment's entry face, looking at the decal, so the
        /// hole/crater is actually in frame at readable size.</summary>
        private IEnumerator FrameDecal(MatchMode mode,
            PenetrationTrace trace, Vector3 direction)
        {
            if (trace.SegmentCount > 0)
            {
                PenetrationSegment seg = trace.Segments[0];
                Vector3 cam = seg.EntryPoint +
                    seg.EntryNormal * 1.4f;
                mode.Motor.Teleport(new Vector3(cam.x,
                    seg.EntryPoint.y - 1.62f, cam.z));
                yield return new WaitForSecondsRealtime(0.4f);
                LookAt(mode, seg.EntryPoint);
                // Re-spawn last: bot fire at the god-health
                // photographer cycles the 96-decal pool and can
                // overwrite the staged mark before the shot.
                if (mode.PresentationEffects != null)
                    mode.PresentationEffects
                        .SpawnPenetrationFeedback(trace, direction);
            }
            yield return new WaitForSecondsRealtime(0.15f);
        }

        private void LookAt(MatchMode mode, Vector3 at)
        {
            Vector3 d = at - (mode.Motor.SimulationPosition +
                Vector3.up * 1.62f);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(
                d.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            mode.Look.SetView(yaw, pitch);
        }

        private void Finish(bool pass)
        {
            _log.AppendLine("PASS=" + pass);
            File.WriteAllText(Path.Combine(_sandbox, "stage6-capture.txt"), _log.ToString());
            Application.Quit(pass ? ProbeArgs5.ExitPass : ProbeArgs5.ExitFailed);
        }
    }
}
