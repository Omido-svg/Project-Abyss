# 명성 Unity 툰 텍스처

`MS_Anim.blend`의 중립 메시와 머티리얼을 기준으로 만든 PNG 20장이다. `Hair_AnisoShift`는 **UV2**를 쓰고, 나머지 캐릭터와 무기·소품 마스크는 기존 **UV0**으로 샘플링한다. 영역 및 얼굴 마스크에는 UV 섬 바깥으로 16px 폭의 패딩을 적용했다. 눈 마스크는 피부 UV가 차지하는 픽셀을 패딩에서도 보호한다.

## 파일과 채널 연결

| 폴더 | 파일 | 해상도 | 대상과 채널 |
|---|---|---|---|
| `01_Ramp_LUT` | `T_Toon_DiffuseRamp.png`, `T_Toon_SpecularRamp.png` | 256×16 | 히후미 예시와 같은 공용 램프. 각 조명 계산값을 U, 0.5를 V에 사용 |
| `02_Face_Masks` | `T_MS_Face_CharacterMask_RGBA.png` | 1024×1024 | `Head.001` 얼굴 머티리얼. R 피부, G 가죽, B 금속, A 얼굴 노멀 보정 영역. 명성의 얼굴에서 G와 B는 0 |
| `02_Face_Masks` | `T_MS_Face_EffectMask_RGBA.png` | 1024×1024 | `Head.001` 얼굴 머티리얼. R 왼쪽 −45°, G 정면 0°, B 오른쪽 +45° 앞머리 그림자, A 눈알·눈썹·속눈썹 |
| `02_Face_Masks` | `T_MS_Face_FaceMask.png`, `T_MS_Face_EyeMask.png`, `T_MS_Face_BangsShadow_RGB.png` | 1024×1024 | 통합본의 채널을 개별 확인할 때 사용 |
| `03_Region_Masks` | `T_MS_Body_RegionMask_RGB.png` | 2048×2048 | `Body.001`. R 피부, G 구두 가죽, B 금장·단추, 검정 천·기타 |
| `03_Region_Masks` | `T_MS_Face_RegionMask_RGB.png` | 1024×1024 | 얼굴 통합 마스크의 RGB를 별도로 연결할 때 사용 |
| `03_Region_Masks` | `T_MS_Weapon_*_RegionMask_RGB.png` 3장 | 1024×1024 | `Baekwoo`는 `백우_R`과 `백우_L` 공용, `Nakil`은 `낙일`, `Jeokseol`은 `적설`. G 가죽·어두운 손잡이, B 금속, 검정 천·기타 |
| `03_Region_Masks` | `T_MS_Prop_*_RegionMask_RGB.png` 4장 | 1024×1024 | `ResonanceTrap` 공명덫, `ExplosiveTrap` 폭발덫, `ContagionTrap` 전염덫, `Ledger` 장부. G 가죽, B 금속 |
| `04_Hair_Masks` | `T_MS_Hair_StrandWidth.png` | 1024×1024 | `Hair.001` 외곽선 굵기 배율. Blender의 `Col.g`에 이관한 원본 마스크 |
| `04_Hair_Masks` | `T_MS_Hair_BangsMask.png` | 1024×1024 | `Hair.001` 앞쪽 가닥의 가중치. 눈 합성용 머리카락 판별 패스에서 사용 |
| `04_Hair_Masks` | `T_MS_Hair_AnisoShift.png` | 512×512 | `Hair.001` UV2 `UVMap_HairFlow`용 이방성 이동량. 중립값 0.5, Wrap U는 Repeat |
| `04_Hair_Masks` | `T_MS_Hair_AngelRing.png` | 512×512 | `Hair.001` UV0용 커스텀 하이라이트 띠 |

## Unity 임포트 설정

