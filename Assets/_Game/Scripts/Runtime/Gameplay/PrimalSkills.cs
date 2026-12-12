using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Neandertal yetenekleri: baslangicta HEPSI KILITLI. Iz takibi gozle yapilir; sezgi / okuma yetenekleri sonradan
    /// (Kabuk ile ya da yetenek agaciyla) acilir.
    ///  Veri   : Resources/PrimalSkillTree (SkillDefinition listesi). Yoksa Defaults() kullanilir.
    ///  Kayit  : yerel oyuncunun acilmis yetenekleri PlayerPrefs'te (PrefKey). Oyunda ag kodu yok; ag geldiginde
    ///           Has(player, id) oyuncu basina profil donecek sekilde genisletilir (cagri yerleri zaten oyuncuyu verebilir).
    ///  API    : Has, Unlock (bedelsiz: odul / hata ayiklama), TryBuy (Kabuk harcar, on kosullara bakar), Lock, UnlockAll, LockAll.
    /// </summary>
    public static class PrimalSkills
    {
        /// <summary>Q: yakindaki izler bir sure sari parlar.</summary>
        public const string TrackSense = "iz_sezgisi";
        /// <summary>Bakilan izin hangi hayvana ait oldugu ve tazeligi.</summary>
        public const string TrackReading = "iz_okuma";
        /// <summary>Diskinin turu ve kac saatlik oldugu.</summary>
        public const string DungReading = "diski_okuma";
        /// <summary>Yer tutucu: ruzgar yonunu sezme (henuz oyunda yok).</summary>
        public const string WindReading = "ruzgar_okuma";

        public const string PrefKey = "primal.skills.v1";

        /// <summary>Acilan / kilitlenen yetenek degisince.</summary>
        public static event System.Action Changed;

        static HashSet<string> unlocked;
        static List<SkillDefinition> defs;
        static readonly Dictionary<string, float> hintAt = new Dictionary<string, float>();

        /// <summary>Varsayilan yetenek listesi (agac varligi yoksa ve editor kurulumunda kullanilir).</summary>
        public static List<SkillDefinition> Defaults()
        {
            return new List<SkillDefinition>
            {
                SkillDefinition.Make(TrackReading, "İz Okuma",
                    "Bir ayak izine bakınca hangi hayvana ait olduğunu ve ne kadar taze olduğunu anlarsın.",
                    100, "İz Sürme", 0, true),
                SkillDefinition.Make(TrackSense, "İz Sürme Sezgisi",
                    "Q: çevredeki izler bir süre sarı parlar; izi uzaktan bile seçersin.",
                    250, "İz Sürme", 1, true, TrackReading),
                SkillDefinition.Make(DungReading, "Dışkı Okuma",
                    "Dışkıya bakınca hangi hayvanın bıraktığını ve kaç saat önce geçtiğini anlarsın.",
                    80, "İz Sürme", 0, true),
                SkillDefinition.Make(WindReading, "Rüzgâr Okuma",
                    "Rüzgârın yönünü sezersin; avın kokunu alıp almayacağını bilirsin. (yakında)",
                    120, "Doğa Bilgisi", 0, false),
            };
        }

        static void Load()
        {
            if (defs == null)
            {
                var tree = Resources.Load<PrimalSkillTree>("PrimalSkillTree");
                defs = new List<SkillDefinition>();
                if (tree != null) foreach (var d in tree.Skills) if (d != null && !string.IsNullOrEmpty(d.Id)) defs.Add(d);
                if (defs.Count == 0) defs = Defaults();
            }
            if (unlocked == null)
            {
                unlocked = new HashSet<string>();
                string s = PlayerPrefs.GetString(PrefKey, "");
                foreach (var id in s.Split(','))
                    if (!string.IsNullOrEmpty(id)) unlocked.Add(id.Trim());
            }
        }

        static void Save()
        {
            PlayerPrefs.SetString(PrefKey, string.Join(",", new List<string>(unlocked).ToArray()));
            PlayerPrefs.Save();
            if (Changed != null) Changed();
        }

        /// <summary>Tum tanimlar (agac arayuzu icin).</summary>
        public static IList<SkillDefinition> All { get { Load(); return defs; } }

        public static SkillDefinition Get(string id)
        {
            Load();
            foreach (var d in defs) if (d.Id == id) return d;
            return null;
        }

        public static string NameOf(string id) { var d = Get(id); return d != null ? d.DisplayName : id; }

        /// <summary>Yerel oyuncu bu yetenegi biliyor mu.</summary>
        public static bool Has(string id) { Load(); return unlocked.Contains(id); }

        /// <summary>Oyuncu basina sorgu (ag geldiginde oyuncunun profiline bakacak; simdilik tek yerel profil).</summary>
        public static bool Has(PrimalPlayer player, string id) { return Has(id); }

        /// <summary>Satin alinabilir mi: tanimli, acik degil, on kosullar acik, Kabuk yetiyor.</summary>
        public static bool CanBuy(string id, out string reason)
        {
            Load();
            reason = null;
            var d = Get(id);
            if (d == null) { reason = "Böyle bir yetenek yok"; return false; }
            if (unlocked.Contains(id)) { reason = "Zaten biliyorsun"; return false; }
            if (d.Prerequisites != null)
                foreach (var p in d.Prerequisites)
                    if (!string.IsNullOrEmpty(p) && !unlocked.Contains(p)) { reason = "Önce: " + NameOf(p); return false; }
            if (PrimalHud.Current != null && PrimalHud.Money < d.Cost) { reason = "Yetersiz Kabuk (" + d.Cost + ")"; return false; }
            return true;
        }

        /// <summary>Kabuk harcayarak ac (gelecekteki dukkan / agac arayuzu).</summary>
        public static bool TryBuy(string id)
        {
            string reason;
            if (!CanBuy(id, out reason)) return false;
            if (!PrimalHud.Spend(Get(id).Cost)) return false;
            return Unlock(id);
        }

        /// <summary>Bedelsiz ac (odul, hata ayiklama). Yeni acildiysa true.</summary>
        public static bool Unlock(string id)
        {
            Load();
            if (string.IsNullOrEmpty(id) || !unlocked.Add(id)) return false;
            Save();
            if (Application.isPlaying && PrimalHud.Current != null)
                PrimalHud.Toast("Yeni yetenek: " + NameOf(id), new Color(0.75f, 1f, 0.6f));
            return true;
        }

        public static void Lock(string id)
        {
            Load();
            if (unlocked.Remove(id)) Save();
        }

        public static void UnlockAll()
        {
            Load();
            foreach (var d in defs) unlocked.Add(d.Id);
            Save();
        }

        public static void LockAll()
        {
            Load();
            unlocked.Clear();
            Save();
        }

        /// <summary>Kilitli yetenegi kullanmaya calisinca kisa ipucu (yetenek basina en fazla 6 sn'de bir).</summary>
        public static void NotKnownHint(string id)
        {
            float last;
            if (hintAt.TryGetValue(id, out last) && Time.unscaledTime - last < 6f) return;
            hintAt[id] = Time.unscaledTime;
            PrimalHud.Toast("Bu yeteneği henüz bilmiyorsun: " + NameOf(id), new Color(0.85f, 0.8f, 0.7f));
        }

        /// <summary>Editor / test: onbellegi birak (PlayerPrefs yeniden okunur).</summary>
        public static void Reload() { unlocked = null; defs = null; Load(); if (Changed != null) Changed(); }
    }
}
