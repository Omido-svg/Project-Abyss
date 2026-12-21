using System.Collections.Generic;
using UnityEngine;
using ProjectAbyss.Presentation.Clash;

namespace ProjectAbyss.Editor.ClashPresentation
{
    public sealed class CinematicPreset : ScriptableObject
    {
        public List<PresentationEventData> Cuts = new();
        public int SourceFrames;
        public static readonly string[] Names = {
            "Wide Shot", "Medium Shot", "Close-up", "Extreme Close-up", "Low Angle", "High Angle",
            "Over Shoulder", "Side Tracking", "Rear Tracking", "Front Tracking", "Orbit Shot",
            "Dolly In", "Dolly Out", "Impact Zoom", "Dutch Angle", "Top View", "Spline Shot",
            "Static Shot", "Custom Shot"
        };
        public static readonly string[] Labels = {
            "두 인물 전경","상반신","얼굴 강조","디테일 확대","로우 앵글","하이 앵글","어깨 너머","측면 추적",
            "후방 추적","정면 추적","회전","다가가기","멀어지기","순간 줌","기울이기","탑 뷰","곡선 경로","고정","직접 설정"
        };
        public static PresentationEventData Create(int i, int frame, int duration)
        {
            var shot = new CinematicShot { Movement = ShotMovement.Tracking };
            var data = new PresentationEventData {
                EventType = PresentationEventType.Camera, EventId = System.Guid.NewGuid().ToString("N"),
                DisplayName = Names[i], TriggerFrame = frame, DurationFrames = duration,
                CameraMode = PresentationCameraMode.CinemachineRig, Shot = shot,
                CameraBlendDuration = .16f
            };
            if (i!=0 && i!=5 && i!=13 && i!=15 && i!=17) shot.Anchor = ShotAnchor.Attacker;
            switch (i)
            {
                case 0: shot.Anchor = ShotAnchor.Group; shot.Offset = new(0,.6f,-4.6f); shot.Fov = 45; break;
                case 1: shot.Offset = new(1,.16f,-1.7f); shot.Fov = 32; break;
                case 2: case 3:
                    shot.Socket = PresentationSocketType.Head;
                    shot.Offset = new(.78f,.03f,-.51f); shot.Fov = i==2?27:15; break;
                case 4: shot.Offset = new(1.4f,-.8f,-1.8f); break;
                case 5: shot.Offset = new(-1.2f,2.7f,-2.8f); break;
                case 6: shot.Anchor = ShotAnchor.Defender; shot.Offset = new(-3.4f,.62f,-.68f); break;
                case 7: shot.Offset = new(.5f,-.24f,-2.8f); break;
                case 8: case 9: shot.Offset = new(i==8?-2.7f:2.7f,.42f,-.55f); break;
                case 10: shot.Movement = ShotMovement.Orbit; shot.OrbitDegrees = 95; shot.Offset = new(-2,-.3f,-2); break;
                case 11: case 12:
                    shot.Movement = ShotMovement.Dolly; shot.Offset = new(.6f,.08f,i==11?-3.6f:-1.9f);
                    shot.Travel = i==11?-1.55f:1.55f; break;
                case 13:
                    data.CameraBlendDuration = .05f;
                    shot.Lens = new(new Keyframe(0,43),new Keyframe(.28f,26),new Keyframe(1,38));
                    shot.Shake = new(new Keyframe(0,0),new Keyframe(.28f,1.4f),new Keyframe(.7f,0)); break;
                case 14: shot.Roll = -12; shot.Offset = new(1,-.28f,-2.4f); break;
                case 15: shot.Offset = new(0,4.7f,-.13f); break;
                case 16: shot.Movement = ShotMovement.Spline; shot.Offset = new(-3,.2f,-2); break;
                case 17: shot.Movement = ShotMovement.Static; break;
                case 18: shot.Movement = ShotMovement.Keyframed; break;
            }
            return data;
        }
    }
}