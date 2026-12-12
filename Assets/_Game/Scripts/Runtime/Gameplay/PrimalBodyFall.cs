using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Olen buyuk hayvanin govdesi yere carptigi an bir kez PrimalFeel.HeavyImpact cagirir (agirlik hissi).
    /// Ragdoll kalcasini izler: asagi dogru hiz birden kesilince (yere degdi) ya da kalca yere iyice inince tetiklenir;
    /// hicbiri olmazsa kisa bir sure sonra yine de bir kez calar.
    /// </summary>
    public class PrimalBodyFall : MonoBehaviour
    {
        /// <summary>Bundan hafif govdeler icin agir darbe yok (kucukler yere "pat" diye duser).</summary>
        public const float MinMassKg = 150f;

        public float MassKg;
        Rigidbody body;
        float start, startClear, minVy;
        bool done;

        /// <summary>Olum aninda cagrilir (PrimalPrey). Hafif hayvanlarda bir sey yapmaz.</summary>
        public static void Watch(GameObject go, Rigidbody hips, float massKg)
        {
            if (go != null) FixLooseBodies(go);
            if (go == null || massKg < MinMassKg) return;
            var f = go.GetComponent<PrimalBodyFall>();
            if (f == null) f = go.AddComponent<PrimalBodyFall>();
            f.MassKg = massKg;
            f.body = hips;
            f.start = Time.time;
            f.done = false;
            f.minVy = 0f;
            f.startClear = hips != null ? Clearance(hips.worldCenterOfMass) : 1f;
        }

        /// <summary>
        /// "Sumuk gibi uzayan bas" duzeltmesi: kisa boyunlu turlerde (Entelodon, Yunlu Gergedan, Magara Ayisi, Mamut) ragdoll
        /// kurucusu Neck1'e govde koymuyor (az kose), Head ekleminin ebeveyni Neck1 oldugu icin Head HIC eklemsiz kaliyordu:
        /// olumde bas serbest bir govde olarak yuvarlanip boyun derisini metrelerce geriyordu. Kok (Hips) disindaki her
        /// eklemsiz govde en yakin ata govdesine, olum anindaki pozda, sinirli bir CharacterJoint ile baglanir. Tekrar cagrilabilir.
        /// </summary>
        public static int FixLooseBodies(GameObject go)
        {
            int fixedN = 0;
            if (go == null) return 0;
            var rbs = go.GetComponentsInChildren<Rigidbody>();
            if (rbs.Length < 2) return 0;
            Transform rootBone = null;
            foreach (var rb in rbs) if (rb.name == "Hips") { rootBone = rb.transform; break; }
            if (rootBone == null) rootBone = rbs[0].transform;
            float sc = Mathf.Max(0.1f, go.transform.lossyScale.y);
            foreach (var rb in rbs)
            {
                if (rb == null || rb.transform == rootBone) continue;
                if (rb.GetComponent<Joint>() != null) continue;
                // saplanmis mizrak vb. iskelet disi govdeler: yalniz kemik hiyerarsisindeki (kokun altindaki) govdeler
                if (!rb.transform.IsChildOf(rootBone)) continue;
                Rigidbody parent = null;
                for (var t = rb.transform.parent; t != null && parent == null; t = t.parent) parent = t.GetComponent<Rigidbody>();
                if (parent == null) continue;
                var j = rb.gameObject.AddComponent<CharacterJoint>();
                j.autoConfigureConnectedAnchor = true;
                j.connectedBody = parent;
                j.anchor = Vector3.zero;
                j.axis = rb.transform.InverseTransformDirection(go.transform.right);
                j.swingAxis = rb.transform.InverseTransformDirection(go.transform.forward);
                j.lowTwistLimit = new SoftJointLimit { limit = -25f };
                j.highTwistLimit = new SoftJointLimit { limit = 25f };
                j.swing1Limit = new SoftJointLimit { limit = 30f };
                j.swing2Limit = new SoftJointLimit { limit = 20f };
                j.enablePreprocessing = false;
                j.enableProjection = true;
                j.projectionDistance = 0.01f * sc;
                j.projectionAngle = 4f;
                float r = parent.mass / Mathf.Max(0.01f, rb.mass);
                j.massScale = 1f;
                j.connectedMassScale = r > 3f ? r / 3f : 1f;
                fixedN++;
            }
            return fixedN;
        }

        static float Clearance(Vector3 p)
        {
            float h; Vector3 n;
            return PrimalWorld.GroundHeight(p, out h, out n) ? Mathf.Max(0.05f, p.y - h) : 1f;
        }

        void FixedUpdate()
        {
            if (done) return;
            float t = Time.time - start;
            if (body == null) { Fire(transform.position); return; }
            float vy = body.linearVelocity.y;
            minVy = Mathf.Min(minVy, vy);
            // yere degdi: dusus hizi birden kesildi
            bool landed = t > 0.12f && minVy < -1.0f && vy > minVy * 0.3f;
            // ya da kalca ilk yuksekliginin yarisinin altina indi
            bool low = t > 0.2f && Clearance(body.worldCenterOfMass) < startClear * 0.5f;
            if (landed || low || t > 2.2f) Fire(body.worldCenterOfMass);
        }

        void Fire(Vector3 p)
        {
            done = true;
            PrimalFeel.HeavyImpact(p, MassKg);
            Destroy(this);
        }
    }
}
