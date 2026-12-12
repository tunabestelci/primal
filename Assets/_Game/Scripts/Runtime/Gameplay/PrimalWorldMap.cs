using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Hayvanlarin yasadigi bolgeler. Her turun kendi biyomu vardir (PreySpecies.HomeBiomes).</summary>
    public enum PrimalBiome : byte
    {
        Meadow = 0,   // acik cayir
        Jungle = 1,   // sik orman
        Conifer = 2,  // ignelilerin oldugu yuksek kisim
        Glade = 3,    // turkuaz cimenli anomali
        Badlands = 4, // altin cimen / kurak
        Grove = 5,    // koru
        Lagoon = 6,   // lagun kiyisi / batak
        Beach = 7,    // kumsal
        Tundra = 8,   // soguk, karli mamut bolgesi
        River = 9,    // nehir yatagi ve kiyisi
        Water = 10,   // deniz / derin su (yasanamaz)
    }

    /// <summary>
    /// Adanin calisma anindaki haritasi: biyom izgarasi, nehir, su icme noktalari ve hayvan patikalari.
    /// PrimalIslandBuilder ada kurulurken doldurur ve sahneye kaydeder ("Ada" kokundeki bilesen).
    /// Hayvan AI'si, iz sistemi ve spawn bu sinifin statik sorgularini kullanir; veri yoksa guvenli varsayilanlar doner.
    /// </summary>
    public class PrimalWorldMap : MonoBehaviour
    {
        [Serializable]
        public class GamePath
        {
            /// <summary>Patika noktalari (zemin yuksekliginde), genelde bir biyom merkezinden su icme noktasina.</summary>
            public Vector3[] Points;
            public PrimalBiome Biome;
            /// <summary>Patikanin bittigi su icme noktasinin WaterPoints icindeki indeksi (-1 = yok).</summary>
            public int WaterPoint = -1;
        }

        [Header("Biyom izgarasi (dunya XZ, merkez 0,0)")]
        public float Half = 2000f;
        public int Res = 256;
        /// <summary>Res*Res, satir = z, sutun = x. Deger = (byte)PrimalBiome.</summary>
        public byte[] Biomes;

        [Header("Nehir ve su")]
        /// <summary>Nehrin orta cizgisi (kaynaktan denize).</summary>
        public Vector3[] RiverLine;
        /// <summary>RiverLine'daki her nokta icin nehrin yari genisligi (m).</summary>
        public float[] RiverHalfWidth;
        /// <summary>Nehrin sig gecit noktalari (hayvanlarin karsiya gectigi yerler).</summary>
        public Vector3[] Fords;
        /// <summary>Hayvanlarin su ictigi kiyi noktalari (kiyida, zemin yuksekliginde, suyun hemen yaninda).</summary>
        public Vector3[] WaterPoints;
        /// <summary>Her su noktasi icin suya bakan yon (XZ).</summary>
        public Vector3[] WaterFacing;

        [Header("Patikalar")]
        public List<GamePath> Paths = new List<GamePath>();

        [Header("Biyom merkezleri (her biyom icin temsili noktalar)")]
        public Vector3[] BiomeAnchors;
        public byte[] BiomeAnchorKinds;

        static PrimalWorldMap inst;
        public static PrimalWorldMap I
        {
            get
            {
                if (inst == null) inst = FindAnyObjectByType<PrimalWorldMap>();
                return inst;
            }
        }

        public static bool Ready => I != null && I.Biomes != null && I.Biomes.Length == I.Res * I.Res;

        void OnEnable() { inst = this; }

        /// <summary>Bir dunya noktasindaki biyom. Veri yoksa Meadow.</summary>
        public static PrimalBiome BiomeAt(Vector3 p)
        {
            if (!Ready) return PrimalBiome.Meadow;
            var m = I;
            int x = Mathf.Clamp(Mathf.FloorToInt((p.x + m.Half) / (2f * m.Half) * m.Res), 0, m.Res - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt((p.z + m.Half) / (2f * m.Half) * m.Res), 0, m.Res - 1);
            return (PrimalBiome)m.Biomes[z * m.Res + x];
        }

        /// <summary>En yakin su icme noktasi. Yoksa false.</summary>
        public static bool NearestWater(Vector3 p, out Vector3 point, out Vector3 facing)
        {
            point = p; facing = Vector3.forward;
            var m = I;
            if (m == null || m.WaterPoints == null || m.WaterPoints.Length == 0) return false;
            float best = float.MaxValue; int bi = -1;
            for (int i = 0; i < m.WaterPoints.Length; i++)
            {
                float d = (m.WaterPoints[i] - p).sqrMagnitude;
                if (d < best) { best = d; bi = i; }
            }
            point = m.WaterPoints[bi];
            if (m.WaterFacing != null && bi < m.WaterFacing.Length) facing = m.WaterFacing[bi];
            return true;
        }

        /// <summary>Verilen biyomlardan birine ait rastgele bir nokta (biyom izgarasindan). Bulamazsa false.</summary>
        public static bool RandomPointIn(PrimalBiome[] biomes, System.Random rng, out Vector3 p, int tries = 400)
        {
            p = Vector3.zero;
            if (!Ready || biomes == null || biomes.Length == 0) return false;
            var m = I;
            for (int t = 0; t < tries; t++)
            {
                int x = rng.Next(m.Res), z = rng.Next(m.Res);
                var b = (PrimalBiome)m.Biomes[z * m.Res + x];
                if (Array.IndexOf(biomes, b) < 0) continue;
                float cell = 2f * m.Half / m.Res;
                p = new Vector3(-m.Half + (x + (float)rng.NextDouble()) * cell, 0f, -m.Half + (z + (float)rng.NextDouble()) * cell);
                return true;
            }
            return false;
        }

        /// <summary>Noktaya en yakin patika ve o patikadaki en yakin nokta indeksi. Yoksa null.</summary>
        public static GamePath NearestPath(Vector3 p, out int index, float maxDist = 400f)
        {
            index = -1;
            var m = I;
            if (m == null || m.Paths == null) return null;
            GamePath best = null; float bd = maxDist * maxDist;
            foreach (var gp in m.Paths)
            {
                if (gp?.Points == null) continue;
                for (int i = 0; i < gp.Points.Length; i++)
                {
                    float d = (gp.Points[i] - p).sqrMagnitude;
                    if (d < bd) { bd = d; best = gp; index = i; }
                }
            }
            return best;
        }
    }
}
