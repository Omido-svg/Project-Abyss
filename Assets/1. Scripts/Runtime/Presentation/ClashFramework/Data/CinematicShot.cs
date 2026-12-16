using System;
using UnityEngine;

namespace ProjectAbyss.Presentation.Clash
{
    public enum ShotSpace { BattleAxis, Character, Bone, World, Start }
    public enum ShotAnchor { Midpoint, Attacker, Defender, Group }
    public enum ShotMovement { Static, Tracking, Orbit, Dolly, Spline, Keyframed }
    public enum ShotClock { Animation, Camera, Unscaled }

    [Serializable]
    public sealed class CinematicShot
    {
        public ShotMovement Movement;
        public ShotSpace Space;
        public ShotAnchor Anchor;
        public PresentationSocketType Socket = PresentationSocketType.Chest;
        public string CustomSocket;
        public bool AutoAim = true, KeepSide = true;
        public Vector3 Offset = new(0, .3f, -3.8f), Euler, AimOffset;
        public Vector3 ControlA = new(-2, 1, -3), ControlB = new(1, .2f, -3), Destination = new(2, .5f, -3);
        public float OrbitDegrees, Travel, Fov = 38, Roll, Noise, Frequency = 14, Damping;
        public ShotClock Clock;
        public float Seconds = .7f;
        public AnimationCurve Progress = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public AnimationCurve X = new(), Y = new(), Z = new(), Pitch = new(), Yaw = new(), Bank = new();
        public AnimationCurve Lens = new(), Radius = new(), Arc = new(), Shake = new(), Rate = new();
        public AnimationCurve AimX = new(), AimY = new(), AimZ = new();
        public bool AvoidObstacles;
        public LayerMask Obstacles;
        public UnityEngine.Rendering.VolumeProfile Volume;
        public AnimationCurve Weight = AnimationCurve.Linear(0,1,1,1);
        public AnimationCurve Focus = new();
        public AnimationCurve ShiftX = new(), ShiftY = new(), Smooth = new();
        public bool Physical;
        public bool LockPosition, LockRotation;
        public float Prediction, DeadRadius;
        public Vector2 ScreenBias;
        public HumanBodyBones HumanBone = HumanBodyBones.LastBone;
        public bool IndependentAim;
        public ShotAnchor AimAnchor;
        public PresentationSocketType AimSocket = PresentationSocketType.Head;
        public string AimCustom;
        public Vector3 AimCenter(PresentationParticipantHandle a, PresentationParticipantHandle b,Vector3 fallback)
        {
            if (!IndependentAim) return fallback;
            if (AimAnchor == ShotAnchor.Group || AimAnchor == ShotAnchor.Midpoint) return Mid(a,b);
            return Point(AimAnchor==ShotAnchor.Attacker?a:b,AimSocket,AimCustom);
        }
        static Vector3 Point(PresentationParticipantHandle actor,PresentationSocketType socket,string custom)
        {
            if(actor?.Sockets) return actor.Sockets.ResolveWorldPosition(socket,custom);
            if(!actor?.EffectiveTransform)return Vector3.zero;
            return actor.EffectiveTransform.position+Vector3.up*(socket==PresentationSocketType.Head?1.6f:1.05f);
        }
        static Vector3 Mid(PresentationParticipantHandle a,PresentationParticipantHandle b)
        {
            var p=Point(a,PresentationSocketType.Chest,null);
            return b?.EffectiveTransform ? (p+Point(b,PresentationSocketType.Chest,null))*.5f : p;
        }
        public float Clearance = .12f;

        public static float Sample(AnimationCurve c, float t, float fallback = 0)
            => c != null && c.length > 0 ? c.Evaluate(t) : fallback;

