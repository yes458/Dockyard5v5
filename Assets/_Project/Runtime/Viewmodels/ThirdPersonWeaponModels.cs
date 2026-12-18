using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining
{
    /// <summary>
    /// Bot third-person weapons: six static Blender low models, prebuilt once
    /// per pooled bot and toggled. No RigBuilder per bot, no Animator, no
    /// per-tick work (Codex hard list) - the merged humanoid arms already
    /// hold this grip point, and the gun is visual only, so no collider or
    /// outline ever grows a bot.
    ///
    /// If the FBX has not been exported yet the bot is honestly unarmed and
    /// one warning says why; no C# stand-in gun is substituted for the six.
    /// The patch-v2 weapons (indices 7-12) have no FBX by design in this
    /// patch and use the original procedural fallback shared with the
    /// first-person rig, so a bot holding one is never empty-handed or
    /// holding the wrong gun.
    /// </summary>
    public sealed class BotWeaponMount : MonoBehaviour
    {
        /// <summary>Grip point the humanoid's hands were modelled round.</summary>
        public static readonly Vector3 GripPoint = new Vector3(0.14f, 1.34f, 0.18f);

        private static Material _lit, _emission;
        private static bool _warned;
        private static readonly Dictionary<string, Mesh> Decoded =
            new Dictionary<string, Mesh>();

        // Six FBX low models plus the starting pistol at 6, cloned from
        // the pistol low model below. Index 6 here is the controller's
        // appended match index, never the bot settings' WeaponRandom:
        // this mount is handed a WeaponData, not a settings value.
        // 0-5 FBX, 6 starting pistol clone, 7-12 patch-v2 procedural.
        private readonly GameObject[] _models = new GameObject[13];
        private int _shown = -1;

        public int ShownIndex { get { return _shown; } }

        public static Material LitMaterial()
        {
            if (_lit == null)
                _lit = MakeMaterial("ViewmodelLit", 1f);
            return _lit;
        }

        public static Material EmissionMaterial()
        {
            if (_emission == null)
                _emission = MakeMaterial("ViewmodelEmission", 0f);
            return _emission;
        }

        public static Material MakeMaterial(string name, float lighting)
        {
            Shader shader = Resources.Load<Shader>("Shaders/ViewmodelVertexColor")
                ?? Shader.Find("FpsTraining/ViewmodelVertexColor");
            Material material = new Material(shader) { name = name };
            material.SetFloat("_UseLighting", lighting);
            return material;
        }

        private void Awake()
        {
            WeaponPresentationData[] defaults = ViewmodelConfig.CreateDefaults();
            for (int i = 0; i < 6; i++)
            {
                GameObject prefab = Resources.Load<GameObject>(
                    OriginalWeaponModels.ThirdPersonResource(i));
                if (prefab == null)
                {
                    if (!_warned)
                    {
                        _warned = true;
                        Debug.LogWarning("[Viewmodels] Third-person FBX missing: "
                            + OriginalWeaponModels.ThirdPersonResource(i)
                            + " - run Tools/blender/build_viewmodels_bpy.py "
                            + "once official Blender is available. Bots are "
                            + "unarmed until then; no stand-in is drawn.");
                    }
                    continue;
                }
                GameObject model = Instantiate(prefab, transform, false);
                model.name = ViewmodelConfig.WeaponIds[i] + "_TP";
                // The knife hangs in the right fist, blade down and
                // forward clear of the left forearm that crosses to a
                // handguard that is not there (r7: blade up behind
                // that forearm, unreadable in the full-body shot).
                model.transform.localPosition = i == 5
                    ? new Vector3(0.205f, 1.335f, 0.255f) : GripPoint;
                model.transform.localRotation = i == 5
                    ? Quaternion.Euler(58f, 18f, 0f) : Quaternion.identity;
                // Low models read as flat cutouts at bot distance;
                // a little width is cheaper than a remodel.
                model.transform.localScale = i == 5
                    ? new Vector3(1.35f, 1.15f, 1.15f)
                    : new Vector3(1.35f, 1f, 1f);
                Dress(model.transform, i, defaults[i]);
                model.SetActive(false);
                _models[i] = model;
            }
            // The starting pistol: the original pistol low model without
            // whatever suppressor or glow parts the FBX names separately.
            // A placeholder silhouette at bot distance, and a pistol in
            // the hands rather than the Vandal an unknown id used to fall
            // back to. No seventh FBX was exported for it.
            if (_models[3] != null)
            {
                GameObject pistol = Instantiate(_models[3], transform, false);
                pistol.name = WeaponIds.StartingPistol + "_TP";
                Renderer[] parts =
                    pistol.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < parts.Length; i++)
                {
                    string name = parts[i].gameObject.name;
                    if (name.Contains("Suppressor") || name.Contains("Glow") ||
                            name.Contains("Halo") || name.Contains("Orbit"))
                        parts[i].gameObject.SetActive(false);
                }
                pistol.SetActive(false);
                _models[6] = pistol;
            }
            for (int i = 0; i < WeaponIds.PatchV2.Length; i++)
            {
                GameObject model = ProceduralWeaponFallback.Build(
                    WeaponIds.PatchV2[i], gameObject.layer);
                model.name = WeaponIds.PatchV2[i] + "_TP";
                model.transform.SetParent(transform, false);
                model.transform.localPosition = GripPoint;
                model.transform.localRotation = Quaternion.identity;
                model.SetActive(false);
                _models[7 + i] = model;
            }
            SetWeapon(0);
        }

        /// <summary>Match index for a weapon id, or -1. The one place
        /// third-person presentation maps ids to indices; 6 here is
        /// the starting pistol, never BotRunSettings.WeaponRandom.</summary>
        public static int IndexOfWeaponId(string weaponId)
        {
            if (weaponId == WeaponIds.StartingPistol) return 6;
            for (int i = 0; i < WeaponIds.PatchV2.Length; i++)
                if (WeaponIds.PatchV2[i] == weaponId) return 7 + i;
            return -1;
        }

        private static void Dress(Transform root, int index,
            WeaponPresentationData weapon)
        {
            Color[] palette = weapon.Palette(ViewmodelConfig.Hex(0x2E3440),
                ViewmodelConfig.Hex(0x51606E));
            // r1 capture: bright flat slabs (white Sheriff tube, yellow
            // Vandal); knock the low models down, keep emission slot.
            for (int c = 0; c < palette.Length; c++)
                if (c != 5) palette[c] = new Color(palette[c].r * 0.72f, palette[c].g * 0.72f, palette[c].b * 0.72f, 1f);
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshFilter filter = renderers[i].GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                {
                    string key = index + "/" + filter.sharedMesh.name;
                    Mesh mesh;
                    if (!Decoded.TryGetValue(key, out mesh))
                    {
                        mesh = ViewmodelMeshData.DecodedCopy(
                            filter.sharedMesh, palette);
                        Decoded[key] = mesh;
                    }
                    filter.sharedMesh = mesh;
                }
                string name = renderers[i].gameObject.name;
                renderers[i].sharedMaterial = name.Contains("Glow") ||
                    name.Contains("Halo") || name.Contains("Orbit") ||
                    (index == 5 && name.Contains("Blade"))
                    ? EmissionMaterial() : LitMaterial();
                renderers[i].shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        public void SetWeapon(int index)
        {
            index = Mathf.Clamp(index, 0, _models.Length - 1);
            if (_shown == index)
                return;
            for (int i = 0; i < _models.Length; i++)
                if (_models[i] != null)
                    _models[i].SetActive(i == index);
            _shown = index;
        }

        public void SetWeapon(WeaponData weapon)
        {
            // By stable id first: the starting pistol's display name is
            // in no six-weapon table, and falling back to 0 would put a
            // rifle in a pistol-round bot's hands.
            int byId = weapon != null
                ? IndexOfWeaponId(weapon.WeaponId) : -1;
            if (byId >= 0)
            {
                SetWeapon(byId);
                return;
            }
            int index = weapon != null
                ? OriginalWeaponModels.IndexOf(weapon.DisplayName) : 0;
            SetWeapon(index < 0 ? 0 : index);
        }

        /// <summary>A world copy of a weapon's low model for a drop, or
        /// null when the FBX is missing (the mount already warned once).
        /// The caller owns pooling, placement and the pickup trigger;
        /// this only says which original geometry a weapon id wears, so
        /// a dropped starting pistol and a bot's are the same gun.</summary>
        public GameObject CloneWorldModel(WeaponData weapon, Transform parent)
        {
            int byId = weapon != null
                ? IndexOfWeaponId(weapon.WeaponId) : -1;
            int index = byId >= 0 ? byId
                : weapon != null
                    ? OriginalWeaponModels.IndexOf(weapon.DisplayName) : -1;
            if (index < 0 || _models[index] == null)
                return null;
            GameObject model = Instantiate(_models[index], parent, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.SetActive(true);
            return model;
        }
    }
}
