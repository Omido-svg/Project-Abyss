using UnityEngine;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// TA #04 — Environment Shadow Reception Probe.
    /// Zero-GC 4-height raycast probe (foot/knee/chest/head) toward directional light against
    /// environment colliders only, excluding character self-colliders and triggers.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class EnvironmentShadowProbe : MonoBehaviour
    {
        [SerializeField] private Light directionalLight;
        [SerializeField] private LayerMask environmentMask = 1; // Default layer
        [SerializeField, Min(1f)] private float maxRayDistance = 40f;
        [SerializeField, Min(0.016f)] private float updateInterval = 0.05f;
        [SerializeField, Range(0f, 30f)] private float smoothingSpeed = 12f;
        [SerializeField] private Vector4 heightRatios = new Vector4(0.08f, 0.35f, 0.65f, 0.92f);
        [SerializeField] private float defaultHeightMeters = 1.65f;
        [SerializeField] private bool drawDebugRays = false;

        private readonly RaycastHit[] hitBuffer = new RaycastHit[8];
        private Collider[] selfColliders;
        private Renderer[] characterRenderers;
        private float nextSampleTime;

        public Vector4 ShadowStates    { get; private set; } = Vector4.zero;
        public Vector4 SampleHeightsWS { get; private set; } = new Vector4(0.1f, 0.6f, 1.1f, 1.55f);
        private Vector4 targetStates = Vector4.zero;

        public void SetDirectionalLight(Light lightRef) => directionalLight = lightRef;
        public void SetEnvironmentMask(LayerMask mask)  => environmentMask = mask;

        public void RefreshHierarchyCache()
        {
            selfColliders = GetComponentsInChildren<Collider>(true);
            characterRenderers = GetComponentsInChildren<Renderer>(true);
        }

        private void OnEnable()
        {
            RefreshHierarchyCache();
            nextSampleTime = 0f;
            SampleNow(immediate: true);
        }

        public void TickProbe(float deltaTime)
        {
            if (directionalLight == null)
            {
                directionalLight = FindPrimaryDirectionalLight();
            }

            float now = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
            if (now >= nextSampleTime || !Application.isPlaying)
            {
                nextSampleTime = now + updateInterval;
                SampleNow(immediate: !Application.isPlaying || smoothingSpeed <= 0f);
            }

            if (Application.isPlaying && smoothingSpeed > 0f)
            {
                float t = 1f - Mathf.Exp(-smoothingSpeed * Mathf.Max(0.0001f, deltaTime));
                ShadowStates = Vector4.Lerp(ShadowStates, targetStates, t);
            }
        }

        public void SampleNow(bool immediate)
        {
            Bounds b = ComputeCharacterBounds();
            float minY = b.min.y;
            float sizeY = Mathf.Max(0.3f, b.size.y);

            Vector4 heights = new Vector4(
                minY + sizeY * heightRatios.x,
                minY + sizeY * heightRatios.y,
                minY + sizeY * heightRatios.z,
                minY + sizeY * heightRatios.w);
            SampleHeightsWS = heights;

            if (directionalLight == null || !directionalLight.isActiveAndEnabled)
            {
                targetStates = Vector4.zero;
                if (immediate) ShadowStates = Vector4.zero;
                return;
            }

            Vector3 toSun = -directionalLight.transform.forward;
            Vector4 blocked = Vector4.zero;

            for (int i = 0; i < 4; i++)
            {
                Vector3 origin = new Vector3(b.center.x, heights[i], b.center.z);
                int count = Physics.RaycastNonAlloc(origin, toSun, hitBuffer, maxRayDistance, environmentMask, QueryTriggerInteraction.Ignore);
                bool occluded = false;
                for (int h = 0; h < count; h++)
                {
                    if (!IsSelfCollider(hitBuffer[h].collider))
                    {
                        occluded = true;
                        break;
                    }
                }
                blocked[i] = occluded ? 1f : 0f;
            }

            targetStates = blocked;
            if (immediate) ShadowStates = blocked;
        }

        private bool IsSelfCollider(Collider col)
        {
            if (col == null || selfColliders == null) return false;
            for (int i = 0; i < selfColliders.Length; i++)
            {
                if (selfColliders[i] == col) return true;
            }
            return false;
        }

        private Bounds ComputeCharacterBounds()
        {
            if (characterRenderers == null || characterRenderers.Length == 0)
                RefreshHierarchyCache();

            bool hasBounds = false;
            Bounds total = new Bounds(transform.position + Vector3.up * (defaultHeightMeters * 0.5f), new Vector3(0.5f, defaultHeightMeters, 0.5f));
            if (characterRenderers != null)
            {
                for (int i = 0; i < characterRenderers.Length; i++)
                {
                    var r = characterRenderers[i];
                    if (r == null || !r.enabled) continue;
                    if (!hasBounds)
                    {
                        total = r.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        total.Encapsulate(r.bounds);
                    }
                }
            }
            return total;
        }

        private static Light FindPrimaryDirectionalLight()
        {
            if (RenderSettings.sun != null) return RenderSettings.sun;
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional && lights[i].isActiveAndEnabled)
                    return lights[i];
            }
            return null;
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawDebugRays || directionalLight == null) return;
            Bounds b = ComputeCharacterBounds();
            Vector3 toSun = -directionalLight.transform.forward;
            for (int i = 0; i < 4; i++)
            {
                Vector3 origin = new Vector3(b.center.x, SampleHeightsWS[i], b.center.z);
                Gizmos.color = ShadowStates[i] > 0.5f ? Color.red : Color.green;
                Gizmos.DrawSphere(origin, 0.03f);
                Gizmos.DrawRay(origin, toSun * 2.5f);
            }
        }
    }
}
