using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Tek bir yetenek (gelecekteki yetenek agaci arayuzu icin veri). Kimlik (Id) kodda PrimalSkills sabitleriyle eslesir.
    /// Implemented = false: oyunda henuz karsiligi olmayan yer tutucu (agacta gosterilir, bir seyi kilitlemez).
    /// </summary>
    [CreateAssetMenu(menuName = "Primal/Yetenek", fileName = "Skill_")]
    public class SkillDefinition : ScriptableObject
    {
        public string Id = "yeni_yetenek";
        public string DisplayName = "Yeni Yetenek";
        [TextArea] public string Description;
        [Tooltip("Kabuk cinsinden bedel")]
        public int Cost = 100;
        [Tooltip("Once acilmasi gereken yeteneklerin Id'leri")]
        public string[] Prerequisites = new string[0];
        [Tooltip("Agac dali (ornegin 'İz Sürme', 'Doğa Bilgisi')")]
        public string Branch = "İz Sürme";
        [Tooltip("Dal icindeki sira / derinlik (0 = kok)")]
        public int Tier = 0;
        public Sprite Icon;
        [Tooltip("Oyunda karsiligi var mi (false = yer tutucu)")]
        public bool Implemented = true;

        public static SkillDefinition Make(string id, string name, string desc, int cost, string branch, int tier, bool implemented, params string[] prereq)
        {
            var d = CreateInstance<SkillDefinition>();
            d.name = "Skill_" + id;
            d.Id = id; d.DisplayName = name; d.Description = desc; d.Cost = cost;
            d.Branch = branch; d.Tier = tier; d.Implemented = implemented;
            d.Prerequisites = prereq ?? new string[0];
            return d;
        }
    }
}
