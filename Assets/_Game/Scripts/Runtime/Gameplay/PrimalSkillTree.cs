using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Tum yeteneklerin listesi. Resources/PrimalSkillTree olarak yuklenir; yoksa PrimalSkills varsayilanlari kurar.</summary>
    [CreateAssetMenu(menuName = "Primal/Yetenek Agaci", fileName = "PrimalSkillTree")]
    public class PrimalSkillTree : ScriptableObject
    {
        public List<SkillDefinition> Skills = new List<SkillDefinition>();
    }
}
