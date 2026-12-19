using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FpsTraining
{
    /// <summary>
    /// The optional red outline on targets and bots: an inverted hull per
    /// body part (the same primitive, grown by a couple of centimetres,
    /// front faces culled so only a rim shows past the real mesh). No
    /// render feature, no extra camera, nothing in the pipeline to keep in
    /// step - at this primitive count a second draw of four boxes is free,
    /// and it cannot bleed onto walls the way a screen-space outline can.
    ///
    /// The shells are added by <see cref="ArenaFactory"/> AFTER
    /// TargetHealth.Initialize, on purpose. TargetHealth caches every
    /// renderer under it and switches the lot back on in ResetTarget, so a
    /// shell it knew about would flash white when hit and reappear on
    /// respawn whatever the setting said. The price is that nobody hides a
    /// dead target's shell for us, so this component watches its own
    /// target's IsAlive - a bool compare per frame, no allocation, and the
    /// only route that also covers auto-respawn, which raises no event.
    ///
    /// Off by default; GameSettings owns the stored value and calls
    /// <see cref="SetEnabled"/>.
    ///
    /// b24: relation-aware. Only ENEMIES (and range targets, which are
    /// enemies by construction) ever show the shell; teammates carry
    /// the same pooled shell but it stays hidden, so a red rim always
    /// means "shootable opponent" and a teammate is recognised by
    /// having no rim at all (zihao, 2026-12-19). MatchMode stamps the
    /// relation from the local player's team at build and every round
    /// setup, so side swaps and spectating keep the same truth.
    /// </summary>
    /// <summary>Whose side a shell carrier is on, relative to the
    /// local player. Range targets and training bots are Enemy.</summary>
    public enum OutlineRelation { Enemy = 0, Ally = 1 }

    /// <summary>Pure outline rules, EditMode-tested: the shell shows
    /// only for a living enemy while the setting is on. Allies never
    /// show it, whatever the setting says.</summary>
    public static class OutlineLogic
    {
        public static OutlineRelation RelationFor(int team, int localTeam)
        {
            return team == localTeam
                ? OutlineRelation.Ally : OutlineRelation.Enemy;
        }

        public static bool ShouldShow(OutlineRelation relation,
            bool settingEnabled, bool alive)
        {
            return relation == OutlineRelation.Enemy &&
                settingEnabled && alive;
        }
    }

    public sealed class EnemyHighlight : MonoBehaviour
    {
        /// <summary>How far the shell stands proud of the mesh, per side.
        /// Constant in metres rather than a scale factor, so a thin leg and
        /// a wide torso get the same rim.</summary>
        public const float OutlineMetres = 0.025f;
        /// <summary>Spheres are scaled by the mode manager, so theirs is a
        /// ratio: a clicking sphere keeps a rim in proportion to itself.</summary>
        public const float SphereOutlineScale = 1.09f;

        private static readonly List<EnemyHighlight> Registry = new List<EnemyHighlight>();
        private static bool _highlightEnabled;
        private static Material _fallbackMaterial;

        private Renderer[] _shells;
        private TargetHealth _health;
        private bool _shown;
        private OutlineRelation _relation = OutlineRelation.Enemy;

        public OutlineRelation Relation { get { return _relation; } }
        /// <summary>Shell currently visible. For probes/logs.</summary>
        public bool ShellShown { get { return _shown; } }

        public static bool HighlightEnabled { get { return _highlightEnabled; } }
        /// <summary>How many targets carry shells. For validation and logs.</summary>
        public static int RegisteredCount { get { return Registry.Count; } }

        /// <summary>Apply the setting to everything built so far. Targets
        /// built later read the same flag when they bind, so the order the
        /// pools and the settings come up in does not matter.</summary>
        public static void SetEnabled(bool value)
        {
            _highlightEnabled = value;
            for (int i = Registry.Count - 1; i >= 0; i--)
            {
                if (Registry[i] == null)
                    Registry.RemoveAt(i);
                else
                    Registry[i].Refresh();
            }
        }

        /// <summary>The editor-built material when there is one. The runtime
        /// fallback exists so a scene generated before the material was
        /// added still outlines instead of drawing magenta; the URP Unlit
        /// shader is already in the build for tracers and visors.</summary>
        public static Material OutlineMaterial(Material supplied)
        {
            if (supplied != null)
                return supplied;
            if (_fallbackMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                    return null;
                _fallbackMaterial = new Material(shader);
                ConfigureOutlineMaterial(_fallbackMaterial);
            }
            return _fallbackMaterial;
        }

        /// <summary>Red, unlit, front faces culled. One definition, used by
        /// the editor setup for the asset and by the fallback above, so the
        /// two can never disagree about which way the hull faces.</summary>
        public static void ConfigureOutlineMaterial(Material material)
        {
            if (material == null)
                return;
            Color red = new Color(1f, 0.04f, 0.04f, 1f);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", red);
            material.color = red;
            // URP Unlit exposes _Cull; Front is what makes this a rim
            // instead of a slightly larger red target.
            if (material.HasProperty("_Cull"))
                material.SetFloat("_Cull", (float)CullMode.Front);
        }

        /// <summary>Grown size for one part's shell.</summary>
        public static Vector3 ShellSize(Vector3 partSize)
        {
            float grow = OutlineMetres * 2f;
            return new Vector3(partSize.x + grow, partSize.y + grow, partSize.z + grow);
        }

        public void Bind(TargetHealth health, Renderer[] shells)
        {
            _health = health;
            _shells = shells;
            _shown = false;
            for (int i = 0; i < _shells.Length; i++)
                _shells[i].enabled = false;
            if (!Registry.Contains(this))
                Registry.Add(this);
            Refresh();
        }

        private void OnEnable()
        {
            // Pooled targets come back with SetActive; settle the shells in
            // the same frame rather than showing last mode's state for one.
            Refresh();
        }

        private void OnDestroy()
        {
            Registry.Remove(this);
        }

        /// <summary>Stamp whose side this carrier is on (local
        /// player's team is the reference). Pooled match bots are
        /// re-stamped at build and every round setup, so a bot reused
        /// on the other team or a side swap can never keep last
        /// round's rim.</summary>
        public void SetRelation(OutlineRelation relation)
        {
            _relation = relation;
            Refresh();
        }

        private void Update()
        {
            // Death and auto-respawn both happen without telling us.
            // Enemy: death/respawn polling. Ally: failsafe only -
            // a shell left shown by any missed stamp hides next frame.
            if ((_highlightEnabled &&
                    _relation == OutlineRelation.Enemy) ||
                (_shown && _relation == OutlineRelation.Ally))
                Refresh();
        }

        private void Refresh()
        {
            if (_shells == null)
                return;
            bool wanted = OutlineLogic.ShouldShow(_relation,
                _highlightEnabled, _health == null || _health.IsAlive);
            if (wanted == _shown)
                return;
            _shown = wanted;
            for (int i = 0; i < _shells.Length; i++)
            {
                if (_shells[i] != null)
                    _shells[i].enabled = wanted;
            }
        }
    }
}
