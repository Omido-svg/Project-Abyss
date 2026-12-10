using UnityEngine;

namespace ProjectAbyss.Rendering
{
    [CreateAssetMenu(fileName = "PA_CharacterRenderProfile", menuName = "ProjectAbyss/Rendering/Character Render Profile")]
    public sealed class CharacterRenderProfile : ScriptableObject
    {
        [Header("Identity")]
        public string CharacterName = "Character";
        public string HeadBoneNameHint = "Head";

        [Header("Head Bone Local Axis Calibration (#10, #11, #15)")]
        [Tooltip("Local axis of the Head bone that points out of the face (front).")]
        public Vector3 HeadLocalForward = Vector3.forward;
        [Tooltip("Local axis of the Head bone that points to the character's right.")]
        public Vector3 HeadLocalRight = Vector3.right;
        [Tooltip("Local axis of the Head bone that points to the top of the head.")]
        public Vector3 HeadLocalUp = Vector3.up;
        [Tooltip("Flip to -1 if Left/Right bangs shadow azimuth is mirrored for this rig.")]
        public float BangsAzimuthSign = 1.0f;

        [Header("Face Settings (#10, #11, #12)")]
        [Range(0f, 1f)] public float FaceBendStrength = 0.88f;
        [Range(0f, 1f)] public float BangsShadowStrength = 0.72f;
        public Color BangsShadowTint = new Color(0.76f, 0.60f, 0.62f, 1f);
        [Range(0f, 1f)] public float EyeOverlayOpacity = 0.60f;
        public float EyeMinDepthGap = 0.002f;
        public float EyeMaxDepthGap = 0.25f;

        [Header("Hair Settings (#15)")]
        public int HairSpecMode = 1; // 0=Off, 1=Anisotropic(A), 2=UV2 AngelRing(B)
        [Range(0f, 2f)] public float HairSpecStrength = 0.55f;

        [Header("Outline Settings (#05~#08)")]
        [Range(0f, 0.015f)] public float OutlineBaseWidth = 0.0020f;
        [Range(0.05f, 0.8f)] public float OutlineDarkness = 0.35f;

        [Header("Shared Profiles")]
        public ToonLightingProfile LightingProfile;
        public RegionMaterialProfile RegionProfile;
    }
}