        public void Basis(PresentationParticipantHandle a, PresentationParticipantHandle b,
            out Vector3 center, out Quaternion axes)
        {
            Transform left = a?.EffectiveTransform, right = b?.EffectiveTransform;
            Vector3 origin = left ? left.position : Vector3.zero;
            Vector3 opposite = right ? right.position : origin;
            Vector3 line = Vector3.ProjectOnPlane(opposite - origin, Vector3.up);
            if (line.sqrMagnitude < .0001f && left)
                line = Vector3.ProjectOnPlane(left.forward, Vector3.up);
            if (line.sqrMagnitude < .0001f) line = Vector3.right;
            var owner = Anchor == ShotAnchor.Defender ? b : a;
            var root = owner?.EffectiveTransform;
            Transform bone = root;
            center = Mid(a,b);
            if (Anchor == ShotAnchor.Attacker || Anchor == ShotAnchor.Defender)
            {
                center = root ? root.position : origin;
                var animator = root && HumanBone!=HumanBodyBones.LastBone ? root.GetComponentInChildren<Animator>() : null;
                var human = animator && animator.isHuman ? animator.GetBoneTransform(HumanBone) : null;
                if(human){bone=human;center=human.position;}
                else if (owner?.Sockets != null)
                {
                    owner.Sockets.TryGetSocket(Socket, CustomSocket, out var socket, out var fallback);
                    if (socket) bone = socket;
                    if (bone) center = bone.TransformPoint(fallback);
                }
                else if (Socket != PresentationSocketType.Root && Socket != PresentationSocketType.Ground)
                    center += Vector3.up * (Socket == PresentationSocketType.Head ? 1.6f : 1.05f);
            }
            axes = Quaternion.LookRotation(Vector3.Cross(line, Vector3.up), Vector3.up);
            if (KeepSide && (axes * Vector3.forward).z < 0)
                axes *= Quaternion.Euler(0,180,0);
            if (Space == ShotSpace.Character && root) axes = root.rotation;
            if (Space == ShotSpace.Bone && bone) axes = bone.rotation;
            if (Space == ShotSpace.World) axes = Quaternion.identity;
        }

        public void Evaluate(Vector3 center, Quaternion axes, float time, float span,
            out Vector3 position, out Quaternion rotation, out float fov,Vector3? lookCenter=null)
        {
            float t = Mathf.Clamp01(time);
            float u = Sample(Progress, t, t);
            Vector3 local = new(Sample(X,t,Offset.x),Sample(Y,t,Offset.y),Sample(Z,t,Offset.z));
            if (Movement == ShotMovement.Spline)
            {
                float v = 1-u;
                local = local*(v*v*v) + ControlA*(3*v*v*u) + ControlB*(3*v*u*u) + Destination*(u*u*u);
            }
            float radius = Sample(Radius,t,local.magnitude + Travel*u);
            if (Anchor == ShotAnchor.Group) radius = Mathf.Max(radius, span*1.1f + 1.5f);
            local = Quaternion.Euler(0,Sample(Arc,t,OrbitDegrees*u),0) * local.normalized * Mathf.Max(.08f,radius);
            position = center + axes * local;
            Vector3 aim = (lookCenter??center) + axes * new Vector3(Sample(AimX,t,AimOffset.x),Sample(AimY,t,AimOffset.y),Sample(AimZ,t,AimOffset.z));
            Vector3 delta = position - aim;
            if (AvoidObstacles && Obstacles.value != 0 && Physics.SphereCast(aim, Clearance, delta.normalized,
                out var hit, delta.magnitude, Obstacles, QueryTriggerInteraction.Ignore))
                position = aim + delta.normalized * Mathf.Max(.08f,hit.distance-.03f);
            float phase = t * Sample(Rate,t,Frequency);
            float gain = Sample(Shake,t,Noise);
            float pitch = Sample(Pitch,t,Euler.x) + gain * (Mathf.PerlinNoise(phase,1.3f)-.5f)*2;
            float yaw = Sample(Yaw,t,Euler.y) + gain * (Mathf.PerlinNoise(4.7f,phase)-.5f)*2;
            Quaternion baseRotation = AutoAim && delta.sqrMagnitude > .0001f ? Quaternion.LookRotation(-delta) : axes;
            fov = Mathf.Clamp(Sample(Lens,t,Fov), 8, 115);
            float tangent=Mathf.Tan(fov*Mathf.Deg2Rad*.5f);
            if(AutoAim){
                pitch+=Mathf.Atan(2*ScreenBias.y*tangent)*Mathf.Rad2Deg;
                yaw-=Mathf.Atan(2*ScreenBias.x*tangent*16f/9)*Mathf.Rad2Deg;
            }
            rotation = baseRotation * Quaternion.Euler(pitch,yaw,Sample(Bank,t,Roll));
        }
    }
}