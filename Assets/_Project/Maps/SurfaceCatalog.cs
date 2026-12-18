using System;
using System.Collections.Generic;
using UnityEngine;

namespace FpsTraining.Maps
{
    /// <summary>
    /// SurfaceType to presentation and one reserved number. Decal and
    /// hit-effect references may be empty in the greybox; the catalogue
    /// exists so combat code later asks one asset instead of growing a
    /// switch per weapon. PenetrationFactor is a placeholder multiplier
    /// for a future through-wall model and nothing reads it yet: stage 1
    /// does not implement penetration, and these values are tuning
    /// starting points, not measurements of any real or shipped game.
    /// </summary>
    [CreateAssetMenu(menuName = "FpsTraining/Surface Catalog", fileName = "SurfaceCatalog")]
    public sealed class SurfaceCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public SurfaceType Type;
            [Tooltip("Bullet-hole decal prefab. May be empty.")]
            public GameObject DecalPrefab;
            [Tooltip("Impact effect prefab. May be empty.")]
            public GameObject HitEffectPrefab;
            [Tooltip("Reserved damage multiplier through this surface, " +
                     "0 to 1. Not read by any stage 1 code.")]
            [Range(0f, 1f)]
            public float PenetrationFactor;
        }

        public Entry[] Entries = CreateDefaultEntries();

        public static Entry[] CreateDefaultEntries()
        {
            return new[]
            {
                new Entry { Type = SurfaceType.Concrete, PenetrationFactor = 0.3f },
                new Entry { Type = SurfaceType.Metal, PenetrationFactor = 0.45f },
                new Entry { Type = SurfaceType.Wood, PenetrationFactor = 0.7f },
                new Entry { Type = SurfaceType.Container, PenetrationFactor = 0.4f },
                new Entry { Type = SurfaceType.Glass, PenetrationFactor = 0.9f },
                new Entry { Type = SurfaceType.Ground, PenetrationFactor = 0f },
            };
        }

        public Entry Find(SurfaceType type)
        {
            if (Entries == null)
                return null;
            for (int i = 0; i < Entries.Length; i++)
                if (Entries[i] != null && Entries[i].Type == type)
                    return Entries[i];
            return null;
        }

        /// <summary>Every type exactly once, no negative or over-one
        /// factor. Returned as text so the validator and tests share
        /// one opinion.</summary>
        public List<string> Problems()
        {
            List<string> problems = new List<string>();
            foreach (SurfaceType type in Enum.GetValues(typeof(SurfaceType)))
            {
                int count = 0;
                if (Entries != null)
                    for (int i = 0; i < Entries.Length; i++)
                        if (Entries[i] != null && Entries[i].Type == type)
                            count++;
                if (count != 1)
                    problems.Add(type + " has " + count + " catalogue entries");
            }
            if (Entries != null)
                for (int i = 0; i < Entries.Length; i++)
                {
                    Entry entry = Entries[i];
                    if (entry == null)
                    {
                        problems.Add("entry " + i + " is null");
                        continue;
                    }
                    if (!Enum.IsDefined(typeof(SurfaceType), entry.Type))
                        problems.Add("entry " + i + " has an undefined surface type");
                    if (entry.PenetrationFactor < 0f || entry.PenetrationFactor > 1f)
                        problems.Add(entry.Type + " penetration factor " +
                                     entry.PenetrationFactor + " is outside 0..1");
                }
            return problems;
        }
    }
}
