using System;
using UnityEngine;

namespace ProjectAbyss.Rendering
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class PA_BoneAttachments : MonoBehaviour
    {
        [Serializable]
        public struct Attachment
        {
            public Transform Target;
            public Transform Bone;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        [SerializeField] private Attachment[] attachments = Array.Empty<Attachment>();

        public void Configure(Attachment[] bindings)
        {
            attachments = bindings;
            Apply();
        }

        private void OnEnable() => Apply();

        private void LateUpdate() => Apply();

        private void Apply()
        {
            foreach (var attachment in attachments)
            {
                if (attachment.Target == null || attachment.Bone == null)
                    continue;

                attachment.Target.SetPositionAndRotation(
                    attachment.Bone.TransformPoint(attachment.Position),
                    attachment.Bone.rotation * attachment.Rotation);
            }
        }
    }
}

