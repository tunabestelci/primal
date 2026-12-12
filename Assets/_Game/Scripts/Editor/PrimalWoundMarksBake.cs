using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>Yara desenlerini (PrimalWoundMarks) doku dizisine pisirir. Tanimlar degisince yeniden calistir.</summary>
    public static class PrimalWoundMarksBake
    {
        const string Path = "Assets/_Game/Resources/PrimalWoundMarks.asset";

        [MenuItem("Primal/Yara desenlerini pisir")]
        public static void Bake()
        {
            const int N = 256; int n = (int)PrimalWoundMarks.Mark.Count;
            var a = new Texture2DArray(N, N, n, TextureFormat.RGBA32, true, true) { name = "PrimalWoundMarks", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color32[N * N];
            for (int i = 0; i < n; i++) { PrimalWoundMarks.Raster((PrimalWoundMarks.Mark)i, px, N); a.SetPixels32(px, i, 0); }
            a.Apply(true, true);
            var old = AssetDatabase.LoadAssetAtPath<Texture2DArray>(Path);
            if (old != null) { EditorUtility.CopySerialized(a, old); Object.DestroyImmediate(a); EditorUtility.SetDirty(old); AssetDatabase.SaveAssetIfDirty(old); }
            else { AssetDatabase.CreateAsset(a, Path); AssetDatabase.SaveAssetIfDirty(a); }
            // kan malzemesi: Shader.Find build'de bulunmayabilir, Resources malzemesi garanti eder
            const string M = "Assets/_Game/Resources/PrimalBlood.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(M) == null) AssetDatabase.CreateAsset(new Material(Shader.Find("Primal/Blood")), M);
        }

        /// <summary>Desenlerin duz gorunumu (kontrol): R kirmizi, B mor, A turuncu.</summary>
        public static void Preview(string file)
        {
            const int N = 160, C = 6; int n = (int)PrimalWoundMarks.Mark.Count, rows = (n + C - 1) / C;
            var o = new Texture2D(N * C, N * rows, TextureFormat.RGB24, false); var px = new Color32[N * N];
            for (int i = 0; i < n; i++)
            {
                PrimalWoundMarks.Raster((PrimalWoundMarks.Mark)i, px, N);
                for (int k = 0; k < px.Length; k++)
                {
                    float cut = Mathf.Clamp01((px[k].r / 255f - 0.5f) * 14f + 0.5f), b = px[k].b / 255f, s = px[k].a / 255f, g = px[k].g / 255f;
                    Color c = Color.Lerp(new Color(0.78f, 0.62f, 0.45f), new Color(0.45f, 0.25f, 0.4f), b * 0.8f); c = Color.Lerp(c, new Color(0.8f, 0.3f, 0.15f), s * 0.7f); c = Color.Lerp(c, new Color(0.5f * (1.3f - g), 0f, 0f), cut);
                    px[k] = c;
                }
                o.SetPixels32((i % C) * N, (rows - 1 - i / C) * N, N, N, px);
            }
            o.Apply(); File.WriteAllBytes(file, o.EncodeToPNG()); Object.DestroyImmediate(o);
        }
    }
}
