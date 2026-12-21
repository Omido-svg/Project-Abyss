# Project Abyss — Shader & HLSL Module Structure

모든 렌더링 셰이더와 HLSL 모듈은 역할별·공용/전용 단위로 식별 가능하게 분리되어 있으며, `Battle-Logic` 브랜치(`Assets/1. Scripts/`, `Assets/2. Data/`)와 파일 경계가 완전히 분리되어 있습니다.

## 폴더 구조

```text
Assets/ProjectAbyss/Rendering/Shaders/
├── 01_Character/                         # 캐릭터 마스터 셰이더 (Battle/Character 전용)
│   ├── PA_Character_High.shader          # 풀 16-기법 HLSL 캐릭터 셰이더
│   └── PA_Character_Lite.shader          # 경량화 캐릭터 셰이더
├── 02_Environment/                       # 환경 마스터 및 특수 셰이더 (Stage 1~3)
│   ├── PA_Environment.shader             # 환경 PBR-Toon 마스터 (Multi-UV, Roughness/AO, Wind, Haze, SRP Batcher)
│   ├── PA_Environment_Water.shader       # Stage 1 개울 고급 수면 (깊이 흡수·굴절·폼·Planar 반사)
│   ├── PA_Environment_StylizedSky.shader # Stage 1~3 절차적 구름·Cloudbreak 스카이박스
│   ├── PA_Environment_VolumetricMist.shader # Stage 1~2 볼륨 안개 커튼
│   └── PA_Environment_LightShaft.shader  # Stage 3 천창 방사형 광축 (God Rays)
├── 03_Passes/                            # 셰이더 패스 본체 (캐릭터 / 환경 완전 분리)
│   ├── PA_ToonSharedPasses.hlsl          # 캐릭터 패스 (Forward, CharacterBuffer, Outline, EyeOverlay, Shadow, Depth)
│   └── PA_EnvironmentPasses.hlsl         # 환경 패스 (Forward, Outline, Shadow[Skip지원], Depth, DepthNormals)
├── 04_HLSL_Modules/                      # 기능별 서브 HLSL 모듈
│   ├── 01_Shared_Core/                   # [공용] PA_Common, PA_Normal, PA_MaskDecoder, PA_RegionWeights, PA_DebugView
│   ├── 02_Shared_Lighting/               # [공용] PA_LightInput, PA_ToonDiffuse, PA_ToonSpecular, PA_EnvironmentShadow
│   ├── 03_Shared_Outline/                # [공용] PA_Outline (Inverted Hull, Colored, Distance/FOV Comp)
│   ├── 04_Character_Only/                # [캐릭터 전용] PA_Face, PA_BangsShadow, PA_EyeVisibility, PA_Hair
│   ├── 05_Environment_Only/              # [환경 전용] PA_EnvironmentSurface (Multi-UV, 3D Noise, Haze, Wind, DualWaterNormal)
│   └── 06_Screen_PostProcess/            # [스크린 패스 전용] PA_DepthNormalEdge, PA_DepthRimLight
└── 05_Hidden_PostProcess/                # URP Renderer Feature 전용 Hidden 셰이더
    └── PA_ScreenStylization.shader       # 캐릭터 G-Buffer 기반 Inner Edge(#09) & Depth Rim(#16)
```

## 핵심 설계 원칙
- 캐릭터 셰이더(`01_Character` + `PA_ToonSharedPasses.hlsl`)와 환경 셰이더(`02_Environment` + `PA_EnvironmentPasses.hlsl`)는 **공용 HLSL(`01~03_Shared_*`)만 공유**하고 패스·CBUFFER를 분리해 상호 회귀 위험을 제거했습니다.
- 모든 환경 머티리얼은 `ProjectAbyss/Toon/Environment` 단일 CBUFFER로 **SRP Batcher 호환 + GPU Instancing**을 유지합니다.
