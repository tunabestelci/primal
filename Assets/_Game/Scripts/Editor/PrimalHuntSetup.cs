using System.Collections.Generic;
using System.Linq;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// "Primal/Faz 0/Av Testini Kur": tur verilerini ve iskeletli yaratik prefab'larini kurar
    /// (kemiklere mesh'ten olculen kapsuller, kinematik Rigidbody + CharacterJoint ragdoll, vurus bolgeleri),
    /// sahneye oyuncu, mizrak ve dogma alanlarini yerlestirir. Tekrar calistirilabilir.
    /// </summary>
    public static class PrimalHuntSetup
    {
        const string ActorDir = "Assets/_Game/Art/Models/Actors/";
        const string CreatureDir = "Assets/_Game/Art/Models/Creatures/";
        const string MatDir = "Assets/_Game/Art/Materials/";
        const string PrefabDir = "Assets/_Game/Prefabs/Creatures/";
        const string SpeciesDir = "Assets/_Game/Data/Species/";

        [MenuItem("Primal/Faz 0/Av Testini Kur")]
        public static void Setup()
        {
            EnsureLayers();
            var fxMat = EnsureMaterials(out var lineMat);

            var species = new List<PreySpecies>();
            var byId = new Dictionary<string, PreySpecies>();
            foreach (var def in Roster())
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(CreatureDir + def.Id + ".fbx") == null)
                {
                    Debug.LogWarning("[Primal] model yok, atlandi: " + def.Id);
                    continue;
                }
                var sp = EnsureSpecies(def.Id, def.Fill);
                TrackFor(def.Id, sp);
                sp.Prefab = BuildCreature(def, sp);
                EditorUtility.SetDirty(sp);
                species.Add(sp);
                byId[def.Id] = sp;
            }
            AssetDatabase.SaveAssets();

            // arazi -> Ground katmani
            var root = GameObject.Find("== ADA (uretilmis) ==");
            if (root != null)
            {
                var arazi = root.transform.Find("Arazi");
                if (arazi != null) foreach (Transform t in arazi) t.gameObject.layer = PrimalLayers.Ground;
            }

            foreach (var n in new[] { "_preview", "Av Oyunu", "PrimalFx", "PrimalHud", "PrimalFeel", "Takas Sunagi" })
            {
                var o = GameObject.Find(n);
                if (o != null) Object.DestroyImmediate(o);
            }
            AssetDatabase.DeleteAsset("Assets/_Game/Prefabs/Megaloceros.prefab"); // eski parcali model

            BuildPlayer(lineMat);
            BuildAltar();

            var game = new GameObject("Av Oyunu").AddComponent<PrimalHuntGame>();
            game.FxMaterial = fxMat;
            game.Species = species;
            game.Areas = new List<PrimalHuntGame.SpawnArea>();
            // bolgeler tasarim olceginde (ada 1.7 kat buyutuldu); her bolge biyomuna uygun turleri barindirir
            const float S = PrimalIslandBuilder.MapScale;
            System.Action<float, float, float, string[]> area = (x, z, r, ids) =>
            {
                var a = new PrimalHuntGame.SpawnArea { Center = new Vector2(x, z) * S, Radius = r * S };
                foreach (var id in ids) if (byId.ContainsKey(id)) a.Only.Add(byId[id]);
                if (a.Only.Count > 0) game.Areas.Add(a);
            };
            area(18f, -32f, 18f, new[] { "Hipparion", "Compsognathus", "Protoceratops" });          // baslangic cayiri
            area(-55f, -10f, 18f, new[] { "Hipparion", "Protoceratops", "Megaloceros" });
            area(95f, 20f, 18f, new[] { "Hipparion", "Megaloceros", "Gastornis", "DireWolf" });
            area(-60f, 75f, 22f, new[] { "Parasaurolophus", "Hipparion", "Megatherium" });          // lagun kiyisi
            area(-150f, -45f, 24f, new[] { "Entelodon", "Megaloceros", "Smilodon", "Megatherium" }); // koru
            area(135f, 55f, 22f, new[] { "Gastornis", "Megaloceros", "Compsognathus" });           // turkuaz aciklik
            area(190f, -20f, 26f, new[] { "Triceratops", "Stegosaurus", "Glyptodon", "Protoceratops", "Ankylosaurus" }); // altin bozkir
            area(165f, -105f, 24f, new[] { "Stegosaurus", "Glyptodon", "TRex", "Ankylosaurus" });
            area(-60f, 140f, 26f, new[] { "Mammoth", "Smilodon", "WoollyRhino", "DireWolf" });     // kuzey camligi
            area(95f, 125f, 24f, new[] { "Mammoth", "Megaloceros", "WoollyRhino" });
            area(110f, -75f, 24f, new[] { "TRex", "Gastornis", "Velociraptor" });                  // orman
            area(-195f, 30f, 22f, new[] { "Parasaurolophus", "Triceratops", "Velociraptor" });
            area(-80f, -150f, 24f, new[] { "Glyptodon", "Entelodon", "Protoceratops", "Velociraptor" });
            area(-5f, 150f, 18f, new[] { "CaveBear", "DireWolf" });                                 // magara cevresi
            area(-215f, -95f, 22f, new[] { "CaveBear", "Megatherium", "Entelodon" });
            area(230f, 60f, 22f, new[] { "WoollyRhino", "Megaloceros", "DireWolf" });
            area(55f, -120f, 20f, new[] { "Velociraptor", "Compsognathus", "Protoceratops" });     // fosil vadisi
            game.TargetPopulation = 140;
            game.RespawnDelay = 12f;
            game.IslandRadius = PrimalIslandBuilder.IslandR;
            game.TrackMaterial = TrackMaterial();
            var fx = new GameObject("PrimalFx").AddComponent<PrimalFx>();
            fx.Material = fxMat;
            fx.transform.SetParent(game.transform);

            EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
            EditorSceneManager.SaveScene(game.gameObject.scene);
            Debug.Log("[Primal] Av testi kuruldu ve sahne kaydedildi.");
        }

        // ------------------------------------------------------------------ tur verisi

        class SpeciesDef
        {
            public string Id;
            public System.Action<PreySpecies> Fill;
            public Color Fur = new Color(0.6f, 0.45f, 0.3f);
            public bool LongTail;
            public Vector2 Swing = new Vector2(20f, 40f), Flex = new Vector2(40f, 85f);
            public float GrazePitch = 60f;
            public Dictionary<string, int> Armor = new Dictionary<string, int>();   // kemik -> yon (0 her yon, 1 on, 2 ust)
        }

        static SpeciesDef D(string id, Color fur, System.Action<PreySpecies> fill) { return new SpeciesDef { Id = id, Fur = fur, Fill = fill }; }

        static void Combat(PreySpecies s, float dmg, float range, float cd, float kb, float chargeMul, int style, float fleeHealth, float aggro = 30f)
        {
            s.AttackDamage = dmg; s.AttackRange = range; s.AttackCooldown = cd; s.Knockback = kb;
            s.ChargeSpeedMul = chargeMul; s.AttackStyle = style; s.FleeHealth = fleeHealth; s.AggroRange = aggro;
        }

        static void Move(PreySpecies s, float walk, float run, float ws, float rs, float turn)
        {
            s.WalkSpeed = walk; s.RunSpeed = run; s.WalkStride = ws; s.RunStride = rs; s.TurnSpeedRun = turn;
        }

        static void Senses(PreySpecies s, float sight, float angle, float hearing, float alert)
        {
            s.SightRange = sight; s.SightAngle = angle; s.HearingRange = hearing; s.Alertness = alert;
        }

        /// <summary>Tum turler: kademe 1 (ucuz, kolay) -> kademe 5 (nadir, tehlikeli, cok degerli).</summary>
        static List<SpeciesDef> Roster()
        {
            var l = new List<SpeciesDef>();
            SpeciesDef d;

            d = D("Hipparion", new Color(0.8f, 0.6f, 0.38f), s =>
            {
                s.DisplayName = "Hipparion"; s.Tier = 1; s.Value = 15; s.WeightKg = 120f; s.Rarity = 1f;
                s.Description = "Uc parmakli kucuk tarih oncesi at. Cok urkek, cok hizli; surulerle gezer. Kolay ama az kazandirir.";
                s.HerdSize = new Vector2Int(4, 7); s.ScaleRange = new Vector2(0.9f, 1.08f);
                s.MaxHealth = 55f; s.HeadMultiplier = 2.2f;
                Move(s, 1.3f, 11.5f, 1.0f, 3.1f, 280f);
                s.Temper = PreyTemper.Skittish; Senses(s, 36f, 260f, 17f, 1.2f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(7f, 11f);
                Combat(s, 0f, 1.6f, 1.6f, 6f, 0.9f, 0, 1f); s.VoicePitch = 1.2f; s.Roars = false;
            });
            d.GrazePitch = 78f; l.Add(d);

            d = D("Compsognathus", new Color(0.5f, 0.6f, 0.25f), s =>
            {
                s.DisplayName = "Compsognathus"; s.Tier = 1; s.Value = 8; s.WeightKg = 4f; s.Rarity = 0.9f;
                s.Description = "Tavuk boyunda cevik dinozor. Kalabalik suruler halinde gezer; sikistirilinca hep birlikte bacaklarini didikler.";
                s.HerdSize = new Vector2Int(5, 9); s.ScaleRange = new Vector2(0.9f, 1.15f);
                s.MaxHealth = 12f; s.HeadMultiplier = 2f;
                Move(s, 1.1f, 9f, 0.45f, 1.5f, 380f);
                s.Temper = PreyTemper.Defensive; Senses(s, 26f, 280f, 15f, 1.4f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(4f, 7f);
                Combat(s, 5f, 0.9f, 0.9f, 1.5f, 1.0f, 1, 0.6f); s.VoicePitch = 2.3f; s.Roars = false;
            });
            d.LongTail = true; d.GrazePitch = 45f; d.Swing = new Vector2(30f, 50f); d.Flex = new Vector2(50f, 90f); l.Add(d);

            d = D("Protoceratops", new Color(0.8f, 0.65f, 0.42f), s =>
            {
                s.DisplayName = "Protoceratops"; s.Tier = 1; s.Value = 20; s.WeightKg = 150f; s.Rarity = 0.8f;
                s.Description = "Gagali, yakali kucuk seratops. Yavas ve inatci: rahatsiz edilince kafa atar.";
                s.HerdSize = new Vector2Int(2, 4); s.ScaleRange = new Vector2(0.9f, 1.1f);
                s.MaxHealth = 70f; s.HeadMultiplier = 1.8f;
                Move(s, 1.0f, 6.5f, 0.8f, 2.0f, 220f);
                s.Temper = PreyTemper.Defensive; Senses(s, 26f, 240f, 15f, 1f);
                s.AwarenessToFlee = 1.2f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 15f, 1.5f, 1.6f, 6f, 1.0f, 0, 0.3f); s.VoicePitch = 1.4f; s.Roars = false;
            });
            d.LongTail = true; d.GrazePitch = 35f; l.Add(d);

            d = D("Megaloceros", new Color(0.65f, 0.48f, 0.3f), s =>
            {
                s.DisplayName = "Megaloceros"; s.Tier = 2; s.Value = 45; s.WeightKg = 600f; s.Rarity = 0.6f;
                s.Description = "Dev geyik: 3.5 metrelik kurek boynuzlar. Uzaktan gorur, cok hizli kacar.";
                s.HerdSize = new Vector2Int(2, 4); s.ScaleRange = new Vector2(0.9f, 1.08f);
                s.MaxHealth = 140f; s.HeadMultiplier = 2f;
                Move(s, 1.5f, 13f, 1.4f, 4.2f, 220f);
                s.Temper = PreyTemper.Wary; Senses(s, 46f, 270f, 22f, 1.1f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(8f, 12f);
                Combat(s, 0f, 2f, 2f, 8f, 1f, 0, 1f); s.VoicePitch = 0.8f; s.Roars = false;
            });
            d.GrazePitch = 72f; l.Add(d);

            d = D("Entelodon", new Color(0.4f, 0.3f, 0.24f), s =>
            {
                s.DisplayName = "Entelodon"; s.Tier = 2; s.Value = 55; s.WeightKg = 400f; s.Rarity = 0.5f;
                s.Description = "\"Cehennem domuzu\". Yaklasani kovalar ve dev cenesiyle isirir. Tek basina avlanmasi risklidir.";
                s.HerdSize = new Vector2Int(1, 2); s.ScaleRange = new Vector2(0.92f, 1.08f);
                s.MaxHealth = 160f; s.HeadMultiplier = 1.6f;
                Move(s, 1.2f, 9f, 1.1f, 3.0f, 240f);
                s.Temper = PreyTemper.Defensive; Senses(s, 24f, 220f, 20f, 1f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 25f, 2.0f, 1.5f, 8f, 1.1f, 1, 0.15f, 20f); s.VoicePitch = 0.8f; s.Roars = true;
            });
            d.GrazePitch = 55f; l.Add(d);

            d = D("Glyptodon", new Color(0.55f, 0.45f, 0.35f), s =>
            {
                s.DisplayName = "Glyptodon"; s.Tier = 2; s.Value = 80; s.WeightKg = 1500f; s.Rarity = 0.45f;
                s.Description = "Kaplumbaga kabuklu dev armadillo. Kabuga mizrak islemez: basini ya da bacaklarini hedefle. Topuzlu kuyrugundan uzak dur.";
                s.HerdSize = new Vector2Int(1, 2); s.ScaleRange = new Vector2(0.92f, 1.08f);
                s.MaxHealth = 220f; s.HeadMultiplier = 2.6f;
                Move(s, 0.8f, 3.5f, 0.9f, 1.6f, 120f);
                s.Temper = PreyTemper.Defensive; Senses(s, 18f, 200f, 16f, 0.8f);
                s.AwarenessToFlee = 1.5f; s.FleeTime = new Vector2(4f, 6f);
                Combat(s, 30f, 3.2f, 2.2f, 11f, 0.6f, 2, 0f, 14f); s.VoicePitch = 0.6f; s.Roars = false;
            });
            d.LongTail = true; d.GrazePitch = 25f; d.Swing = new Vector2(16f, 30f); d.Flex = new Vector2(25f, 45f);
            d.Armor["Hips"] = 0; d.Armor["Spine"] = 0; l.Add(d);

            d = D("Gastornis", new Color(0.35f, 0.42f, 0.48f), s =>
            {
                s.DisplayName = "Gastornis"; s.Tier = 3; s.Value = 90; s.WeightKg = 350f; s.Rarity = 0.35f;
                s.Description = "Iki metrelik ucamayan dev kus. Bolgesine gireni gorur gormez kovalar; gagasi kemik kirar.";
                s.HerdSize = new Vector2Int(1, 2); s.ScaleRange = new Vector2(0.92f, 1.08f);
                s.MaxHealth = 150f; s.HeadMultiplier = 2.2f;
                Move(s, 1.4f, 11.5f, 1.2f, 3.6f, 300f);
                s.Temper = PreyTemper.Aggressive; Senses(s, 40f, 260f, 22f, 1.1f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 28f, 2.2f, 1.4f, 9f, 0.85f, 1, 0.2f, 26f); s.VoicePitch = 1.5f; s.Roars = true;
            });
            d.GrazePitch = 60f; d.Swing = new Vector2(28f, 48f); d.Flex = new Vector2(45f, 90f); l.Add(d);

            d = D("Smilodon", new Color(0.78f, 0.6f, 0.36f), s =>
            {
                s.DisplayName = "Smilodon"; s.Tier = 3; s.Value = 120; s.WeightKg = 300f; s.Rarity = 0.3f;
                s.Description = "Kilic disli kedi. Avlanan sizsiniz: sessizce yaklasir, atilir ve isirir. Kafasina tek iyi atis yeter.";
                s.HerdSize = new Vector2Int(1, 1); s.ScaleRange = new Vector2(0.92f, 1.08f);
                s.MaxHealth = 160f; s.HeadMultiplier = 2.4f;
                Move(s, 1.3f, 13.5f, 1.2f, 3.8f, 320f);
                s.Temper = PreyTemper.Aggressive; Senses(s, 45f, 240f, 26f, 1.2f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 38f, 2.2f, 1.3f, 10f, 0.95f, 1, 0.25f, 34f); s.VoicePitch = 0.9f; s.Roars = true;
            });
            d.GrazePitch = 40f; d.Swing = new Vector2(24f, 48f); l.Add(d);

            d = D("Parasaurolophus", new Color(0.78f, 0.6f, 0.3f), s =>
            {
                s.DisplayName = "Parasaurolophus"; s.Tier = 3; s.Value = 110; s.WeightKg = 2500f; s.Rarity = 0.45f;
                s.Description = "Boru ibikli otcul dinozor. Surusu birbirini uyarir; kacarken yolundaki her seyi ezer. Agirdir: ekip ya da kasaplik gerekir.";
                s.HerdSize = new Vector2Int(3, 5); s.ScaleRange = new Vector2(0.9f, 1.08f);
                s.MaxHealth = 300f; s.HeadMultiplier = 2f;
                Move(s, 1.6f, 9f, 2.0f, 4.5f, 160f);
                s.Temper = PreyTemper.Wary; Senses(s, 50f, 280f, 28f, 1.1f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(8f, 12f);
                Combat(s, 0f, 3f, 2f, 10f, 1f, 3, 1f); s.VoicePitch = 0.5f; s.Roars = true;
            });
            d.LongTail = true; d.GrazePitch = 45f; d.Swing = new Vector2(18f, 34f); l.Add(d);

            d = D("Mammoth", new Color(0.48f, 0.3f, 0.18f), s =>
            {
                s.DisplayName = "Yunlu Mamut"; s.Tier = 4; s.Value = 220; s.WeightKg = 6000f; s.Rarity = 0.25f;
                s.Description = "Altı ton et ve kurk. Suru yavrusunu korur: fil disleriyle savurur, ezer. Kasapliksiz tasinamaz.";
                s.HerdSize = new Vector2Int(2, 4); s.ScaleRange = new Vector2(0.9f, 1.05f);
                s.MaxHealth = 600f; s.HeadMultiplier = 1.6f;
                Move(s, 1.5f, 6.5f, 2.6f, 5.0f, 110f);
                s.Temper = PreyTemper.Defensive; Senses(s, 30f, 240f, 28f, 0.9f);
                s.AwarenessToFlee = 1.3f; s.FleeTime = new Vector2(6f, 9f);
                Combat(s, 45f, 4.6f, 2.0f, 16f, 1f, 0, 0.1f, 22f); s.VoicePitch = 0.45f; s.Roars = true;
            });
            d.GrazePitch = 22f; d.Swing = new Vector2(16f, 28f); d.Flex = new Vector2(25f, 50f); l.Add(d);

            d = D("Triceratops", new Color(0.48f, 0.55f, 0.36f), s =>
            {
                s.DisplayName = "Triceratops"; s.Tier = 4; s.Value = 260; s.WeightKg = 7000f; s.Rarity = 0.2f;
                s.Description = "Uc boynuzlu dev. Kemik yaka onden gelen mizragi sektirir: yandan ya da arkadan vur. Kafayi indirip hucum eder.";
                s.HerdSize = new Vector2Int(1, 3); s.ScaleRange = new Vector2(0.9f, 1.05f);
                s.MaxHealth = 650f; s.HeadMultiplier = 1.5f;
                Move(s, 1.3f, 7f, 2.5f, 5.0f, 120f);
                s.Temper = PreyTemper.Defensive; Senses(s, 30f, 220f, 24f, 0.9f);
                s.AwarenessToFlee = 1.3f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 55f, 5.0f, 2.2f, 18f, 1.2f, 0, 0f, 24f); s.VoicePitch = 0.5f; s.Roars = true;
            });
            d.LongTail = true; d.GrazePitch = 25f; d.Swing = new Vector2(16f, 30f); d.Flex = new Vector2(25f, 50f);
            d.Armor["Head"] = 1; l.Add(d);

            d = D("Stegosaurus", new Color(0.45f, 0.55f, 0.3f), s =>
            {
                s.DisplayName = "Stegosaurus"; s.Tier = 4; s.Value = 240; s.WeightKg = 5000f; s.Rarity = 0.2f;
                s.Description = "Sirti plakalarla kapli; yukaridan gelen mizrak seker. Arkasini doner ve dikenli kuyruguyla savurur.";
                s.HerdSize = new Vector2Int(1, 3); s.ScaleRange = new Vector2(0.9f, 1.05f);
                s.MaxHealth = 550f; s.HeadMultiplier = 2.5f;
                Move(s, 1.1f, 5f, 2.2f, 3.8f, 100f);
                s.Temper = PreyTemper.Defensive; Senses(s, 24f, 220f, 22f, 0.8f);
                s.AwarenessToFlee = 1.4f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 50f, 6.0f, 2.4f, 16f, 0.7f, 2, 0f, 18f); s.VoicePitch = 0.55f; s.Roars = false;
            });
            d.LongTail = true; d.GrazePitch = 35f; d.Swing = new Vector2(16f, 30f); d.Flex = new Vector2(25f, 50f);
            d.Armor["Hips"] = 2; d.Armor["Spine"] = 2; l.Add(d);

            d = D("TRex", new Color(0.4f, 0.38f, 0.25f), s =>
            {
                s.DisplayName = "Tyrannosaurus"; s.Tier = 5; s.Value = 600; s.WeightKg = 8000f; s.Rarity = 0.08f;
                s.Description = "Adanin efendisi. Kukrer, kovalar, tek isirikta yere serer. Ekip, plan ve cok mizrak ister.";
                s.HerdSize = new Vector2Int(1, 1); s.ScaleRange = new Vector2(0.95f, 1.05f);
                s.MaxHealth = 900f; s.HeadMultiplier = 2f;
                Move(s, 1.8f, 10f, 3.0f, 6.5f, 140f);
                s.Temper = PreyTemper.Aggressive; Senses(s, 60f, 230f, 35f, 1.1f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(6f, 9f);
                Combat(s, 70f, 6.0f, 2.0f, 20f, 0.8f, 1, 0.1f, 55f); s.VoicePitch = 0.35f; s.Roars = true;
                s.ChargeTime = new Vector2(8f, 14f);
            });
            d.LongTail = true; d.GrazePitch = 30f; d.Swing = new Vector2(22f, 40f); d.Flex = new Vector2(35f, 75f); l.Add(d);

            // ---- 3. dalga
            d = D("DireWolf", new Color(0.55f, 0.52f, 0.48f), s =>
            {
                s.DisplayName = "Dev Kurt"; s.Tier = 2; s.Value = 30; s.WeightKg = 65f; s.Rarity = 0.55f;
                s.Description = "Surude avlanir. Tek kurt kacar; suru seni cevreler ve yanlardan isirir. Once lideri dusur.";
                s.HerdSize = new Vector2Int(3, 5); s.ScaleRange = new Vector2(0.92f, 1.08f);
                s.MaxHealth = 55f; s.HeadMultiplier = 2.4f;
                Move(s, 1.5f, 13f, 1.1f, 3.4f, 340f);
                s.Temper = PreyTemper.Aggressive; Senses(s, 42f, 260f, 30f, 1.25f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 16f, 1.7f, 1.0f, 5f, 1.0f, 1, 0.35f, 30f); s.VoicePitch = 1.0f; s.Roars = true;
            });
            d.LongTail = true; d.GrazePitch = 45f; d.Swing = new Vector2(24f, 50f); l.Add(d);

            d = D("Velociraptor", new Color(0.72f, 0.45f, 0.25f), s =>
            {
                s.DisplayName = "Velociraptor"; s.Tier = 2; s.Value = 28; s.WeightKg = 20f; s.Rarity = 0.5f;
                s.Description = "Tuylu, orak pencesiyle sicrar. Uclu dortlu gruplar halinde kusatir; cok hizli ama kirilgan.";
                s.HerdSize = new Vector2Int(3, 4); s.ScaleRange = new Vector2(0.92f, 1.08f);
                s.MaxHealth = 35f; s.HeadMultiplier = 2.5f;
                Move(s, 1.6f, 14.5f, 0.8f, 2.6f, 380f);
                s.Temper = PreyTemper.Aggressive; Senses(s, 40f, 260f, 28f, 1.3f);
                s.AwarenessToFlee = 1f; s.FleeTime = new Vector2(4f, 7f);
                Combat(s, 14f, 1.5f, 0.9f, 4f, 1.05f, 1, 0.3f, 28f); s.VoicePitch = 1.6f; s.Roars = true;
            });
            d.LongTail = true; d.GrazePitch = 50f; d.Swing = new Vector2(26f, 52f); l.Add(d);

            d = D("CaveBear", new Color(0.43f, 0.29f, 0.19f), s =>
            {
                s.DisplayName = "Magara Ayisi"; s.Tier = 3; s.Value = 160; s.WeightKg = 500f; s.Rarity = 0.3f;
                s.Description = "Magaranin sahibi. Yaklasani once uyarir; ustune gelirsen arka ayaklarina kalkip pencesiyle ezer.";
                s.HerdSize = new Vector2Int(1, 1); s.ScaleRange = new Vector2(0.92f, 1.1f);
                s.MaxHealth = 260f; s.HeadMultiplier = 2.0f;
                Move(s, 1.2f, 10.5f, 1.4f, 3.6f, 220f);
                s.Temper = PreyTemper.Aggressive; Senses(s, 30f, 230f, 26f, 1.0f);
                s.AwarenessToFlee = 1.1f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 42f, 2.6f, 1.6f, 14f, 0.95f, 3, 0.15f, 22f); s.VoicePitch = 0.6f; s.Roars = true;
            });
            d.GrazePitch = 45f; d.Swing = new Vector2(18f, 36f); l.Add(d);

            d = D("WoollyRhino", new Color(0.6f, 0.38f, 0.22f), s =>
            {
                s.DisplayName = "Yunlu Gergedan"; s.Tier = 4; s.Value = 300; s.WeightKg = 2500f; s.Rarity = 0.22f;
                s.Description = "Iki boynuzlu, yunlu tank. Gormesi zayif ama kokuyu alinca basini egip dumduz hucum eder. Yana cekil, yanindan vur.";
                s.HerdSize = new Vector2Int(1, 2); s.ScaleRange = new Vector2(0.92f, 1.06f);
                s.MaxHealth = 420f; s.HeadMultiplier = 1.6f;
                Move(s, 1.3f, 9.5f, 2.0f, 4.6f, 120f);
                s.Temper = PreyTemper.Aggressive; Senses(s, 18f, 200f, 34f, 1.0f);
                s.AwarenessToFlee = 1.2f; s.FleeTime = new Vector2(6f, 9f);
                Combat(s, 50f, 3.6f, 2.0f, 22f, 1.25f, 0, 0.1f, 26f); s.VoicePitch = 0.55f; s.Roars = true;
                s.ChargeTime = new Vector2(4f, 7f);
            });
            d.GrazePitch = 30f; d.Swing = new Vector2(18f, 32f); d.Flex = new Vector2(30f, 60f);
            d.Armor["Head"] = 1; l.Add(d);

            d = D("Megatherium", new Color(0.48f, 0.42f, 0.33f), s =>
            {
                s.DisplayName = "Megatherium"; s.Tier = 4; s.Value = 250; s.WeightKg = 4000f; s.Rarity = 0.25f;
                s.Description = "Dev yer tembel hayvani. Yavas ama sikisinca arka ayaklarina kalkip orak pencelerini savurur.";
                s.HerdSize = new Vector2Int(1, 2); s.ScaleRange = new Vector2(0.92f, 1.06f);
                s.MaxHealth = 520f; s.HeadMultiplier = 1.8f;
                Move(s, 0.9f, 4.8f, 1.8f, 3.2f, 90f);
                s.Temper = PreyTemper.Defensive; Senses(s, 22f, 220f, 22f, 0.8f);
                s.AwarenessToFlee = 1.4f; s.FleeTime = new Vector2(6f, 10f);
                Combat(s, 48f, 3.8f, 2.2f, 18f, 0.8f, 3, 0f, 16f); s.VoicePitch = 0.5f; s.Roars = true;
            });
            d.GrazePitch = 30f; d.Swing = new Vector2(14f, 26f); d.Flex = new Vector2(25f, 50f); l.Add(d);

            d = D("Ankylosaurus", new Color(0.62f, 0.54f, 0.36f), s =>
            {
                s.DisplayName = "Ankylosaurus"; s.Tier = 4; s.Value = 280; s.WeightKg = 6000f; s.Rarity = 0.2f;
                s.Description = "Yuruyen kale. Sirtindaki kemik zirh ustten gelen mizragi sektirir; alttan, yandan bacaklara vur. Kuyruk topuzu kemik kirar.";
                s.HerdSize = new Vector2Int(1, 2); s.ScaleRange = new Vector2(0.92f, 1.05f);
                s.MaxHealth = 600f; s.HeadMultiplier = 1.8f;
                Move(s, 1.0f, 4.2f, 2.0f, 3.4f, 90f);
                s.Temper = PreyTemper.Defensive; Senses(s, 22f, 220f, 22f, 0.8f);
                s.AwarenessToFlee = 1.5f; s.FleeTime = new Vector2(5f, 8f);
                Combat(s, 60f, 6.2f, 2.4f, 22f, 0.7f, 2, 0f, 16f); s.VoicePitch = 0.5f; s.Roars = true;
            });
            d.LongTail = true; d.GrazePitch = 20f; d.Swing = new Vector2(14f, 26f); d.Flex = new Vector2(25f, 45f);
            d.Armor["Hips"] = 2; d.Armor["Spine"] = 2; d.Armor["Neck1"] = 2; l.Add(d);

            // denge tablosu (Captures/agents/ai/balance.md) yukaridaki degerlerin ustune yazilir
            foreach (var def in l)
            {
                var id = def.Id; var baseFill = def.Fill;
                def.Fill = s => { baseFill(s); ApplyBalance(id, s); };
            }
            return l;
        }

        // id: MaxHealth, Hide, MaxHitFrac, HeadMultiplier, AttackDamage, AttackCooldown, AttackWindup, SmellRange
        static readonly Dictionary<string, float[]> BalanceTable = new Dictionary<string, float[]>
        {
            { "TRex",            new[] { 640f, 6f, 0.22f, 2.2f, 85f, 2.8f, 0.75f, 70f } },
            { "Mammoth",         new[] { 560f, 5f, 0.25f, 2.0f, 50f, 2.4f, 0.6f, 45f } },
            { "Triceratops",     new[] { 400f, 4f, 0.3f, 2.0f, 50f, 2.4f, 0.55f, 35f } },
            { "WoollyRhino",     new[] { 380f, 4f, 0.3f, 2.0f, 45f, 2.2f, 0.5f, 60f } },
            { "CaveBear",        new[] { 360f, 3f, 0.3f, 2.2f, 40f, 1.9f, 0.55f, 70f } },
            { "Stegosaurus",     new[] { 420f, 4f, 0.3f, 2.5f, 45f, 2.6f, 0.5f, 0f } },
            { "Ankylosaurus",    new[] { 380f, 5f, 0.3f, 2.0f, 50f, 2.6f, 0.55f, 0f } },
            { "Megatherium",     new[] { 400f, 4f, 0.3f, 2.0f, 42f, 2.4f, 0.6f, 0f } },
            { "Parasaurolophus", new[] { 300f, 3f, 0f, 2.0f, 0f, 2.0f, 0f, 0f } },
            { "Glyptodon",       new[] { 200f, 2f, 0f, 2.6f, 28f, 2.4f, 0.45f, 0f } },
            { "Megaloceros",     new[] { 150f, 1f, 0f, 2.0f, 0f, 2.0f, 0f, 0f } },
            { "Entelodon",       new[] { 170f, 1f, 0f, 2.0f, 22f, 1.6f, 0.35f, 60f } },
            { "Gastornis",       new[] { 150f, 0f, 0f, 2.2f, 25f, 1.6f, 0.35f, 45f } },
            { "Smilodon",        new[] { 140f, 0f, 0f, 2.8f, 36f, 1.7f, 0.38f, 55f } },
            { "DireWolf",        new[] { 110f, 0f, 0f, 2.4f, 10f, 1.3f, 0.3f, 65f } },
            { "Velociraptor",    new[] { 105f, 0f, 0f, 2.5f, 12f, 1.2f, 0.3f, 55f } },
            { "Hipparion",       new[] { 60f, 0f, 0f, 2.2f, 0f, 1.6f, 0f, 0f } },
            { "Protoceratops",   new[] { 85f, 1f, 0f, 1.8f, 12f, 1.7f, 0.32f, 0f } },
            { "Compsognathus",   new[] { 20f, 0f, 0f, 2.0f, 4f, 1.1f, 0.25f, 0f } },
        };

        static void ApplyBalance(string id, PreySpecies s)
        {
            float[] b;
            if (!BalanceTable.TryGetValue(id, out b)) return;
            s.MaxHealth = b[0]; s.Hide = b[1]; s.MaxHitFrac = b[2]; s.HeadMultiplier = b[3];
            s.AttackDamage = b[4]; s.AttackCooldown = b[5]; s.AttackWindup = b[6]; s.SmellRange = b[7];
        }

        // ayak izi bicimi: 0 toynak, 1 pence, 2 uc parmak, 3 yuvarlak
        static void TrackFor(string id, PreySpecies s)
        {
            int k; float size = 1f;
            switch (id)
            {
                case "DireWolf": case "Smilodon": k = 1; size = 1.3f; break;
                case "CaveBear": k = 1; size = 1.1f; break;
                case "Megatherium": k = 1; size = 0.9f; break;
                case "Compsognathus": case "Velociraptor": k = 2; size = 1.4f; break;
                case "Gastornis": k = 2; size = 1.5f; break;
                case "TRex": case "Parasaurolophus": k = 2; size = 0.85f; break;
                case "Mammoth": case "Triceratops": case "Stegosaurus": case "Ankylosaurus": case "Glyptodon": k = 3; size = 0.8f; break;
                case "Protoceratops": k = 3; size = 1.1f; break;
                default: k = 0; size = 1.1f; break;   // Hipparion, Megaloceros, Entelodon, WoollyRhino
            }
            s.TrackKind = k;
            s.TrackSize = size;
        }

        static Material TrackMaterial()
        {
            const string path = "Assets/_Game/Art/Materials/M_Track.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Primal/Track"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("Primal/Track");
            m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Textures/Tracks.png"));
            EditorUtility.SetDirty(m);
            return m;
        }

        static PreySpecies EnsureSpecies(string id, System.Action<PreySpecies> fill)
        {
            System.IO.Directory.CreateDirectory(SpeciesDir);
            string p = SpeciesDir + "Species_" + id + ".asset";
            var s = AssetDatabase.LoadAssetAtPath<PreySpecies>(p);
            if (s == null)
            {
                s = ScriptableObject.CreateInstance<PreySpecies>();
                AssetDatabase.CreateAsset(s, p);
            }
            fill(s);
            EditorUtility.SetDirty(s);
            return s;
        }

        // ------------------------------------------------------------------ yaratik prefab'i

        class ColDef
        {
            public string Bone; public string[] Covers; public float Mass; public float Mult; public bool Head;
            public string Parent; public float Low, High, Swing1, Swing2;
        }

        static ColDef C(string bone, string[] covers, float mass, float mult, string parent, float low, float high, float s1, float s2, bool head = false)
        {
            return new ColDef { Bone = bone, Covers = covers, Mass = mass, Mult = mult, Parent = parent, Low = low, High = high, Swing1 = s1, Swing2 = s2, Head = head };
        }

        static List<ColDef> BodyDefs(float headMult, bool longTail, bool trunk)
        {
            var l = new List<ColDef>
            {
                C("Hips", longTail ? new[] { "Hips" } : new[] { "Hips", "Tail1", "Tail2", "Tail3" }, 0.25f, 1f, null, 0, 0, 0, 0),
                C("Spine", new[] { "Spine", "Arm_L", "Arm_R" }, 0.25f, 1.25f, "Hips", -15, 15, 12, 10),
                C("Neck1", new[] { "Neck1", "Neck2" }, 0.08f, 1.4f, "Spine", -45, 35, 30, 20),
                C("Head", new[] { "Head", "Jaw", "Ear_L", "Ear_R" }, 0.06f, headMult, "Neck1", -40, 40, 30, 20, true),
            };
            if (longTail)
            {
                l.Add(C("Tail1", new[] { "Tail1" }, 0.08f, 0.7f, "Hips", -25, 25, 25, 15));
                l.Add(C("Tail2", new[] { "Tail2", "Tail3", "Tail4" }, 0.04f, 0.5f, "Tail1", -30, 30, 30, 20));
            }
            if (trunk) l.Add(C("Trunk1", new[] { "Trunk1", "Trunk2", "Trunk3" }, 0.02f, 1.2f, "Head", -40, 40, 30, 20));
            foreach (var s in new[] { "L", "R" })
            {
                l.Add(C("UpperArm_" + s, new[] { "UpperArm_" + s }, 0.05f, 0.6f, "Spine", -60, 50, 18, 12));
                l.Add(C("Forearm_" + s, new[] { "Forearm_" + s, "CannonF_" + s, "HoofF_" + s }, 0.04f, 0.5f, "UpperArm_" + s, -10, 100, 6, 6));
                l.Add(C("Thigh_" + s, new[] { "Thigh_" + s }, 0.05f, 0.7f, "Hips", -60, 50, 18, 12));
                l.Add(C("Shin_" + s, new[] { "Shin_" + s, "CannonB_" + s, "HoofB_" + s }, 0.04f, 0.5f, "Thigh_" + s, -100, 10, 6, 6));
            }
            return l;
        }

        // ---------------------------------------------------------------- gorunum (doku + kurk)
        class Look { public float FurLen, Density = 380f, Droop = 0.6f, Thin = 1f, RootDark = 0.55f, SkinSpec, Bump = 1f; public int Shells; }

        static Look LookFor(string id)
        {
            switch (id)
            {
                case "Hipparion": return new Look { FurLen = 0.022f, Density = 420f, Shells = 6, Droop = 0.3f };
                case "Smilodon": return new Look { FurLen = 0.028f, Density = 430f, Shells = 7, Droop = 0.3f };
                case "Megaloceros": return new Look { FurLen = 0.04f, Density = 380f, Shells = 7, Droop = 0.5f };
                case "Entelodon": return new Look { FurLen = 0.05f, Density = 240f, Shells = 7, Thin = 1.35f, Droop = 0.2f };
                case "Mammoth": return new Look { FurLen = 0.17f, Density = 300f, Shells = 12, Droop = 1.3f, Thin = 0.9f, RootDark = 0.65f };
                case "WoollyRhino": return new Look { FurLen = 0.12f, Density = 320f, Shells = 11, Droop = 1.1f, Thin = 0.95f, RootDark = 0.6f };
                case "CaveBear": return new Look { FurLen = 0.09f, Density = 340f, Shells = 10, Droop = 0.8f };
                case "DireWolf": return new Look { FurLen = 0.045f, Density = 420f, Shells = 8, Droop = 0.5f };
                case "Megatherium": return new Look { FurLen = 0.13f, Density = 280f, Shells = 11, Droop = 1.4f, Thin = 0.9f };
                case "Gastornis": return new Look { FurLen = 0.05f, Density = 170f, Shells = 7, Thin = 0.85f, Droop = 0.9f, RootDark = 0.45f };
                case "Velociraptor": return new Look { FurLen = 0.03f, Density = 200f, Shells = 6, Thin = 0.9f, Droop = 0.6f, RootDark = 0.45f };
                case "Glyptodon": return new Look { SkinSpec = 0.25f, Bump = 1.2f };
                default: return new Look { SkinSpec = 0.4f, Bump = 1.1f };   // pullu dinozorlar
            }
        }

        static Material SaveMat(Material m, string path)
        {
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); EditorUtility.SetDirty(old); Object.DestroyImmediate(m); return old; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Tur malzemesi (+ kurk kabuklari). Doku yoksa eski vertex rengi malzemesi.</summary>
        static void CreatureMaterials(string id, out Material baseMat, out Material[] shells)
        {
            const string dir = MatDir + "Creatures/";
            if (!AssetDatabase.IsValidFolder(MatDir + "Creatures")) AssetDatabase.CreateFolder(MatDir.TrimEnd('/'), "Creatures");
            var proto = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "M_Creature.mat");
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Textures/Creatures/" + id + "_A.png");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Textures/Creatures/" + id + "_N.png");
            var noise = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Textures/FurNoise.png");
            shells = new Material[0];
            if (albedo == null) { baseMat = proto; return; }
            var lk = LookFor(id);
            var m = new Material(proto);
            m.SetTexture("_BaseMap", albedo);
            if (normal != null) m.SetTexture("_BumpMap", normal);
            m.SetTexture("_FurNoise", noise);
            m.SetFloat("_UseTex", 1f);
            m.SetFloat("_BumpScale", lk.Bump);
            m.SetFloat("_SkinSpec", lk.SkinSpec);
            m.SetFloat("_FurLength", lk.FurLen);
            m.SetFloat("_FurDensity", lk.Density);
            m.SetFloat("_FurDroop", lk.Droop);
            m.SetFloat("_FurThin", lk.Thin);
            m.SetFloat("_FurRootDark", lk.RootDark);
            m.SetFloat("_ShellH", 0f);
            // yakin plan gozenek/kirisik detayi + kovuk koyulugu (pul aralari, deri kivrimlari)
            m.SetTexture("_DetailNormal", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Game/Art/Textures/DetailNoise_N.png"));
            m.SetFloat("_DetailTiling", lk.FurLen > 0f ? 34f : 52f);
            m.SetFloat("_DetailStrength", lk.FurLen > 0f ? 0.3f : 0.6f);
            m.SetFloat("_Cavity", lk.FurLen > 0f ? 0.5f : 0.85f);
            baseMat = SaveMat(m, dir + "M_" + id + ".mat");
            if (lk.Shells <= 0 || lk.FurLen <= 0f) return;
            var furShader = Shader.Find("Primal/CreatureFur");
            shells = new Material[lk.Shells];
            for (int k = 0; k < lk.Shells; k++)
            {
                var f = new Material(baseMat);
                f.shader = furShader;
                f.SetFloat("_ShellH", (k + 1f) / lk.Shells);
                f.renderQueue = 2450 + k;
                shells[k] = SaveMat(f, dir + "M_" + id + "_Fur" + k + ".mat");
            }
        }

        static GameObject BuildCreature(SpeciesDef def, PreySpecies species)
        {
            string id = def.Id;
            float totalMass = Mathf.Clamp(species.WeightKg, 20f, 4000f);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(CreatureDir + id + ".fbx");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            go.name = id;
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            var anim = go.GetComponent<Animator>();
            if (anim) Object.DestroyImmediate(anim);

            var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
            smr.updateWhenOffscreen = false;
            Material baseMat; Material[] shells;
            CreatureMaterials(id, out baseMat, out shells);
            smr.sharedMaterials = new[] { baseMat };
            if (shells.Length > 0)
            {
                var lod = go.AddComponent<PrimalFurLod>();
                lod.Far = new[] { baseMat };
                lod.Near = new[] { baseMat }.Concat(shells).ToArray();
            }
            smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var mesh = smr.sharedMesh;
            var verts = mesh.vertices;
            var weights = mesh.boneWeights;
            var bones = smr.bones;
            var boneIndex = new Dictionary<string, int>();
            for (int i = 0; i < bones.Length; i++) boneIndex[bones[i].name] = i;

            var rig = go.AddComponent<PrimalCreatureRig>();
            rig.SwingAngle = def.Swing; rig.FlexAngle = def.Flex; rig.GrazePitch = def.GrazePitch;
            var prey = go.AddComponent<PrimalPrey>();
            prey.Species = species;
            prey.FurColor = def.Fur;

            float size = mesh.bounds.size.magnitude;
            var defs = BodyDefs(species.HeadMultiplier, def.LongTail, boneIndex.ContainsKey("Trunk1"));
            var made = new Dictionary<string, Rigidbody>();
            foreach (var d in defs)
            {
                Transform b = FindDeep(go.transform, d.Bone);
                if (b == null) continue;   // iki ayaklilarda on bacak yok vb.

                var set = new HashSet<int>(d.Covers.Where(boneIndex.ContainsKey).Select(n => boneIndex[n]));
                var pts = new List<Vector3>();
                for (int i = 0; i < verts.Length; i++)
                {
                    var w = weights[i];
                    if (w.weight0 >= 0.5f && set.Contains(w.boneIndex0))
                        pts.Add(b.InverseTransformPoint(smr.transform.TransformPoint(verts[i])));
                }
                if (pts.Count < 8) { Debug.LogWarning("[Primal] " + id + " az nokta: " + d.Bone); continue; }

                var ys = pts.Select(p => p.y).OrderBy(v => v).ToList();
                float y0 = ys[(int)(ys.Count * 0.03f)], y1 = ys[(int)(ys.Count * 0.97f)];
                var rs = pts.Select(p => new Vector2(p.x, p.z).magnitude).OrderBy(v => v).ToList();
                float radius = rs[(int)(rs.Count * 0.7f)];
                Vector2 cxz = Vector2.zero;
                foreach (var p in pts) cxz += new Vector2(p.x, p.z);
                cxz /= pts.Count;

                var col = b.gameObject.AddComponent<CapsuleCollider>();
                col.direction = 1;
                float h = Mathf.Max(y1 - y0, radius * 2f + 0.01f);
                col.height = h;
                col.radius = Mathf.Min(radius, h * 0.5f);
                col.center = new Vector3(cxz.x, (y0 + y1) * 0.5f, cxz.y);

                var rb = b.gameObject.AddComponent<Rigidbody>();
                rb.mass = Mathf.Max(1f, totalMass * d.Mass);
                rb.isKinematic = true;
                rb.linearDamping = 0.1f;
                rb.angularDamping = 0.9f;
                rb.maxDepenetrationVelocity = 4f;
                made[d.Bone] = rb;

                var z = b.gameObject.AddComponent<PrimalHitZone>();
                z.Owner = prey; z.Multiplier = d.Mult; z.IsHead = d.Head; z.Part = b;
                int facing;
                if (def.Armor.TryGetValue(d.Bone, out facing)) { z.Armored = true; z.ArmorFacing = facing; }
            }
            foreach (var d in defs)
            {
                if (d.Parent == null || !made.ContainsKey(d.Bone)) continue;
                string par = d.Parent; while (par != null && !made.ContainsKey(par)) { var pd = defs.FirstOrDefault(x => x.Bone == par); par = pd != null ? pd.Parent : null; }   // bugs: govdesi olmayan ebeveyni atla (Neck1 -> Spine)
                if (par == null) continue;
                var b = made[d.Bone].transform;
                var j = b.gameObject.AddComponent<CharacterJoint>();
                j.connectedBody = made[par];
                j.anchor = Vector3.zero;
                j.axis = b.InverseTransformDirection(go.transform.right);
                j.swingAxis = b.InverseTransformDirection(go.transform.forward);
                j.lowTwistLimit = new SoftJointLimit { limit = d.Low };
                j.highTwistLimit = new SoftJointLimit { limit = d.High };
                j.swing1Limit = new SoftJointLimit { limit = d.Swing1 };
                j.swing2Limit = new SoftJointLimit { limit = d.Swing2 };
                j.enableProjection = true;
                j.projectionDistance = 0.02f * size;
                j.projectionAngle = 8f;
                j.enablePreprocessing = false;
            }

            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = PrimalLayers.Prey;

            System.IO.Directory.CreateDirectory(PrefabDir);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, PrefabDir + id + ".prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        // ------------------------------------------------------------------ takas sunagi

        static void BuildAltar()
        {
            var spawn = GameObject.Find("PlayerSpawn");
            Vector3 sp = spawn != null ? spawn.transform.position : Vector3.zero;
            // oyuncunun baktigi yone: once genis adak alani, arkasinda tapinak kaidesi
            Vector3 p = sp + Quaternion.Euler(0, 15f, 0) * new Vector3(3f, 0, 20f);
            Quaternion rot = Quaternion.Euler(0, 195f, 0);
            Vector3 back = rot * Vector3.back;                   // kaide, adak alaninin 10 m arkasinda
            Vector3 dais = p + back * 10f;
            RaycastHit hit;
            float sum = 0f; int cnt = 0;
            foreach (var c in new[] { p, dais })
                for (int k = 0; k < 24; k++)
                    for (float rr = 0f; rr <= 6f; rr += 1.5f)
                    {
                        var q = c + Quaternion.Euler(0, k * 15f, 0) * Vector3.forward * rr;
                        if (Physics.Raycast(new Vector3(q.x, 500f, q.z), Vector3.down, out hit, 1000f, PrimalLayers.GroundMask)) { sum += hit.point.y; cnt++; }
                    }
            // zemini duzle: adak alani + kaide tam duz (ortalama yukseklik: kazi ve dolgu dengeli), cevresi yumusak gecis
            float baseY = cnt > 0 ? Mathf.Max(sum / cnt, 2.5f) : sp.y;
            ClearAround(p, 8.5f);
            ClearAround(dais, 8f);
            FlattenTerrain(new[] { p, dais }, new[] { 6.6f, 7.2f }, baseY, 14f);
            p.y = baseY;

            var go = new GameObject("Takas Sunagi");
            go.transform.position = p;
            go.transform.rotation = rot;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ActorDir + "TradeAltar.fbx");
            Transform ring = null;
            if (model != null)
            {
                var m = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
                m.transform.localPosition = Vector3.zero;
                m.transform.localRotation = Quaternion.identity;
                foreach (var r in m.GetComponentsInChildren<MeshRenderer>())
                {
                    if (r.name.Contains("Ring")) { ring = r.transform; continue; }
                    var mc = r.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
                }
            }
            var lg = new GameObject("Glow").AddComponent<Light>();
            lg.transform.SetParent(go.transform, false);
            lg.transform.localPosition = new Vector3(0, 3.2f, 0);
            lg.type = LightType.Point;
            lg.color = new Color(1f, 0.72f, 0.35f);
            lg.range = 14f;
            lg.intensity = 2.5f;
            lg.shadows = LightShadows.None;
            System.Action<Vector3, float, float> fire = (lp, range, inten) =>
            {
                var l = new GameObject("Ates Isigi").AddComponent<Light>();
                l.transform.SetParent(go.transform, false);
                l.transform.localPosition = lp;
                l.type = LightType.Point;
                l.color = new Color(1f, 0.6f, 0.28f);
                l.range = range;
                l.intensity = inten;
                l.shadows = LightShadows.None;
            };
            // iki ates canagi (kaide uzerinde) ve adak alaninin dort kose mesalesi
            foreach (float sx in new[] { -1f, 1f }) fire(new Vector3(sx * 2.7f, 2.2f, -9.1f), 8f, 1.8f);
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + 90f * k) * Mathf.Deg2Rad;
                fire(new Vector3(Mathf.Cos(a) * 6.1f, 2.9f, Mathf.Sin(a) * 6.1f), 7f, 1.3f);
            }
            var alt = go.AddComponent<PrimalSellAltar>();
            alt.Radius = 5.2f;
            alt.Ring = ring;
            alt.Glow = lg;
        }

        /// <summary>Arazi mesh'ini verilen dairelerde 'h' yuksekligine duzler (yumusak kenar), carpisma da guncellenir.</summary>
        static void FlattenTerrain(Vector3[] centers, float[] radii, float h, float falloff)
        {
            var arazi = GameObject.Find("Arazi");
            if (arazi == null) return;
            float reach = 0f;
            foreach (var r in radii) reach = Mathf.Max(reach, r);
            reach += falloff + 60f;
            // gecis bandindaki cimen ve bitkiler yeni zemine otursun (mevcut zemine gore: tekrar calistirmak guvenli)
            System.Func<Vector3, float> delta = w =>
            {
                float d = float.MaxValue;
                for (int c = 0; c < centers.Length; c++)
                    d = Mathf.Min(d, new Vector2(w.x - centers[c].x, w.z - centers[c].z).magnitude - radii[c]);
                if (d > falloff) return 0f;
                RaycastHit gh;
                if (!Physics.Raycast(new Vector3(w.x, 600f, w.z), Vector3.down, out gh, 1200f, PrimalLayers.GroundMask)) return 0f;
                float t = d <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, d / falloff);
                return (h - gh.point.y) * (1f - t);
            };
            foreach (var name in new[] { "Agaclar", "Bitki Ortusu", "Kayalar" })
            {
                var g = GameObject.Find(name);
                if (g == null) continue;
                foreach (Transform t in g.transform)
                {
                    float dy = delta(t.position);
                    if (dy != 0f) t.position += Vector3.up * dy;
                }
            }
            var grass = GameObject.Find("Cimenler");
            if (grass != null)
                foreach (var mf in grass.GetComponentsInChildren<MeshFilter>())
                {
                    var gm = mf.sharedMesh;
                    if (gm == null) continue;
                    var bb = mf.GetComponent<Renderer>().bounds;
                    bool hit = false;
                    for (int c = 0; c < centers.Length; c++)
                    {
                        var cp = bb.ClosestPoint(new Vector3(centers[c].x, bb.center.y, centers[c].z));
                        if (new Vector2(cp.x - centers[c].x, cp.z - centers[c].z).magnitude < radii[c] + falloff) hit = true;
                    }
                    if (!hit) continue;
                    var gt = mf.transform;
                    var gv = gm.vertices;
                    var cache = new Dictionary<Vector2Int, float>();
                    for (int i = 0; i < gv.Length; i++)
                    {
                        var w = gt.TransformPoint(gv[i]);
                        var key = new Vector2Int(Mathf.RoundToInt(w.x * 2f), Mathf.RoundToInt(w.z * 2f));
                        float dy;
                        if (!cache.TryGetValue(key, out dy)) { dy = delta(w); cache[key] = dy; }
                        if (dy == 0f) continue;
                        w.y += dy;
                        gv[i] = gt.InverseTransformPoint(w);
                    }
                    gm.vertices = gv;
                    gm.RecalculateBounds();
                    EditorUtility.SetDirty(gm);
                }
            foreach (var mf in arazi.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var tr = mf.transform;
                var b = mf.GetComponent<Renderer>().bounds;
                bool near = false;
                foreach (var c in centers)
                {
                    var cp = b.ClosestPoint(new Vector3(c.x, b.center.y, c.z));
                    if (new Vector2(cp.x - c.x, cp.z - c.z).magnitude < reach - 60f) near = true;
                }
                if (!near) continue;
                var v = mesh.vertices;
                bool changed = false;
                for (int i = 0; i < v.Length; i++)
                {
                    var w = tr.TransformPoint(v[i]);
                    float d = float.MaxValue;
                    for (int c = 0; c < centers.Length; c++)
                        d = Mathf.Min(d, new Vector2(w.x - centers[c].x, w.z - centers[c].z).magnitude - radii[c]);
                    if (d > falloff) continue;
                    float t = d <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, d / falloff);
                    w.y = Mathf.Lerp(h, w.y, t);
                    v[i] = tr.InverseTransformPoint(w);
                    changed = true;
                }
                if (!changed) continue;
                mesh.vertices = v;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                var mc = mf.GetComponent<MeshCollider>();
                if (mc != null) { mc.sharedMesh = null; mc.sharedMesh = mesh; }
            }
        }

        // Sunak cevresindeki cimen, agac, bitki ve kayalari temizler
        static void ClearAround(Vector3 c, float r)
        {
            var c2 = new Vector2(c.x, c.z);
            foreach (var name in new[] { "Agaclar", "Bitki Ortusu", "Kayalar" })
            {
                var g = GameObject.Find(name);
                if (g == null) continue;
                var kill = new List<GameObject>();
                foreach (Transform t in g.transform)
                    if (Vector2.Distance(new Vector2(t.position.x, t.position.z), c2) < r + 1.5f) kill.Add(t.gameObject);
                foreach (var k in kill) UnityEngine.Object.DestroyImmediate(k);
            }
            var grass = GameObject.Find("Cimenler");
            if (grass == null) return;
            foreach (var mf in grass.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var tr = mf.transform;
                var bb = mf.GetComponent<Renderer>().bounds;
                var cp = bb.ClosestPoint(new Vector3(c.x, bb.center.y, c.z));
                if (Vector2.Distance(new Vector2(cp.x, cp.z), c2) > r) continue;
                var v = mesh.vertices;
                var tris = mesh.triangles;
                var keep = new List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    var w = tr.TransformPoint(v[tris[i]]);
                    if (Vector2.Distance(new Vector2(w.x, w.z), c2) < r) continue;
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                if (keep.Count == tris.Length) continue;
                mesh.SetTriangles(keep, 0);
                EditorUtility.SetDirty(mesh);
            }
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            foreach (Transform c in t)
            {
                var r = FindDeep(c, n);
                if (r != null) return r;
            }
            return null;
        }

        // ------------------------------------------------------------------ ortak

        static void EnsureLayers()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            layers.GetArrayElementAtIndex(PrimalLayers.Ground).stringValue = "Ground";
            layers.GetArrayElementAtIndex(PrimalLayers.Prey).stringValue = "Prey";
            layers.GetArrayElementAtIndex(PrimalLayers.Player).stringValue = "Player";
            tm.ApplyModifiedProperties();
        }

        static Material EnsureMaterials(out Material line)
        {
            var fx = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "M_Fx.mat");
            fx.SetFloat("_WindStrength", 0f);
            if (fx.HasProperty("_UseVertexColor")) fx.SetFloat("_UseVertexColor", 1f);

            string lp = MatDir + "M_FxLine.mat";
            line = AssetDatabase.LoadAssetAtPath<Material>(lp);
            if (line == null)
            {
                line = new Material(Shader.Find("Primal/FX"));
                AssetDatabase.CreateAsset(line, lp);
            }
            line.SetColor("_Color", Color.white);
            EditorUtility.SetDirty(line);
            EditorUtility.SetDirty(fx);
            AssetDatabase.SaveAssets();
            return fx;
        }

        static void BuildPlayer(Material lineMat)
        {
            var cam = Camera.main;
            if (cam == null) { Debug.LogError("[Primal] Main Camera yok"); return; }

            var old = GameObject.Find("Player");
            if (old != null)
            {
                cam.transform.SetParent(null, true);
                Object.DestroyImmediate(old);
            }

            var spawn = GameObject.Find("PlayerSpawn");
            Vector3 sp = spawn != null ? spawn.transform.position : Vector3.zero;

            var player = new GameObject("Player");
            player.transform.position = sp + Vector3.up * 0.1f;
            player.transform.rotation = Quaternion.Euler(0, 15f, 0);
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0);
            cc.stepOffset = 0.45f; cc.slopeLimit = 50f; cc.skinWidth = 0.05f;

            var head = new GameObject("Head").transform;
            head.SetParent(player.transform, false);
            head.localPosition = new Vector3(0, 1.62f, 0);

            cam.transform.SetParent(head, false);
            cam.transform.localPosition = Vector3.zero;
            cam.transform.localRotation = Quaternion.identity;
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = 74f;

            var pp = player.AddComponent<PrimalPlayer>();
            pp.Head = head; pp.Cam = cam;
            var th = player.AddComponent<PrimalSpearThrower>();
            th.SpearModel = AssetDatabase.LoadAssetAtPath<GameObject>(ActorDir + "Spear.fbx");
            th.ArmModel = AssetDatabase.LoadAssetAtPath<GameObject>(ActorDir + "ArmR.fbx");
            th.LineMaterial = lineMat;
            var carry = player.AddComponent<PrimalCarry>();
            carry.BundleModel = AssetDatabase.LoadAssetAtPath<GameObject>(ActorDir + "MeatBundle.fbx");

            player.layer = PrimalLayers.Player;
            head.gameObject.layer = PrimalLayers.Player;
        }
    }
}
