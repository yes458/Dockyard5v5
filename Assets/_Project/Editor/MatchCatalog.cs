using System;
using System.Collections.Generic;
using FpsTraining.Economy;
using FpsTraining.Loadout;
using FpsTraining.Maps;
using FpsTraining.Match;
using UnityEditor;
using UnityEngine;

namespace FpsTraining.EditorTools
{
    /// <summary>Creates EconomyConfig/BuyCatalog only when missing, with
    /// one-time legacy MatchConfig migration. Existing tuning is never
    /// overwritten. Validation throws so batchmode setup fails loudly.</summary>
    internal static class MatchCatalog
    {
        public static MatchConfig Config(string root)
        {
            string path=root+"/Config/MatchConfig.asset";
            MatchConfig c=AssetDatabase.LoadAssetAtPath<MatchConfig>(path);
            if(c==null){c=ScriptableObject.CreateInstance<MatchConfig>();AssetDatabase.CreateAsset(c,path);}
            return c;
        }
        public static EconomyConfig Economy(string root,MatchConfig legacy)
        {
            string path=root+"/Config/EconomyConfig.asset";
            EconomyConfig e=AssetDatabase.LoadAssetAtPath<EconomyConfig>(path);
            if(e!=null)return e;
            e=EconomyConfig.CreateDefault(); MatchConfigMigration.CopyLegacyEconomy(legacy,e);
            AssetDatabase.CreateAsset(e,path); return e;
        }
        public static BuyCatalog Catalog(string root,MatchConfig legacy)
        {
            string path=root+"/Config/BuyCatalog.asset";
            BuyCatalog c=AssetDatabase.LoadAssetAtPath<BuyCatalog>(path);
            if(c!=null)return c;
            c=BuyCatalog.CreateDefault(); MatchConfigMigration.CopyLegacyPrices(legacy,c);
            AssetDatabase.CreateAsset(c,path); return c;
        }
        public static SpikeConfig Spike(string root)
        {
            string path=root+"/Config/SpikeConfig.asset";
            SpikeConfig c=AssetDatabase.LoadAssetAtPath<SpikeConfig>(path);
            if(c==null){c=SpikeConfig.CreateDefault();AssetDatabase.CreateAsset(c,path);}
            List<string> problems=c.Problems();
            if(problems.Count>0)throw new InvalidOperationException("[Spike] validation:\n"+string.Join("\n",problems.ToArray()));
            return c;
        }
        public static void Validate(MatchConfig config,EconomyConfig economy,BuyCatalog catalog,
            WeaponData[] rangeSix,WeaponData[] matchSeven)
        {
            List<string> p=new List<string>();
            p.AddRange(config.Problems());p.AddRange(economy.Problems());p.AddRange(catalog.Problems());
            if(rangeSix==null||rangeSix.Length!=6)p.Add("range weapons must stay six");
            if(matchSeven==null||matchSeven.Length!=7)p.Add("match weapons must be seven (6 range + starting pistol)");
            else{
                HashSet<string> ids=new HashSet<string>();
                for(int i=0;i<matchSeven.Length;i++){WeaponData w=matchSeven[i];
                    if(w==null){p.Add("match weapon null "+i);continue;}
                    if(!ids.Add(w.WeaponId))p.Add("duplicate weapon id "+w.WeaponId);
                    BuyCatalog.Entry e=catalog.Find(w.WeaponId);
                    if(e==null)p.Add("catalog missing "+w.WeaponId);
                    else if(!w.IsMelee&&(e.MagazineSize!=w.MagazineSize||e.ReserveAmmo!=w.ReserveAmmo))
                        p.Add("ammo mismatch "+w.WeaponId+" catalog "+e.MagazineSize+"/"+e.ReserveAmmo+" asset "+w.MagazineSize+"/"+w.ReserveAmmo);
                    if(w.Category==WeaponCategory.Sidearm&&WeaponData.CanAimDownSights(w))p.Add("sidearm can ADS "+w.WeaponId);
                }
                WeaponData sp=matchSeven[6];
                if(sp==null||sp.WeaponId!=ItemIds.StartingPistol||sp.InRangeRotation||sp.Category!=WeaponCategory.Sidearm)
                    p.Add("index 6 must be non-rotation starting pistol sidearm");
            }
            if(catalog.ArmorAbsorptionPercent!=66)p.Add("armor absorption must agree with DamageCalculator 66");
            if(p.Count>0)throw new InvalidOperationException("[Match] validation:\n"+string.Join("\n",p.ToArray()));
            Debug.Log("[Match] validation ok: 6 range + 7 match weapons, catalog ammo agrees, sidearms no ADS.");
        }
    }
}
