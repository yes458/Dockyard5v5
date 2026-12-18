using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using FpsTraining.Loadout;
using FpsTraining.Match;
using UnityEngine;

namespace FpsTraining.Stage5
{
    /// <summary>
    /// The minimap and spectate fairness probes, negative first: every
    /// case is built so a leaking implementation FAILS it, with positive
    /// controls beside them so a gate that simply shows nothing fails
    /// too.
    ///
    ///   -stage5Fairness -stage5Sandbox &lt;dir&gt;
    ///
    /// No sandbox, no start (ProbeArgs5), although this probe starts no
    /// match and writes only its report.
    ///
    /// Occlusion is real geometry: a BoxCollider wall 300 m over the
    /// range, real Physics.Raycast eye to eye, and sight lines built
    /// only where the ray is clear - the integration contract in
    /// miniature: the scene-side builder is SightSupply5 in
    /// Minimap5.cs, which needs a live match's actors, so the wall
    /// cases here cannot drive it directly. The limit is stated in the
    /// report and must stay stated: MapVisibility re-checks cone,
    /// distance, sides and liveness itself, but occlusion is the
    /// caller's raycast, so this probe proves the gate plus a correct
    /// ray builder; the integrator must feed the gate from real
    /// geometric rays (camera cone for the human, facing cone for
    /// bots) and from nothing else - no blackboard, no sound, no AI
    /// alertness or reaction state - and rerun this probe against the
    /// SightSupply5 in a staged live match.
    ///
    /// Spectate is asserted at the data surface: who
    /// SpectateFilter5 will hand out as candidates and panel, what
    /// markers a dead viewer is owed, and which weapon the
    /// first-person viewmodel logic would put in hand. Spectate is
    /// first person only; whole-team-dead hands out nobody at all -
    /// no killer anchor, no enemy panel, no enemy weapon.
    /// </summary>
    public sealed class FairnessProbes5 : MonoBehaviour
    {
        public const string Flag = "-stage5Fairness";
        private static readonly Vector3 Origin = new Vector3(0f, 300f, 0f);
        private const float EyeHeight = 1.62f;

        private string _root = "";
        private readonly List<string> _cases = new List<string>();
        private bool _pass = true;
        private GameObject _wall;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            ProbeArgs5.Bootstrap<FairnessProbes5>(Flag, null);
        }

        private void Start()
        {
            if (!ProbeArgs5.TryGate("Stage5Fairness", out _root))
            {
                Application.Quit(ProbeArgs5.ExitRefused);
                return;
            }
            StartCoroutine(Run());
        }

        // ---- the miniature integration contract -------------------------

        private static MapActor Actor(int id, MatchSide side, float x,
            float z, float yaw, bool alive)
        {
            return new MapActor
            {
                PlayerId = id, Side = side, Alive = alive,
                X = x, Z = z, YawDegrees = yaw,
                ViewHalfAngleDegrees = 60f, MaxSightDistance = 0f
            };
        }

        /// <summary>Sight lines from real rays only: living teammate eye
        /// to living enemy eye, clear or nothing. This is the shape the
        /// integrated builder must keep; sound and blackboard have no
        /// parameter to enter through.</summary>
        private static List<MapSightLine> RaySightLines(
            IList<MapActor> actors, MatchSide viewerSide)
        {
            List<MapSightLine> lines = new List<MapSightLine>();
            for (int i = 0; i < actors.Count; i++)
            {
                if (!actors[i].Alive || actors[i].Side != viewerSide)
                    continue;
                for (int j = 0; j < actors.Count; j++)
                {
                    if (!actors[j].Alive || actors[j].Side == viewerSide)
                        continue;
                    Vector3 from = Origin + new Vector3(actors[i].X,
                        EyeHeight, actors[i].Z);
                    Vector3 to = Origin + new Vector3(actors[j].X,
                        EyeHeight, actors[j].Z);
                    Vector3 delta = to - from;
                    if (delta.magnitude < 0.01f) continue;
                    if (!Physics.Raycast(from, delta.normalized,
                            delta.magnitude))
                        lines.Add(new MapSightLine(actors[i].PlayerId,
                            actors[j].PlayerId));
                }
            }
            return lines;
        }

        private static MapMarker? Find(List<MapMarker> markers,
            MapMarkerKind kind, int playerId)
        {
            for (int i = 0; i < markers.Count; i++)
                if (markers[i].Kind == kind &&
                    markers[i].PlayerId == playerId)
                    return markers[i];
            return null;
        }

