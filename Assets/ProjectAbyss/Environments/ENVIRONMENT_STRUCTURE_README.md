# Project Abyss — Stage 1~3 Environment Asset Structure

모든 Stage 1~3 환경 에셋은 `Assets/ProjectAbyss/Environments/`와 `Assets/5. Scenes/Stages/`에 완전히 격리되어 있어 `Battle-Logic` 브랜치(`Assets/1. Scripts/`, `Assets/2. Data/`) 머지 시 충돌이 발생하지 않습니다.

## 폴더 및 스테이지별 텍스처 단위 분류

```text
Assets/5. Scenes/Stages/
├── Stage_01.unity  (+ Stage_01/OcclusionCullingData.asset)
├── Stage_02.unity  (+ Stage_02/OcclusionCullingData.asset)
└── Stage_03.unity  (+ Stage_03/OcclusionCullingData.asset)

Assets/ProjectAbyss/Environments/
├── Shared/                               # Stage 1~3 공용 라이브러리
│   ├── Meshes/                           # Summit_Beacon.fbx, PA_VolumetricMistQuad, PA_LightShaftCone
│   ├── Prefabs/                          # PF_Summit_Beacon.prefab
│   ├── Materials/                        # M_S1_ForgedIron, M_S1_Lantern, M_PA_ExplorerProxy
│   └── Textures/
│       ├── 01_Pigment_Linear/            # Non-Color 곱셈 변조용 피그먼트 (Linear)
│       ├── 02_Normal/                    # OpenGL 탄젠트 노멀맵
│       └── 03_Roughness/                 # 거칠기 맵 (Linear, 셰이더 내 Smoothness 자동 반전)
├── Stage_01/                             # Stage 1 (고원 석조 마을 & 개울 & 설산 등대)
│   ├── Meshes/  |  Meshes_LOD1/  |  Prefabs/  |  Materials/
│   ├── SceneData/                        # Stage_01_NavMesh.asset, Stage_01_VolumeProfile.asset
│   └── Textures/
│       ├── 01_BaseColor_sRGB/            # sRGB 베이스 컬러
│       ├── 01_Pigment_Linear/            # Linear 피그먼트 변조/배경 맵
│       ├── 02_Normal/                    # Normal Map
│       └── 03_Roughness/                 # Linear Roughness Map
├── Stage_02/                             # Stage 2 (우천 산업 고딕 거리 & 암산 등대)
│   ├── Meshes/  |  Meshes_LOD1/  |  Prefabs/  |  Materials/
│   ├── SceneData/                        # Stage_02_NavMesh.asset, Stage_02_VolumeProfile.asset
│   └── Textures/
│       ├── 01_BaseColor_sRGB/            # sRGB 베이스 컬러 & 아틀라스
│       ├── 02_Normal/                    # Normal Map
│       ├── 03_Roughness/                 # Linear Roughness Map
│       └── 04_AO/                        # Linear Ambient Occlusion Map
└── Stage_03/                             # Stage 3 (등대 심장실 로툰다 & 광학 코어)
    ├── Meshes/  |  Meshes_LOD1/  |  Prefabs/  |  Materials/
    ├── SceneData/                        # Stage_03_NavMesh.asset, Stage_03_VolumeProfile.asset
    └── Textures/
        ├── 01_BaseColor_sRGB/            # sRGB 베이스 컬러
        ├── 02_Normal/                    # Normal / Toolmarks / Chasing / Micrograin Map
        ├── 03_Roughness/                 # Roughness / Dryness / Wear Map (Linear)
        ├── 04_AO/                        # OpticFoot_AO (Linear)
        └── 05_Emission/                  # Fireheart_Lustre (sRGB Emission)
```
