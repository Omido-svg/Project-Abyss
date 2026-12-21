using UnityEngine;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Computes accurate world-space HeadForward/Right/Up vectors from the actual Head bone
    /// after animation evaluation, applying per-character local axis calibration (#10, #11, #15).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class CharacterHeadDirectionProvider : MonoBehaviour
    {
        [SerializeField] private Transform headBone;
        [SerializeField] private string headBoneNameHint = "Head";
        [SerializeField] private Vector3 localForward = Vector3.forward;
        [SerializeField] private Vector3 localRight   = Vector3.right;
        [SerializeField] private Vector3 localUp      = Vector3.up;
        [SerializeField] private bool drawDebugAxes   = false;

        public Transform HeadBone => headBone;
        public Vector3 HeadForwardWS { get; private set; } = Vector3.forward;
        public Vector3 HeadRightWS   { get; private set; } = Vector3.right;
        public Vector3 HeadUpWS      { get; private set; } = Vector3.up;

        public void ConfigureFromProfile(CharacterRenderProfile profile)
        {
            if (profile == null) return;
            headBoneNameHint = profile.HeadBoneNameHint;
            localForward = profile.HeadLocalForward.sqrMagnitude > 1e-4f ? profile.HeadLocalForward.normalized : Vector3.forward;
            localRight   = profile.HeadLocalRight.sqrMagnitude   > 1e-4f ? profile.HeadLocalRight.normalized   : Vector3.right;
            localUp      = profile.HeadLocalUp.sqrMagnitude      > 1e-4f ? profile.HeadLocalUp.normalized      : Vector3.up;
            ResolveHeadBone();
        }

        public void SetAxisCalibration(Vector3 fwd, Vector3 right, Vector3 up)
        {
            localForward = fwd.sqrMagnitude   > 1e-4f ? fwd.normalized   : Vector3.forward;
            localRight   = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
            localUp      = up.sqrMagnitude    > 1e-4f ? up.normalized    : Vector3.up;
        }

        public void ResolveHeadBone()
        {
            if (headBone != null) return;

            var animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                headBone = animator.GetBoneTransform(HumanBodyBones.Head);
                if (headBone != null) return;
            }

            var all = GetComponentsInChildren<Transform>(true);
            foreach (var t in all)
            {
                if (t.name.Equals("mixamorig:Head", System.StringComparison.OrdinalIgnoreCase) ||
                    t.name.Equals("Head", System.StringComparison.OrdinalIgnoreCase))
                {
                    headBone = t;
                    return;
                }
            }
            foreach (var t in all)
            {
                if (!string.IsNullOrEmpty(headBoneNameHint) &&
                    t.name.IndexOf(headBoneNameHint, System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                    t.name.IndexOf("End", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    t.name.IndexOf("Top", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    t.name.IndexOf("COL", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    headBone = t;
                    return;
                }
            }
        }

        public void RefreshDirections()
        {
            if (headBone == null) ResolveHeadBone();

            Transform basis = headBone != null ? headBone : transform;
            Vector3 fwd = basis.TransformDirection(localForward);
            Vector3 up  = basis.TransformDirection(localUp);
            Vector3 rgt = basis.TransformDirection(localRight);

            HeadForwardWS = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : transform.forward;
            HeadUpWS      = up.sqrMagnitude  > 1e-6f ? up.normalized  : transform.up;
            HeadRightWS   = rgt.sqrMagnitude > 1e-6f ? rgt.normalized : transform.right;
        }

        private void OnEnable()
        {
            ResolveHeadBone();
            RefreshDirections();
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawDebugAxes) return;
            RefreshDirections();
            Vector3 p = headBone != null ? headBone.position : transform.position + Vector3.up * 1.4f;
            Gizmos.color = Color.blue;  Gizmos.DrawRay(p, HeadForwardWS * 0.35f);
            Gizmos.color = Color.red;   Gizmos.DrawRay(p, HeadRightWS   * 0.35f);
            Gizmos.color = Color.green; Gizmos.DrawRay(p, HeadUpWS      * 0.35f);
        }
    }
}
