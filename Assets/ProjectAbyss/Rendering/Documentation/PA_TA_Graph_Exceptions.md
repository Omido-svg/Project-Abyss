# Custom Function 및 패스 예외

## 연결된 API

| 파일 / 함수 | 사용 위치 | 유지 사유 |
|---|---|---|
| `PA_GraphSurfaceAPI.hlsl` / `PA_GraphVertexData_float` | 각 메인 Graph의 Vertex Custom Interpolator | URP 그림자 좌표와 포그 계수를 정점에서 계산한다. 기존 HLSL의 정점 보간을 재현해 큰 지면 메시에서 동일한 캐스케이드 선택을 보존한다. |
| `PA_GraphSurfaceAPI.hlsl` / `PA_GraphPrimaryLight_float` | LightInput | URP Main Light, Rendering Layer 필터, 우선 추가광 탐색 API를 사용한다. 캐릭터 전용광 오버라이드는 Graph가 처리한다. |
| `PA_GraphSurfaceAPI.hlsl` / `PA_GraphAdditionalDiffuse_float` | 메인 Graph의 추가광 합성 | URP Forward+의 클러스터 반복문과 픽셀 좌표 변환이 필요하다. 루프 내부 램프는 참조 수식의 해석식 및 LUT를 사용한다. 현재 공유 LUT는 mip 1개이므로 LOD 0을 지정해 루프에서의 미분 경고를 없앴다. 향후 mip을 추가하는 LUT로 계약을 바꿀 경우 두 경로를 재검증한다. |
| `PA_GraphSurfaceAPI.hlsl` / `PA_GraphFog_float` | 메인 Graph의 최종 색·디버그 사이 | 기존 URP 포그 키워드·글로벌 색·정점 보간 계수에서 농도를 구한다. Graph에서 포그색을 Lerp하며 기존 디버그 출력은 포그를 거치지 않는다. |
| `PA_GraphSurfaceAPI.hlsl` / `PA_GraphSampleSH_float` | IndirectLighting | 엔진 SH 계수 접근만 담당한다. 조명 하한, 강도, 색 계산은 Graph에 있다. |
| `PA_GraphSurfaceAPI.hlsl` / `PA_GraphGlobalDebug_float` | 표면 디버그 | 기존 전역 디버그 모드를 읽는다. 디버그 채널 선택은 Graph 노드에서 한다. |
| `PA_GraphProjectionAPI.hlsl` / `PA_GraphProjection_float`, `PA_GraphOutlineClip_float` | 외곽선 보정·팽창 참조용 | 카메라 투영 행렬, 직교 크기, 클립 공간 변환과 reversed-Z 부호를 읽는다. 배율·팽창·깊이 바이어스 계산은 참조 Graph에 있다. |

URP Unlit Target은 기본으로 DBuffer decal과 SSAO를 추가한다. 참조 `PA_ForwardFrag`의 표면 결과에 맞추기 위해 그래프 include에서 해당 자동 처리를 끈다. Unity가 제공하는 Renderer Feature나 URP 에셋의 SSAO 설정은 그대로다. D3D11 포인트 라이트 A/B를 확인했다. 스팟 라이트, 빌드 변형과 플랫폼별 컴파일은 별도로 검증한다.

## 기존 ShaderLab 및 Renderer Feature

| 경로 | 실행 계약 |
|---|---|
| `PA_CharacterBuffer` | High의 캐릭터 ID·플래그·OctNormal 및 LinearEyeDepth MRT. 활성 카메라 깊이를 읽고 ZWrite Off |
| `PA_Outline` | High/Lite/Environment의 LightMode, Cull Front, ZWrite On, LEqual |
| `PA_EyeOverlay` | High의 LightMode, ZTest Greater, 알파 블렌드, 같은 캐릭터의 앞머리 가림 검증 |
| `PA_ScreenStylizationPass` | 기존 Fullscreen HLSL 및 Renderer Feature. 캐릭터 버퍼와 활성 컬러를 읽어 내부선과 림을 합성 |
| `ShadowCaster`, `DepthOnly`, `DepthNormals` | 기존 알파·노멀 처리와 그림자/깊이 프로파일 |

`GraphPasses`의 ShaderLab 3개는 네이티브 Graph의 `Universal Forward`를 `UsePass`로 가져온다. 나머지 메시 패스는 기존 HLSL 함수·LightMode·렌더 상태를 사용하면서 Graph와 같은 `UnityPerMaterial` 레이아웃으로 컴파일한다. Renderer Feature와 프로젝트 설정은 유지했다.

Shader Graph 17의 stock Unlit Target에는 위 커스텀 LightMode·메시 MRT·클립 공간 출력을 직접 추가하는 지원 경로가 없다. 참조 Sub Graph 6개에는 이러한 제약을 표시했다. Outline의 Vertex Color G는 Graph 표면 디버그에는 연결되어 있고 정점 팽창 계산은 기존 패스가 담당한다. 독립된 화면·외곽선 Graph의 실사용 전환은 보류했다.

`PA_GraphMaterialLayoutImporter`가 각 Graph Forward에서 생성한 `UnityPerMaterial` 선언을 `.Material.hlsl`로 동기화한다. Graph 속성 배치를 바꾸면 Unity가 이를 자동으로 갱신한다. 수동 동기화는 `Tools > Project Abyss > Rendering > Synchronize Graph Material Layouts`에서 실행한다. 새 공개 프로퍼티는 결합 ShaderLab의 Properties에도 같은 이름과 타입으로 추가한다. High·Lite·Environment 결합 셰이더는 Unity의 SRP Batcher 검사를 통과했다. MPB 드로우의 배치 여부는 셰이더 호환과 별개다.