        private void Case(string name, bool ok, string detail)
        {
            _pass &= ok;
            _cases.Add("{\"case\": \"" + ProbeArgs5.JsonEscape(name) +
                "\", \"pass\": " + (ok ? "true" : "false") +
                ", \"detail\": \"" + ProbeArgs5.JsonEscape(detail) + "\"}");
            Debug.Log("[Stage5Fairness] " + (ok ? "PASS " : "FAIL ") +
                      name + " - " + detail);
        }

        private IEnumerator Run()
        {
            // The wall: 6 m wide, 4 m tall, at z = 5, collider only.
            _wall = new GameObject("FairnessProbeWall");
            _wall.transform.position = Origin + new Vector3(0f, 2f, 5f);
            BoxCollider box = _wall.AddComponent<BoxCollider>();
            box.size = new Vector3(6f, 4f, 0.5f);
            Physics.SyncTransforms();
            yield return null;

            List<MapMarker> markers = new List<MapMarker>();
            MapDevice none = new MapDevice { Present = false };

            // 1. Enemy stationary behind the wall, dead ahead.
            List<MapActor> walled = new List<MapActor>
            {
                Actor(0, MatchSide.Attack, 0f, 0f, 0f, true),
                Actor(5, MatchSide.Defense, 0f, 10f, 180f, true)
            };
            MapVisibility gate = new MapVisibility();
            gate.SetRound(1);
            List<MapSightLine> lines = RaySightLines(walled,
                MatchSide.Attack);
            gate.Update(0f, 0, MatchSide.Attack, walled, lines, none,
                markers);
            Case("enemy-behind-wall-hidden",
                lines.Count == 0 &&
                Find(markers, MapMarkerKind.Enemy, 5) == null,
                "real ray blocked by the wall, sightLines=" + lines.Count);

            // Positive control: same actors, wall gone, marker must show.
            _wall.SetActive(false);
            Physics.SyncTransforms();
            yield return null;
            lines = RaySightLines(walled, MatchSide.Attack);
            gate.Update(0.1f, 0, MatchSide.Attack, walled, lines, none,
                markers);
            MapMarker? seen = Find(markers, MapMarkerKind.Enemy, 5);
            Case("positive-control-wall-removed-shows",
                seen != null && seen.Value.InSightNow,
                "sightLines=" + lines.Count +
                "; a gate that shows nothing fails here");
            _wall.SetActive(true);
            Physics.SyncTransforms();

            // 2. Behind the viewer, no wall anywhere near: the ray is
            //    clear and the gate's own cone must still refuse.
            List<MapActor> behind = new List<MapActor>
            {
                Actor(0, MatchSide.Attack, 0f, 0f, 0f, true),
                Actor(5, MatchSide.Defense, 0f, -8f, 0f, true)
            };
            gate = new MapVisibility();
            gate.SetRound(1);
            lines = RaySightLines(behind, MatchSide.Attack);
            gate.Update(0f, 0, MatchSide.Attack, behind, lines, none,
                markers);
            Case("enemy-behind-viewer-hidden",
                lines.Count == 1 &&
                Find(markers, MapMarkerKind.Enemy, 5) == null,
                "unoccluded ray supplied, cone refused it");

            // 3. Viewer looking away; a teammate really sees the enemy.
            List<MapActor> teammateSees = new List<MapActor>
            {
                Actor(0, MatchSide.Attack, -20f, -20f, 180f, true),
                Actor(1, MatchSide.Attack, 10f, 0f, 0f, true),
                Actor(5, MatchSide.Defense, 10f, 9f, 180f, true)
            };
            gate = new MapVisibility();
            gate.SetRound(1);
            gate.Update(0f, 0, MatchSide.Attack, teammateSees,
                RaySightLines(teammateSees, MatchSide.Attack), none,
                markers);
            seen = Find(markers, MapMarkerKind.Enemy, 5);
            Case("teammate-real-sight-shows",
                seen != null && seen.Value.InSightNow &&
                Mathf.Abs(seen.Value.X - 10f) < 0.01f,
                "live marker at the seen position");

            // 4. Fade: frozen at the last seen spot, gone after about a
            //    second, never tracking through the wall.
            teammateSees[2] = Actor(5, MatchSide.Defense, 18f, 20f,
                180f, true);
            gate.Update(0.5f, 0, MatchSide.Attack, teammateSees,
                new List<MapSightLine>(), none, markers);
            MapMarker? fading = Find(markers, MapMarkerKind.Enemy, 5);
            bool frozen = fading != null && !fading.Value.InSightNow &&
                Mathf.Abs(fading.Value.X - 10f) < 0.01f &&
                Mathf.Abs(fading.Value.Z - 9f) < 0.01f &&
                fading.Value.Alpha > 0f && fading.Value.Alpha < 1f;
            gate.Update(1.05f, 0, MatchSide.Attack, teammateSees,
                new List<MapSightLine>(), none, markers);
            Case("fade-frozen-then-gone",
                frozen && Find(markers, MapMarkerKind.Enemy, 5) == null,
                "0.5 s: memory at last seen spot while the enemy stands " +
                "13 m away; 1.05 s: gone (fade estimate 1.0 s)");

            // 5. Sound / blackboard: no sight lines, then contaminated
            //    ones (dead observer, enemy observer, unknown observer).
            gate = new MapVisibility();
            gate.SetRound(1);
            List<MapActor> heard = new List<MapActor>
            {
                Actor(0, MatchSide.Attack, 0f, 0f, 0f, true),
                Actor(1, MatchSide.Attack, 10f, 0f, 0f, false),
                Actor(5, MatchSide.Defense, 10f, 9f, 180f, true),
                Actor(6, MatchSide.Defense, 12f, 9f, 180f, true)
            };
            gate.Update(0f, 0, MatchSide.Attack, heard,
                new List<MapSightLine>(), none, markers);
            bool soundOnly = Find(markers, MapMarkerKind.Enemy, 5) == null;
            List<MapSightLine> contaminated = new List<MapSightLine>
            {
                new MapSightLine(1, 5),   // dead teammate "knows"
                new MapSightLine(6, 5),   // an enemy observer
                new MapSightLine(99, 5)   // nobody at all
            };
            gate.Update(0.1f, 0, MatchSide.Attack, heard, contaminated,
                none, markers);
            Case("sound-and-blackboard-never-mark",
                soundOnly &&
                Find(markers, MapMarkerKind.Enemy, 5) == null,
                "empty sight lines and dead/enemy/unknown observers " +
                "all refused; the type has nowhere to put a sound");

            // 6. Observer dies mid-sight: memory may fade, live may not.
            gate = new MapVisibility();
            gate.SetRound(1);
            List<MapActor> dying = new List<MapActor>
            {
                Actor(0, MatchSide.Attack, -20f, -20f, 180f, true),
                Actor(1, MatchSide.Attack, 10f, 0f, 0f, true),
                Actor(5, MatchSide.Defense, 10f, 9f, 180f, true)
            };
            gate.Update(0f, 0, MatchSide.Attack, dying,
                new List<MapSightLine> { new MapSightLine(1, 5) }, none,
                markers);
            dying[1] = Actor(1, MatchSide.Attack, 10f, 0f, 0f, false);
            gate.Update(0.2f, 0, MatchSide.Attack, dying,
                new List<MapSightLine> { new MapSightLine(1, 5) }, none,
                markers);
            MapMarker? afterDeath = Find(markers, MapMarkerKind.Enemy, 5);
            Case("dead-observer-not-live",
                afterDeath == null || !afterDeath.Value.InSightNow,
                "a supplied sight line from a corpse is not live sight");

            // 7. Round residual: last round's marker never walks into
            //    this round's spawn.
            gate.SetRound(2);
            gate.Update(0.3f, 0, MatchSide.Attack, dying,
                new List<MapSightLine>(), none, markers);
            Case("round-change-clears-memory",
                Find(markers, MapMarkerKind.Enemy, 5) == null,
                "SetRound cleared sighting and death memories");

            // 8. Death markers: teammate yes, unseen enemy no (the kill
            //    feed says who died, not where).
            gate = new MapVisibility();
            gate.SetRound(1);
            List<MapActor> deaths = new List<MapActor>
            {
                Actor(0, MatchSide.Attack, 0f, 0f, 0f, true),
                Actor(1, MatchSide.Attack, 3f, 0f, 0f, true),
                Actor(5, MatchSide.Defense, 0f, 10f, 180f, true)
            };
            gate.Update(0f, 0, MatchSide.Attack, deaths,
                new List<MapSightLine>(), none, markers);
            deaths[1] = Actor(1, MatchSide.Attack, 3f, 0f, 0f, false);
            deaths[2] = Actor(5, MatchSide.Defense, 0f, 10f, 180f, false);
            gate.Update(0.1f, 0, MatchSide.Attack, deaths,
                new List<MapSightLine>(), none, markers);
            Case("death-markers-by-knowledge",
                Find(markers, MapMarkerKind.Death, 1) != null &&
                Find(markers, MapMarkerKind.Death, 5) == null,
                "teammate death marked, unseen enemy death not");

            // 9. The device, every phase, both sides.
            bool deviceOk =
                MapVisibility.DeviceVisibleTo(MatchSide.Attack,
                    SpikePhase.Carried) &&
                !MapVisibility.DeviceVisibleTo(MatchSide.Defense,
                    SpikePhase.Carried) &&
                MapVisibility.DeviceVisibleTo(MatchSide.Attack,
                    SpikePhase.Dropped) &&
                !MapVisibility.DeviceVisibleTo(MatchSide.Defense,
                    SpikePhase.Dropped) &&
                MapVisibility.DeviceVisibleTo(MatchSide.Attack,
                    SpikePhase.Planting) &&
                !MapVisibility.DeviceVisibleTo(MatchSide.Defense,
                    SpikePhase.Planting) &&
                MapVisibility.DeviceVisibleTo(MatchSide.Attack,
                    SpikePhase.Planted) &&
                MapVisibility.DeviceVisibleTo(MatchSide.Defense,
                    SpikePhase.Planted) &&
                !MapVisibility.DeviceVisibleTo(MatchSide.Attack,
                    SpikePhase.Defused) &&
                !MapVisibility.DeviceVisibleTo(MatchSide.Defense,
                    SpikePhase.Exploded);
            gate = new MapVisibility();
            gate.SetRound(1);
            MapDevice planted = new MapDevice
            {
                Phase = SpikePhase.Planted, CarrierId = -1,
                X = 4f, Z = 12f, LethalRadius = 12.5f, Present = true
            };
            gate.Update(0f, 5, MatchSide.Defense, deaths,
                new List<MapSightLine>(), planted, markers);
            MapMarker? device = Find(markers, MapMarkerKind.Device, -1);
            Case("device-visibility-by-side",
                deviceOk && device != null &&
                Mathf.Abs(device.Value.LethalRadius - 12.5f) < 0.01f,
                "carried/dropped/planting attackers only; planted both " +
                "sides with the lethal circle; defused/exploded nobody");

            // 10. Spectate data (SpectateFilter5, the stage-5 surface):
            //     candidates and panel are living teammates on every
            //     path; whole team dead hands out nobody - first
            //     person only, no killer camera, no enemy data.
            List<SpectateActorInfo5> roster =
                new List<SpectateActorInfo5>();
            for (int i = 0; i < 10; i++)
                roster.Add(new SpectateActorInfo5
                {
                    Id = i, Team = i < 5 ? 0 : 1,
                    IsHuman = i == 0, Alive = i != 0,
                    DisplayName = "p" + i, Health = 100
                });
            SpectateChoice5 choice = SpectateFilter5.Choose(roster, 0, 0,
                7);
            bool ownTeamOnly = choice.Candidates.Count == 4 &&
                choice.Panel != null && choice.Panel.Team == 0;
            for (int i = 0; i < choice.Candidates.Count; i++)
                ownTeamOnly &= choice.Candidates[i] >= 1 &&
                               choice.Candidates[i] < 5;
            Case("spectate-candidates-own-team", ownTeamOnly,
                "dead human, enemy 7 requested: candidates=" +
                string.Join(",", ToStrings(choice.Candidates)) +
                " panelTeam=" + (choice.Panel != null
                    ? choice.Panel.Team.ToString() : "null"));
            for (int i = 1; i < 5; i++) roster[i].Alive = false;
            SpectateChoice5 teamDead = SpectateFilter5.Choose(roster, 0, 0,
                5);
            Case("spectate-team-dead-no-enemy-data",
                teamDead.Candidates.Count == 0 && teamDead.Panel == null &&
                teamDead.Mode == SpectateMode5.None &&
                teamDead.TargetId == -1,
                "whole team dead, enemy 5 requested: nobody handed " +
                "out, panel empty, no killer anchor. First person " +
                "only; candidates are living team-mates or nobody");
            // 11. Spectate viewmodel mapping: the weapon in hand
            //     follows the team-mate's current weapon (rifle,
            //     pistol, knife, planting device), an unknown id
            //     hides the gun instead of leaving a stale one, and
            //     a target switch never invents a shot.
            SpectateViewmodelLogic5 vmLogic =
                new SpectateViewmodelLogic5(new[]
                {
                    new SpectateWeaponCatalogueEntry5
                    {
                        WeaponId = "Vandal", CanAim = true,
                        EquipSeconds = 1f, ReloadSeconds = 2.5f,
                        AdsZoom = 1.25f, ViewmodelKick = 1f
                    },
                    new SpectateWeaponCatalogueEntry5
                    {
                        WeaponId = "Ghost", EquipSeconds = 0.75f,
                        ReloadSeconds = 1.5f, AdsZoom = 1.15f,
                        ViewmodelKick = 0.6f
                    },
                    new SpectateWeaponCatalogueEntry5
                    {
                        WeaponId = "Knife", IsMelee = true,
                        EquipSeconds = 1f, AdsZoom = 1f
                    }
                });
            SpectateViewmodelCommand5 vmRifle = vmLogic.Step(1, "Vandal",
                false, 25, 40, 1f, false, 0f);
            SpectateViewmodelCommand5 vmSwitch = vmLogic.Step(1, "Ghost",
                false, 15, 40, 0f, false, 0f);
            SpectateViewmodelCommand5 vmKnife = vmLogic.Step(2, "Knife",
                false, -1, 99, 0f, false, 0f);
            SpectateViewmodelCommand5 vmPlant = vmLogic.Step(2, "Knife",
                false, -1, 99, 0f, true, 0.5f);
            SpectateViewmodelCommand5 vmUnknown = vmLogic.Step(2,
                "NoSuchWeapon", false, 0, 99, 0f, false, 0f);
            Case("spectate-viewmodel-follows-teammate-weapon",
                vmRifle.WeaponIndex == 0 && vmRifle.Attach &&
                !vmRifle.Fired && vmRifle.AimBlend > 0.99f &&
                vmRifle.Magnification > 1.24f &&
                vmSwitch.WeaponIndex == 1 && vmSwitch.Attach &&
                vmSwitch.EquipSeconds > 0.7f &&
                vmKnife.WeaponIndex == 2 && vmKnife.Attach &&
                !vmKnife.Fired &&
                vmPlant.ShowSpike && vmPlant.SpikeLower > 0.49f &&
                vmUnknown.WeaponIndex == -1 && !vmUnknown.Attach,
                "rifle attach raised+ADS zoom, live switch to pistol " +
                "plays equip, target switch to knife invents no " +
                "shot, planting shows device, unknown id hides gun");
            gate = new MapVisibility();
            gate.SetRound(1);
            List<MapActor> deadViewer = new List<MapActor>
            {
                Actor(0, MatchSide.Attack, 0f, 0f, 0f, false),
                Actor(1, MatchSide.Attack, 10f, 0f, 180f, true),
                Actor(5, MatchSide.Defense, 0f, 10f, 180f, true)
            };
            gate.Update(0f, 0, MatchSide.Attack, deadViewer,
                RaySightLines(deadViewer, MatchSide.Attack), none, markers);
            Case("dead-viewer-same-gate",
                Find(markers, MapMarkerKind.Enemy, 5) == null &&
                Find(markers, MapMarkerKind.Teammate, 1) != null,
                "spectating is owed the team's markers and no more");

            Destroy(_wall);
            StringBuilder json = new StringBuilder();
            json.Append("{\n \"scenario\": \"stage-5 minimap/spectate " +
                        "fairness, negative probes with positive " +
                        "controls\",\n ");
            json.Append(ProbeArgs5.MachineJson()).Append(",\n");
            json.Append(" \"limit\": \"occlusion is the caller's raycast; " +
                "this proves MapVisibility plus a correct real-ray " +
                "builder in miniature. SightSupply5 (Minimap5.cs, needs a live match) " +
                "must feed real geometric rays only (human camera cone, " +
                "bot facing cone; no blackboard, sound, alertness or " +
                "reaction state) and this probe must be rerun against " +
                "it. Spectate is first person only and whole-team-" +
                "dead is a frozen death view; the cloned viewmodel " +
                "rig itself is judged by screenshot on the laptop, " +
                "not claimed away here\",\n");
            json.Append(" \"cases\": [\n  ")
                .Append(string.Join(",\n  ", _cases.ToArray()))
                .Append("\n ],\n \"PASS\": ")
                .Append(_pass ? "true" : "false").Append("\n}\n");
            string written = ProbeArgs5.WriteReport(_root,
                "fairness5.json", json.ToString());
            Application.Quit(written.Length > 0 && _pass
                ? ProbeArgs5.ExitPass : ProbeArgs5.ExitFailed);
        }

        private static string[] ToStrings(List<int> values)
        {
            string[] text = new string[values.Count];
            for (int i = 0; i < values.Count; i++)
                text[i] = values[i].ToString();
            return text;
        }
    }
}
