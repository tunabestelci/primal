using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Mizrak giris yeri (round 15, damage). Eskiden yara, carpisma kapsulunun (deriyle ortusmeyen kaba kapsul, ustelik
    /// fizik bir kare geriden gelir) uzerindeki noktaya EN YAKIN KOSEYE konuyordu: sapin deriye girdigi yerden 5-40 cm uzakta,
    /// egik atista daha da uzakta. Simdi sapin dogrusu hayvanin O ANKI pozunda pisirilmis derisine (ucgenlere) atilir:
    /// ilk giris ucgeni ve icindeki tam nokta (agirlikli dinlenme konumu) yaranin merkezidir; mizrak da ayni noktaya saplanir.
    /// </summary>
    public partial class PrimalWounds
    {
        /// <summary>false: eski yol (en yakin kose). Karsilastirma testi icin.</summary>
        public static bool ExactSkin = true;

        int rayTri = -1, rayFrame = -1;
        Vector3 rayBary, rayWorld, rayNrmW;
        Transform rayBone;

        /// <summary>Son SkinRay'in deri normali (dunya) ve o noktada deriyi en cok tasiyan kemik.</summary>
        public Vector3 LastSkinNormal { get { return rayNrmW; } }
        public Transform LastSkinBone { get { return rayBone; } }

        /// <summary>Kurbanin derisine (guncel poz) origin + dir * [0, len] dogrusunun ilk giris noktasi. Yalniz deri (SkinnedMeshRenderer).</summary>
        public static bool SkinEntry(GameObject victim, Vector3 origin, Vector3 dir, float len, out Vector3 point, out Vector3 normal, out Transform bone)
        {
            point = origin; normal = -dir; bone = null;
            if (!ExactSkin || victim == null) return false;
            var w = Get(victim);
            if (w == null || !w.SkinRay(origin, dir, len, out point, out normal)) return false;
            bone = w.rayBone;
            return true;
        }

        /// <summary>Son SkinRay ucgeninin deri baglantisi: uc kosenin dinlenme konumu + kemik agirliklari, kemikler, bind pozlari.
        /// Mizrak bununla her kare derinin uzerinde (GPU ile ayni dogrusal deri) tutulur: tek kemige bagli sap, iki kemik arasinda
        /// esneyen deride kayiyordu.</summary>
        public bool SkinAttach(out Transform[] bones, out Matrix4x4[] bind, out BoneWeight[] bw, out Vector3[] rest, out Vector3 bary)
        {
            bones = null; bind = null; bw = null; rest = null; bary = rayBary;
            var smr = rend as SkinnedMeshRenderer;
            if (smr == null || rayTri < 0 || rayFrame != Time.frameCount) return false;
            var mi = Info(); if (mi.Bw == null || mi.Bind == null) return false;
            int a = mi.Tri[rayTri], b = mi.Tri[rayTri + 1], c = mi.Tri[rayTri + 2];
            bones = smr.bones; bind = mi.Bind;
            bw = new[] { mi.Bw[a], mi.Bw[b], mi.Bw[c] };
            rest = new[] { mapRest[a], mapRest[b], mapRest[c] };
            return bones != null && bind.Length == bones.Length;
        }

        bool HasRay(Vector3 p) { return ExactSkin && rayFrame == Time.frameCount && rayTri >= 0 && (p - rayWorld).sqrMagnitude < 1e-6f; }

        /// <summary>Isin - deri: one bakan (deriye giren) ilk ucgen. Sert parcalar (boynuz, dis, goz, kil kartlari) atlanir: deri arkalarindadir.</summary>
        public bool SkinRay(Vector3 origin, Vector3 dir, float len, out Vector3 point, out Vector3 normal)
        {
            point = origin; normal = -dir;
            if (dir.sqrMagnitude < 1e-8f) return false;
            dir.Normalize();
            SkinnedMeshRenderer smr;
            if (!PrepareMap(true, out smr) || smr == null) return false;
            var tr = Info().Tri; var V = mapLocal; var N = mapNrm;
            Vector3 lo, ld; float sc;
            ToLocal(smr, origin, dir, out lo, out ld, out sc);
            // pisirilmis mesh olcekli (useScale): uzunluk ayni birimde
            float best = len, bu = 0f, bv = 0f; int bt = -1;
            for (int k = 0; k + 2 < tr.Length; k += 3)
            {
                int a = tr[k], b = tr[k + 1], c = tr[k + 2];
                if (mapHard[a] || mapHard[b] || mapHard[c]) continue;
                Vector3 A = V[a], e1 = V[b] - A, e2 = V[c] - A, pv = Vector3.Cross(ld, e2);
                float det = Vector3.Dot(e1, pv);
                if (det > -1e-12f && det < 1e-12f) continue;
                float inv = 1f / det; Vector3 tv = lo - A;
                float u = Vector3.Dot(tv, pv) * inv; if (u < 0f || u > 1f) continue;
                Vector3 qv = Vector3.Cross(tv, e1);
                float v = Vector3.Dot(ld, qv) * inv; if (v < 0f || u + v > 1f) continue;
                float t = Vector3.Dot(e2, qv) * inv;
                if (t < 0f || t >= best) continue;
                if (Vector3.Dot(N[a] + N[b] + N[c], ld) >= 0f) continue;        // deriden cikis yuzu: giris degil
                best = t; bt = k; bu = u; bv = v;
            }
            if (bt < 0) return false;
            int ia = tr[bt], ib = tr[bt + 1], ic = tr[bt + 2];
            rayTri = bt; rayBary = new Vector3(1f - bu - bv, bu, bv); rayFrame = Time.frameCount;
            Vector3 lpt = V[ia] * rayBary.x + V[ib] * rayBary.y + V[ic] * rayBary.z;
            Vector3 ln = (N[ia] * rayBary.x + N[ib] * rayBary.y + N[ic] * rayBary.z).normalized;
            point = smr.transform.position + smr.transform.rotation * lpt;
            normal = (smr.transform.rotation * ln).normalized;
            rayWorld = point; rayNrmW = normal;
            // giris noktasini tasiyan kemik (en buyuk agirlik): mizrak buna baglanir, deriyle birlikte oynar
            int iv = rayBary.x >= rayBary.y && rayBary.x >= rayBary.z ? ia : (rayBary.y >= rayBary.z ? ib : ic);
            var mi = Info(); var bones = smr.bones;
            rayBone = mi.Bw != null && iv < mi.Bw.Length && mi.Bw[iv].boneIndex0 < bones.Length ? bones[mi.Bw[iv].boneIndex0] : null;
            return true;
        }
    }
}
