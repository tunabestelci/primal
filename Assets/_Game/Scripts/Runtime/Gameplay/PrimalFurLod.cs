using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Kabuk kurk mesafe kademesi: yakinda govde + tum kabuklar (Near), orta mesafede kabuklarin yarisi (Mid), uzakta
    /// yalniz govde (Far). Govdenin SON alt-mesh olmasini PrimalModelPostprocessor saglar.
    /// Kabuklar govde alt-meshini tekrar cizer; uzakta fark gorunmez ama maliyet yuksektir.
    /// Kurklu turlerin meshi iki alt-meshtir (0 = kil kilidi/goz/dis, 1 = govde): fazla malzemeler son alt-meshi
    /// (govdeyi) cizdigi icin dizi [taban, taban, kabuk0, kabuk1...] olmalidir; eksikse burada tamamlanir.
    /// </summary>
    [DisallowMultipleComponent]
    public class PrimalFurLod : MonoBehaviour
    {
        public Material[] Near;
        public Material[] Mid;          // kabuklarin yarisi (bos ise Near kullanilir)
        public Material[] Far;
        public float NearDistance = 16f;
        public float Distance = 40f;

        Renderer smr;   // SkinnedMeshRenderer; kasaplikta les statik olunca MeshRenderer (Retarget)
        int tier = -1;
        float timer;

        void Awake()
        {
            smr = GetComponentInChildren<SkinnedMeshRenderer>();
            FitArrays();
            if (smr != null && Far != null && Far.Length > 0) smr.sharedMaterials = Far;
            // kil/kurk ikincil hareketi (prefab'da yoksa calisma aninda eklenir)
            if (GetComponent<PrimalFurMotion>() == null) gameObject.AddComponent<PrimalFurMotion>();
            timer = Random.value * 0.3f;
        }

        void FitArrays()
        {
            if (smr == null) return;
            var sk = smr as SkinnedMeshRenderer; var mf = sk == null ? smr.GetComponent<MeshFilter>() : null;
            var mesh = sk != null ? sk.sharedMesh : (mf != null ? mf.sharedMesh : null);
            if (mesh == null) return;
            int sub = mesh.subMeshCount;
            Near = Fit(Near, sub);
            Mid = Fit(Mid, sub);
            Far = Fit(Far, sub);
        }

        /// <summary>Bastaki taban (kabuk olmayan) malzeme sayisini alt-mesh sayisina tamamlar.</summary>
        public static Material[] Fit(Material[] arr, int subMeshCount)
        {
            if (arr == null || arr.Length == 0 || arr[0] == null) return arr;
            int baseCount = 0;
            while (baseCount < arr.Length && arr[baseCount] != null && arr[baseCount].shader != null
                   && arr[baseCount].shader.name != "Primal/CreatureFur") baseCount++;
            if (baseCount >= subMeshCount) return arr;
            var res = new Material[arr.Length + subMeshCount - baseCount];
            int k = 0;
            for (int i = 0; i < subMeshCount; i++) res[k++] = arr[Mathf.Min(i, baseCount - 1)];
            for (int i = baseCount; i < arr.Length; i++) res[k++] = arr[i];
            return res;
        }

        public void Retarget(Renderer r) { smr = r; tier = -1; timer = 0f; }

        public void ForceNear()
        {
            if (smr == null) smr = GetComponentInChildren<SkinnedMeshRenderer>();
            FitArrays();
            if (smr != null && Near != null && Near.Length > 0) { smr.sharedMaterials = Near; tier = 0; }
        }

        void Update()
        {
            timer -= Time.deltaTime;
            if (timer > 0f) return;
            timer = 0.25f + Random.value * 0.1f;
            var cam = Camera.main;
            if (cam == null || smr == null) return;
            float size = smr.bounds.extents.magnitude;
            float lim = Distance + size * 4f, limN = NearDistance + size * 2f;
            float d2 = (cam.transform.position - smr.bounds.center).sqrMagnitude;
            int t = d2 < limN * limN ? 0 : (d2 < lim * lim ? 1 : 2);
            if (t == tier) return;
            tier = t;
            var mid = Mid != null && Mid.Length > 0 ? Mid : Near;
            smr.sharedMaterials = t == 0 ? Near : (t == 1 ? mid : Far);
        }
    }
}
