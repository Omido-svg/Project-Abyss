# Project Abyss — Toon Rendering Data Contract (`PA_TA_DataContract.md`)

## 1. Material Role 규약 (`_PA_MaterialRole`)
- `0 = Body`: BaseMap + 선택적 `_RegionMask` (RGB). FaceWeight는 항상 `0`.
- `1 = Face`: BaseMap + `_FaceCharacterMask` (RGBA: RGB=Region, A=FaceMask) + `_FaceEffectMask` (RGBA: RGB=BangsShadow Left/Front/Right, A=EyeMask).
- `2 = Hair`: BaseMap + `_PA_HairBangsMask` (UV0, 앞머리=1) + Vertex Color G (가닥 굵기 `#08`) + `UV2` (`UVMap_HairFlow`, `#15` AnisoShift/AngelRing).
- `3 = Weapon`: BaseMap + `_RegionMask` (RGB: B=금속, G=가죽/반광, 검정=천).
- `4 = Environment`: BaseMap + 선택적 NormalMap (`PA_Environment.shader`, 캐릭터 버퍼 미참여).

## 2. 채널 규약 & 텍스쳐 임포트 규칙 (`PA_ToonTexturePostprocessor.cs`)
- **Region RGB**: `R=Skin`, `G=Leather/Gloss`, `B=Metal`, `Remainder (1 - R - G - B)=Default/Cloth`. 셰이더에서 `r /= max(1, r.x+r.y+r.z)`로 자동 정규화.
- **Face RGBA 2장**:
  - `*_Face_CharacterMask_RGBA.png`: `sRGB=OFF`, `Alpha Source=Input Texture Alpha`, `Alpha Is Transparency=OFF`, `Uncompressed`
  - `*_Face_EffectMask_RGBA.png`: `sRGB=OFF`, `Alpha Source=Input Texture Alpha`, `Alpha Is Transparency=OFF`, `Uncompressed`
- **공용 LUT 2장** (`Assets/ProjectAbyss/Rendering/Textures/Shared/`):
  - `T_Toon_DiffuseRamp.png`, `T_Toon_SpecularRamp.png`: `sRGB=OFF`, `Clamp`, `Mipmap=OFF`, `Uncompressed`
- **Character Buffer MRT** (`PA_CharacterBufferFeature`):
  - `RT0 (_PA_CharBufferTex, R8G8B8A8_UNorm)`: `R = ID/255 (0=BG)`, `G = 1.0 (HairBangs) / 0.25 (NonBangsChar) / 0 (BG)`, `BA = Octahedral World Normal`
  - `RT1 (_PA_CharDepthTex, R32_SFloat)`: `R = LinearEyeDepth (meters)`

## 3. 히후미(`Hifumi_TA_Test.fbx`) 실제 바인딩 표

| Renderer / SubMesh | Material | Role | BaseColor | TA Masks / Mesh Data |
|---|---|---|---|---|
| `body.001` [0], `리본_Rig`, `술잔_Rig` | `M_Hifumi_Body` | Body | `T_Hifumi_Body_BaseColor` | `T_Hifumi_Body_RegionMask_RGB` |
| `body.001` [1] | `M_Hifumi_Face` | Face | `T_Hifumi_Face_BaseColor` | `T_Hifumi_Face_CharacterMask_RGBA`, `T_Hifumi_Face_EffectMask_RGBA` |
| `Hair.001` | `M_Hifumi_Hair` | Hair | `T_Hifumi_Hair_BaseColor` | `T_Hifumi_Hair_BangsMask`, `AnisoShift`, `AngelRing`, `colors32.g` `[13..255]`, `uv2` (`UVMap_HairFlow`) |
| `Skirt.001` | `M_Hifumi_Skirt` | Body | `T_Hifumi_Skirt_BaseColor` | Cloth 상수 (RegionMask 불필요) |
| `Coat_3` [0] / [1] | `M_Hifumi_Coat_Outer` / `Inner` | Body | `T_Hifumi_Coat_BaseColor` / 단색 | Cloth 상수 (Inner 외곽선 OFF) |
| `검_Tex` | `M_Hifumi_Weapon_Sword` | Weapon | `T_Hifumi_Sword_BaseColor` | `T_Hifumi_Weapon_Sword_RegionMask_RGB` |
| `검집_Tex` | `M_Hifumi_Weapon_Scabbard` | Weapon | `T_Hifumi_Scabbard_BaseColor` | `T_Hifumi_Weapon_Scabbard_RegionMask_RGB` |
