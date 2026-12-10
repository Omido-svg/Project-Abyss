using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Allocates a unique runtime Character Render ID in [1..254] per character instance.
    /// Shared across Body/Face/Hair/Weapon renderers so Screen Stylization (#09, #16)
    /// and Eyes Through Bangs (#12) strictly distinguish self vs other characters vs background (0).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class CharacterRenderIdentity : MonoBehaviour
    {
        private static readonly HashSet<int> ActiveIds = new HashSet<int>();
        private static int nextCandidateId = 1;

        [SerializeField, Tooltip("0 = Auto-assign unique ID in [1..254].")]
        private int manualIdOverride = 0;

        [SerializeField, HideInInspector]
        private int assignedId = 0;

        public int CharacterId => assignedId > 0 ? assignedId : (manualIdOverride > 0 ? Mathf.Clamp(manualIdOverride, 1, 254) : 1);

        private void OnEnable()
        {
            AcquireId();
        }

        private void OnDisable()
        {
            ReleaseId();
        }

        private void OnDestroy()
        {
            ReleaseId();
        }

        public void AcquireId()
        {
            if (assignedId > 0) return;

            if (manualIdOverride > 0)
            {
                assignedId = Mathf.Clamp(manualIdOverride, 1, 254);
                ActiveIds.Add(assignedId);
                return;
            }

            for (int tries = 0; tries < 254; tries++)
            {
                int id = nextCandidateId;
                nextCandidateId = (nextCandidateId % 254) + 1;
                if (!ActiveIds.Contains(id))
                {
                    assignedId = id;
                    ActiveIds.Add(id);
                    return;
                }
            }

            assignedId = 1;
        }

        private void ReleaseId()
        {
            if (assignedId > 0)
            {
                ActiveIds.Remove(assignedId);
                assignedId = 0;
            }
        }
    }
}