- PNG의 **sRGB (Color Texture)**를 끈다. 두 RGBA 파일은 **Alpha Source → Input Texture Alpha**, **Alpha Is Transparency → Off**로 지정한다. 검증 시 Texture Compression은 **None**으로 시작한다.
- 두 램프는 **Wrap Mode → Clamp**, **Filter Mode → Bilinear**, **Generate Mip Maps → Off**로 지정한다.
- 얼굴 노멀을 Head 본 정면 방향으로 섞을 때는 `CharacterMask.a`를 혼합 가중치에 곱한다. `EffectMask.rgb`는 캐릭터 정면 기준 광원 방위에 따라 보간한다. 세 샘플은 광원 고도 34°에서 구웠다. 채널값 1은 머리카락 차폐를 뜻한다.
- 눈 보임 효과에는 `EffectMask.a`, 헤어의 `BangsMask`, 캐릭터별 깊이 또는 스텐실을 함께 사용한다. 벽과 소품처럼 머리카락 이외의 가림도 깊이 검사를 거치게 한다.
- Hair Outline은 정점 컬러 G를 사용한다. Blender의 FBX 내보내기에서 **Geometry → Vertex Colors → Linear**를 선택한다. 동일한 굵기 배율을 PNG로 읽는 셰이더에서는 UV0의 `StrandWidth`를 사용한다.
- `AnisoShift`는 **두 번째 UV 채널(`TEXCOORD1`)**을 사용한다. 원통 전개가 뒤통수에서 감기므로 U는 Repeat, V는 Clamp로 두고, FBX 임포트 시 라이트맵 UV 자동 생성으로 두 번째 채널을 덮는 설정을 끈다. 이방성 방향은 Head 본의 위쪽 벡터를 모발 표면에 투영해 구한다. Unity의 기본 탄젠트는 Base Color용 UV0에 대응한다.
- `AngelRing`은 커스텀 패스에서 UV0으로 샘플링한다. UTS 내장 Angel Ring에는 별도의 정면 투영 UV와 내장 패스의 색 텍스처 규격을 적용한다. [Unity Toon Shader Angel Ring](https://github.com/Unity-Technologies/com.unity.toonshader/blob/master/com.unity.toonshader/Documentation~/AngelRing.md)

## 베이크 기준

### Hair

`Hair.001`의 35,235개 코너에 `Col`을 저장했다. G는 굵기 마스크, R·B·A는 1이다. 눈 가림 가닥의 평균은 텍스처 표면 0.187, Blender 코너 0.208이었다. 일반 앞머리 0.546, 측면 0.666, 정수리·뒷머리 0.920은 각 영역의 UV 픽셀 평균이다. Blender에서는 Base Color용 `Attribute`를 활성 렌더 UV로 사용한다.

머리 위쪽 벡터를 표면에 투영하고 각 UV의 V 방향을 대조했다. 면적 가중 30° 이내 정렬률은 UV0 13.4%, UV2 88.1%다. UV2 V의 정방향 비율은 100%이며, 유효 삼각형은 전체 면적의 99.4%를 포함한다. Blender에서 FBX로 내보낸 뒤 다시 불러와 두 UV와 코너 컬러가 전달되는 것을 확인했다.

### Face

앞머리 그림자는 중립 얼굴에서 `Hair.001`로 가시성 레이를 발사해 구웠다. 얼굴 전면 3,846점에서 방향별 단일 광선과 베이크 채널을 대조한 결과, 좌·정면·우측 일치율은 97.3%, 91.2%, 96.6%였다. 마스크에는 광원 방향 주변 여러 광선을 섞은 가장자리가 있어 단일 광선과 차이가 생긴다. 실제 표정과 모발 애니메이션에서는 가림 정도가 달라질 수 있다.

EyeMask는 눈알·눈썹·속눈썹 1,238개 면의 9,328개 표본에서 알파 0.5 기준 99.83%를 포함했다. Bilinear 샘플링으로 검사한 비대상 표본에서는 같은 임계값을 넘는 이탈이 0건이었다. FaceMask의 3D 표본 평균은 이마 0.887, 볼 0.999, 코 0.990, 턱 전환부 0.647, 귀·목 0이다.

### Weapons and props

백우는 총몸·총구·방아쇠울을 B, 양옆 그립 패널을 G로 분류했다. 적설은 타격부·체인·금속 연결부를 B, 감긴 손잡이를 G로 분류했다. 낙일은 칼날·코등이를 B, 감긴 손잡이를 G로 분류했다. 장부는 종이 0, 표지 G, 금속 장식 B를 적용했다. 덫은 본체 하우징·금장을 B, 발광 코어·유리 부분을 0으로 분류했다. 

캐릭터 전용 조명, 주변 그림자 수신, 깊이 기반 안쪽 선과 림 라이트는 Unity의 조명·렌더 패스에서 구현한다.
