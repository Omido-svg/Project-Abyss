using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    [Serializable]
    public sealed class NamedPresentationSocket
    {
        public PresentationSocketType SocketType = PresentationSocketType.Custom;
        public string CustomName = "";
        public Transform Anchor;
        public Vector3 LocalOffset;
    }

    /// <summary>
    /// 캐릭터별 타격·VFX·무기·카메라 연출용 Socket 레지스트리.
    /// 명시적으로 바인딩되지 않은 Socket은 본 이름 휴리스틱 및 기존 BodyPartAnchor/CharacterView로 안전하게 폴백합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterPresentationSockets : MonoBehaviour
    {
        [Header("Core Sockets")]
        [SerializeField] private Transform headSocket;
        [SerializeField] private Transform chestSocket;
        [SerializeField] private Transform pelvisSocket;
        [SerializeField] private Transform leftArmSocket;
        [SerializeField] private Transform rightArmSocket;
        [SerializeField] private Transform leftLegSocket;
        [SerializeField] private Transform rightLegSocket;

        [Header("Weapon & Combat Sockets")]
        [SerializeField] private Transform weaponTipSocket;
        [SerializeField] private Transform weaponTrailStartSocket;
        [SerializeField] private Transform weaponTrailEndSocket;
        [SerializeField] private Transform muzzleSocket;
        [SerializeField] private Transform groundSocket;
        [SerializeField] private Transform cameraFocusSocket;

        [Header("Custom Sockets")]
        [SerializeField] private List<NamedPresentationSocket> customSockets = new();

        private readonly Dictionary<PresentationSocketType, Transform> cache = new();
        private readonly Dictionary<string, Transform> customCache = new(StringComparer.OrdinalIgnoreCase);
        private bool cacheBuilt;
        private CharacterView cachedView;

        public void InvalidateCache()
        {
            cacheBuilt = false;
            cache.Clear();
            customCache.Clear();
        }

        private void Awake()
        {
            EnsureCache();
        }

        private void OnValidate()
        {
            InvalidateCache();
        }

        public bool TryGetSocket(
            PresentationSocketType socketType,
            string customName,
            out Transform anchor,
            out Vector3 defaultOffset)
        {
            EnsureCache();
            defaultOffset = Vector3.zero;

            if (socketType == PresentationSocketType.Custom && !string.IsNullOrWhiteSpace(customName))
            {
                if (customCache.TryGetValue(customName, out anchor) && anchor != null)
                    return true;
            }

            if (cache.TryGetValue(socketType, out anchor) && anchor != null)
                return true;

            // Safe fallback to CharacterView BodyPartAnchor or Root with height heuristic
            if (cachedView == null)
                cachedView = GetComponentInChildren<CharacterView>(true) ?? GetComponentInParent<CharacterView>();

            if (cachedView != null)
            {
                PartType? partType = MapSocketToPartType(socketType);
                if (partType.HasValue)
                {
                    Transform partAnchor = cachedView.GetBodyPartAnchor(partType.Value);
                    if (partAnchor != null)
                    {
                        anchor = partAnchor;
                        return true;
                    }
                }
            }

            anchor = transform;
            defaultOffset = EstimateFallbackLocalOffset(socketType);
            return false;
        }

        public Vector3 ResolveWorldPosition(
            PresentationSocketType socketType,
            string customName = null,
            Vector3 extraLocalOffset = default)
        {
            TryGetSocket(socketType, customName, out Transform anchor, out Vector3 fallbackOffset);
            Transform t = anchor != null ? anchor : transform;
            return t.TransformPoint(fallbackOffset + extraLocalOffset);
        }

        public Transform ResolveSocketForBodyPart(BodyPart part, out Vector3 fallbackOffset)
        {
            PresentationSocketType socketType = part != null
                ? MapPartTypeToSocket(part.Type)
                : PresentationSocketType.Chest;

            TryGetSocket(socketType, null, out Transform anchor, out fallbackOffset);
            return anchor != null ? anchor : transform;
        }

        public void AutoDiscoverFromHierarchy()
        {
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null) continue;
                string n = t.name.ToLowerInvariant();

                if (headSocket == null && (n.EndsWith("head") || n.Contains("mixamorig:head"))) headSocket = t;
                else if (chestSocket == null && (n.Contains("spine2") || n.Contains("chest"))) chestSocket = t;
                else if (pelvisSocket == null && (n.EndsWith("hips") || n.Contains("pelvis"))) pelvisSocket = t;
                else if (leftArmSocket == null && (n.Contains("lefthand") || n.Contains("leftforearm"))) leftArmSocket = t;
                else if (rightArmSocket == null && (n.Contains("righthand") || n.Contains("rightforearm"))) rightArmSocket = t;
                else if (leftLegSocket == null && (n.Contains("leftleg") || n.Contains("leftfoot"))) leftLegSocket = t;
                else if (rightLegSocket == null && (n.Contains("rightleg") || n.Contains("rightfoot"))) rightLegSocket = t;
                else if (weaponTipSocket == null && (n.Contains("weapontip") || n.Contains("sword_tip") || n.Contains("axe_tip"))) weaponTipSocket = t;
                else if (muzzleSocket == null && n.Contains("muzzle")) muzzleSocket = t;
            }

            if (weaponTipSocket == null) weaponTipSocket = rightArmSocket;
            if (weaponTrailStartSocket == null) weaponTrailStartSocket = rightArmSocket;
            if (weaponTrailEndSocket == null) weaponTrailEndSocket = weaponTipSocket ?? rightArmSocket;
            if (cameraFocusSocket == null) cameraFocusSocket = chestSocket ?? headSocket ?? transform;
            if (groundSocket == null) groundSocket = transform;

            InvalidateCache();
        }

        private void EnsureCache()
        {
            if (cacheBuilt) return;
            cacheBuilt = true;
            cache.Clear();
            customCache.Clear();

            if (headSocket == null && chestSocket == null && pelvisSocket == null)
                AutoDiscoverBonesSilent();

            cache[PresentationSocketType.Root] = transform;
            if (headSocket != null) cache[PresentationSocketType.Head] = headSocket;
            if (chestSocket != null) cache[PresentationSocketType.Chest] = chestSocket;
            if (pelvisSocket != null) cache[PresentationSocketType.Pelvis] = pelvisSocket;
            if (leftArmSocket != null) cache[PresentationSocketType.LeftArm] = leftArmSocket;
            if (rightArmSocket != null) cache[PresentationSocketType.RightArm] = rightArmSocket;
            if (leftLegSocket != null) cache[PresentationSocketType.LeftLeg] = leftLegSocket;
            if (rightLegSocket != null) cache[PresentationSocketType.RightLeg] = rightLegSocket;
            if (weaponTipSocket != null) cache[PresentationSocketType.WeaponTip] = weaponTipSocket;
            if (weaponTrailStartSocket != null) cache[PresentationSocketType.WeaponTrailStart] = weaponTrailStartSocket;
            if (weaponTrailEndSocket != null) cache[PresentationSocketType.WeaponTrailEnd] = weaponTrailEndSocket;
            if (muzzleSocket != null) cache[PresentationSocketType.Muzzle] = muzzleSocket;
            cache[PresentationSocketType.Ground] = groundSocket != null ? groundSocket : transform;
            if (cameraFocusSocket != null) cache[PresentationSocketType.CameraFocus] = cameraFocusSocket;

            if (customSockets != null)
            {
                for (int i = 0; i < customSockets.Count; i++)
                {
                    var s = customSockets[i];
                    if (s == null || s.Anchor == null) continue;
                    if (s.SocketType != PresentationSocketType.Custom && !cache.ContainsKey(s.SocketType))
                        cache[s.SocketType] = s.Anchor;
                    if (!string.IsNullOrWhiteSpace(s.CustomName))
                        customCache[s.CustomName] = s.Anchor;
                }
            }
        }

        private void AutoDiscoverBonesSilent()
        {
            Transform[] all = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == null) continue;
                string n = t.name.ToLowerInvariant();
                if (headSocket == null && (n.EndsWith("head") || n.Contains("mixamorig:head"))) headSocket = t;
                else if (chestSocket == null && (n.Contains("spine2") || n.Contains("chest"))) chestSocket = t;
                else if (pelvisSocket == null && (n.EndsWith("hips") || n.Contains("pelvis"))) pelvisSocket = t;
                else if (leftArmSocket == null && (n.Contains("lefthand") || n.Contains("leftforearm"))) leftArmSocket = t;
                else if (rightArmSocket == null && (n.Contains("righthand") || n.Contains("rightforearm"))) rightArmSocket = t;
                else if (leftLegSocket == null && (n.Contains("leftleg") || n.Contains("leftfoot"))) leftLegSocket = t;
                else if (rightLegSocket == null && (n.Contains("rightleg") || n.Contains("rightfoot"))) rightLegSocket = t;
            }
        }

        public static PresentationSocketType MapPartTypeToSocket(PartType partType)
        {
            return partType switch
            {
                PartType.HEAD => PresentationSocketType.Head,
                PartType.LEFT_HAND => PresentationSocketType.LeftArm,
                PartType.RIGHT_HAND => PresentationSocketType.RightArm,
                PartType.LEGS => PresentationSocketType.LeftLeg,
                _ => PresentationSocketType.Chest
            };
        }

        private static PartType? MapSocketToPartType(PresentationSocketType socketType)
        {
            return socketType switch
            {
                PresentationSocketType.Head => PartType.HEAD,
                PresentationSocketType.LeftArm => PartType.LEFT_HAND,
                PresentationSocketType.RightArm => PartType.RIGHT_HAND,
                PresentationSocketType.LeftLeg => PartType.LEGS,
                PresentationSocketType.RightLeg => PartType.LEGS,
                _ => null
            };
        }

        private static Vector3 EstimateFallbackLocalOffset(PresentationSocketType socketType)
        {
            return socketType switch
            {
                PresentationSocketType.Head => new Vector3(0f, 1.55f, 0f),
                PresentationSocketType.Chest => new Vector3(0f, 1.15f, 0f),
                PresentationSocketType.Pelvis => new Vector3(0f, 0.90f, 0f),
                PresentationSocketType.LeftArm => new Vector3(-0.35f, 1.15f, 0.25f),
                PresentationSocketType.RightArm => new Vector3(0.35f, 1.15f, 0.25f),
                PresentationSocketType.WeaponTip => new Vector3(0.35f, 1.15f, 0.85f),
                PresentationSocketType.Muzzle => new Vector3(0.30f, 1.25f, 0.70f),
                PresentationSocketType.LeftLeg => new Vector3(-0.18f, 0.45f, 0f),
                PresentationSocketType.RightLeg => new Vector3(0.18f, 0.45f, 0f),
                PresentationSocketType.CameraFocus => new Vector3(0f, 1.20f, 0f),
                _ => Vector3.zero
            };
        }
    }
}
