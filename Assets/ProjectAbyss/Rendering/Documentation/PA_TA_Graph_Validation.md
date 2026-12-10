# Shader Graph 검증 결과

## 비교 환경과 증거

Unity 6000.0.56f1, D3D11, RTX 5060 Ti, PC Forward+, Native RenderGraph. 원본 히후미 TA 씬의 Main Camera로 동일 프레임을 1024×768에 렌더했다. 비교 머티리얼의 기존 셰이더 프로퍼티 770개 인스턴스 값, 텍스처/ST, 렌더 큐, 인스턴싱과 GI 플래그를 검사했다. 9개 머티리얼의 비교에서 다른 값은 0건이었다. 9개 렌더러의 슬롯을 제자리에서 교체하여 스킨과 렌더러 MPB를 사용했다.

| 비교 | 실제 결과 |
|---|---|
| 기본 HLSL ↔ 결합 Graph | RGB 평균 절대 오차 0.00000085/255. 전체 786,432픽셀에서 각 채널 최대 차이 1단계. |
| 직접 Graph 교체 PoC | 전용 LightMode가 빠졌다. 기존 Renderer Feature를 켜거나 꺼도 직접 Graph 프레임 출력이 같다. |
| 히후미 추가 16 케이스 | 얼굴·헤어 3방향 근접, 헤어 B/Off, 환경 차폐 주입, 해석 램프, 재질 토글, 실제 및 합성 알파, 합성 Bump, 포인트 추가광, Linear/Exp2 포그, 임시 Lite 재질. 모든 A/B에서 최대 RGB 차이 1단계 이하. |
| 빌야르·명성 정적 렌더 6 케이스 | 원본 TA Test FBX를 임시로 배치해 빌야르 9슬롯과 명성 8슬롯에 기존 머티리얼/Graph 사본을 각각 달았다. 전신·얼굴 확대·측면 모두 채널 최대 차이 1단계 이하. FBX 포즈와 임시 키 라이트 MPB를 사용했다. |
| 포인트 추가광과 포그 | 포인트 광원 추가 시 기준 화면 181,386픽셀이 2단계 넘게 바뀌었다. Linear/Exp2 포그는 각 약 40만 픽셀에 영향을 줬다. 세 A/B 모두 최대 차이 1단계 이하였다. |
| Lite HLSL ↔ Lite Graph | Hifumi 머티리얼의 런타임 슬롯을 임시 Lite로 변환해 검증했다. 기존 Lite HLSL이 읽는 미노출 Face 텍스처 바인딩을 Graph에 보존한 뒤 최대 차이 1단계였다. |
| 합성 알파 Off → On | 같은 헤어 메시에서 1,817픽셀이 2단계 넘게 바뀌었다. On 상태 HLSL과 Graph 출력의 최대 차이는 1단계다. |
| DiffuseRamp Branch 편집 | 결과를 0.02로 바꾸자 391,569픽셀이 2단계 넘게 바뀌었다. 원본 그래프 바이트를 복원하고 재컴파일이 끝난 뒤 촬영한 프레임은 수정 전과 동일했다. |

[히후미 A/B 및 차이 이미지](../Tests/GraphComparison/Hifumi_Graph_AB.png) · [빌야르·명성 A/B](../Tests/GraphComparison/Bilyar_Myeongseong_Graph_AB.png) · [히후미 Graph 비교 씬](../Tests/GraphComparison/Hifumi_Toon_Graph_Comparison.unity)

### 컴파일과 Frame Debugger

Native Graph 3개의 Forward, DepthOnly, DepthNormalsOnly, ShadowCaster를 D3D11 Editor에서 강제 컴파일했다. Shader Graph 3개와 비교 ShaderLab 3개에서 ShaderUtil 오류 0건을 확인했다. Sub Graph 26개를 임포트했고 26개가 유효했다. `loop only executes for 0 iteration(s), forcing loop to unroll` 경고 1종은 URP 광원 관련 변형에 남았다. 수동으로 모든 그래프를 열어 개별 저장하는 확인과 Unity Player 빌드는 실행하지 않았다.

Play Mode에서 비교 씬의 Main Camera Frame Debugger 이벤트 75개를 수집했다. 이벤트의 드로우 순서는 다음과 같다.

| 주요 이벤트 | 드로우 수 |
|---|---:|
| Main Light Shadowmap | 4 |
| DepthNormalPrepass | 11 |
| DrawOpaqueObjects | 11 |
| PA_CharacterBuffer | 10 |
| PA_OutlinePass | 11 |
| PA_ScreenStylizationPass | 1 |
| PA_EyeOverlayPass | 10 |

### Profiler — 레이아웃 수정 전

비교 씬 Play Mode, 카메라 1089×567. 동일 씬에서 HLSL과 결합 Graph를 두 차례씩 번갈아 적용했다. 각 구간 50프레임 준비 후 60프레임씩 Unity ProfilerRecorder로 샘플링했다. GPU는 유효한 양수만 중앙값에 포함했다. Frame Debugger와 Profiler는 별도 실행이며 드로우 카운트 집계 범위가 다르다.

| 측정값 | HLSL 1 / 2 | Graph 결합 1 / 2 |
|---|---:|---:|
| Draw Calls Count | 64 / 64 | 64 / 64 |
| SetPass Calls Count | 54 / 54 | 54 / 54 |
| Batches Count | 64 / 64 | 64 / 64 |
| Main Thread 중앙값 | 10.58 / 6.35 ms | 6.43 / 6.27 ms |
| GPU Frame Time 중앙값 | 1.32 / 1.10 ms | 1.28 / 1.11 ms |
| GPU 유효 표본 | 41 / 45 | 42 / 47 |

Editor에서 짧게 수집한 값으로, 운용 성능 판정은 보류한다. SRP Batcher 검사에서 기존 High/Lite와 단독 Graph 3개는 호환 코드를 반환했다. 결합 Lite는 SRP Batcher 비호환을 보고했다. 결합 High/Environment는 `UnityPerMaterial CBuffer inconsistent size inside a SubShader (DepthNormals)`를 반환했다. 기존 Environment도 별도로 선언되지 않은 HLSL 프로퍼티를 보고했다. 장면 전체 규모의 변형 수, MPB 비용 분리, Mobile 및 Player 프로파일링은 남아 있다.

### TA 기능 판정

| TA | 기존 경로 보존 및 검증 | Graph 이관 상태 |
|---|---|---|
| 01 확산 램프 | LUT/해석식과 노드 수정·복원 비교 | PASS, 히후미 표면 |
| 02 반사 램프 | 기존 머티리얼과 해석 램프 조합 A/B | PASS, 히후미 표면 |
| 03 캐릭터 광원 | 기존 레이어, 방향 override 3종 및 포인트 추가광 A/B. 스팟 추가광 검증 대기 | PARTIAL, URP API 유지 |
| 04 환경 그림자 | 4개 높이와 차폐 값 주입 비교. TestRoof 동작은 대기 | PASS, 주입 경로 |
| 05 외곽선 팽창 | 기존 메시 Pass 드로우와 세 캐릭터의 외곽선 On/Off A/B 확인 | PARTIAL, ShaderLab 유지 |
| 06 외곽선 색 | 기존 Pass 기본 A/B. 파라미터별 비교 대기 | PARTIAL, ShaderLab 유지 |
| 07 거리·FOV 굵기 | 기존 Pass 기본/근접 A/B. 직교·원거리 스트레스 대기 | PARTIAL, ShaderLab 유지 |
| 08 헤어 정점 폭 | Vertex Color G·텍스처 대체 규격 유지. 굵기 스윕 대기 | PARTIAL, Graph는 디버그 |
| 09 내부 깊이·노멀선 | 기존 Fullscreen Pass 실행 확인. 다중 캐릭터 대기 | PARTIAL, 기존 HLSL |
| 10 얼굴 노멀 | 히후미 및 빌야르·명성의 정적 얼굴 근접 A/B | PASS, 히후미 표면 |
| 11 앞머리 그림자 | 좌·정면·우 광원과 머리 방향을 사용한 근접 A/B | PASS, 히후미 표면 |
| 12 눈 비침 | 세 캐릭터 A/B, 같은 앞머리, 다른 ID, 비앞머리, 벽, 깊이 범위 초과를 확인. 동작 중 손·무기 가림은 대기 | PARTIAL, ShaderLab 유지 |
| 13 부위별 그림자 색 | 켜짐·꺼짐 비교 | PASS, 히후미 표면 |
| 14 부위별 반사 | 히후미 토글 비교, 빌야르·명성 기본 무기 렌더 비교. 애니메이션과 교체 동작 대기 | PASS, 히후미 표면 |
| 15 헤어 반사 A/B | 히후미 A/B/Off 및 빌야르·명성의 기본 헤어 렌더. 타 캐릭터 모드별 금속 장식 검증 대기 | PASS, 히후미 표면 |
| 16 깊이 림 | 기존 Fullscreen Pass 실행. 깊이 임계값·다중 ID 확인 대기 | PARTIAL, 기존 HLSL |

## SRP Batcher 수정 후 재검증

Graph Forward가 생성한 `UnityPerMaterial` 선언을 Character Buffer, Outline, Eye Overlay, ShadowCaster, DepthOnly, DepthNormals에서도 사용하도록 정렬했다. Unity 6.0.56f1 D3D11에서 High·Lite·Environment 결합 셰이더의 SRP Batcher 호환 코드는 모두 **0**이었고 강제 컴파일에서 오류 0건을 확인했다. 일부 기존 HLSL 변형에 컴파일러의 잠재적 미초기화 경고가 남아 있다.

| 캐릭터 | 전환한 캐릭터 원본 머티리얼 | 외곽선 켜짐/꺼짐 반응 픽셀 | 눈 비침 켜짐/꺼짐 반응 픽셀 |
|---|---:|---:|---:|
| Hifumi | 8 | 2,584 | 339 |
| Bilyar | 8 | 21,983 | 122 |
| Myeongseong | 7 | 3,207 | 647 |

반응 픽셀은 RGB 중 하나라도 8비트 기준 2단계를 넘겨 변한 픽셀이다. 표의 수치는 기존 HLSL과 수정된 Graph에서 모두 같았다. 활성화와 비활성화 프레임 각각의 A/B 최대 차이는 1단계 이하였다. 히후미는 비교 씬의 실제 스키닝과 MPB를 사용했고, 빌야르·명성은 원본 FBX, 원본 머티리얼, 임시 캐릭터 ID 및 조명 MPB를 사용해 확인했다.

같은 캐릭터 앞머리로 가린 눈을 따로 만든 실제 렌더링 테스트에서 양쪽 셰이더 모두 96,100픽셀이 반응했다. 다른 캐릭터 ID, 몸체·앞머리 이외 가림, 벽, 최대 깊이 간격 초과에서는 반응 픽셀이 0개였다. [외곽선 및 눈 비침 비교 이미지](../Tests/GraphComparison/Hifumi_SRP_Batcher_Pass_AB.png)

캐릭터 원본 23개의 `m_Shader` GUID만 교체했다. 각 머티리얼 GUID, 직렬화된 텍스처·수치·컬러와 렌더 설정이 유지됐다. `Olaf_Test`, `Hifumi_Test`, `Yujin_Test` 전투 테스트 프리팹의 종속성을 검사했다. 이 프리팹들은 캐릭터 TA 모델에 대응하는 원본 23개 머티리얼 대신 기존 모델과 별도의 Lit·아웃라인·오라 머티리얼을 참조하고 있다. SRP Batcher 검증 당시에는 전투 외형 프리팹과 FBX 임포터를 유지했다. 이후 전투 프리팹 연결 결과는 아래에 기록했다.

SRP Batcher 호환은 셰이더에 대한 검사다. 렌더러가 기존 `MaterialPropertyBlock`을 쓰는 경우 URP에서 해당 드로우가 SRP Batcher 대상에서 제외될 수 있다. 위 성능 표는 레이아웃 수정 전의 Editor 측정이며 수정 후 배치 수나 성능 향상 측정으로 해석하지 않는다. Mobile Renderer에는 기존부터 해당 TA Renderer Feature가 없다. Mobile 및 Player 빌드는 검증하지 않았다.

## 세 캐릭터의 전투 프리팹 연결 검증

`Battle Test Scene.unity`의 시나리오 선택으로 각 캐릭터를 실제 플레이어로 소환했다. 전투용 원본 머티리얼을 쓰는 새 FBX 외형을 확인했고, 기존 전투 컴포넌트와 카메라 참조를 유지했다. 전투 프리팹의 기존 메시 렌더러와 애니메이터는 복구할 수 있도록 비활성 상태로 남겼다. 몸 파트 타격 앵커와 무기 카메라 앵커는 새 본을 따라간다.

| 플레이어 | 게임 프리팹 | 기존 HLSL / Graph 외곽선 반응 픽셀 | 기존 HLSL / Graph 눈 비침 반응 픽셀 |
|---|---|---:|---:|
| 빌야르 | `Olaf_Test.prefab` | 5,207 / 5,207 | 51 / 51 |
| 히후미 | `Hifumi_Test.prefab` | 2,053 / 2,053 | 317 / 317 |
| 명성 | `Yujin_Test.prefab` | 2,740 / 2,740 | 1,156 / 1,156 |

D3D11, PC Forward+, Play Mode에서 실제 전투 카메라와 동일 장면의 검증 구도를 사용했다. 외곽선 반응은 시험 전신 구도, 눈 비침 반응은 카메라 각도 네 곳 중 효과가 가장 큰 구도에서 계산했다. 효과 On/Off 차분은 기존 HLSL과 결합 Graph에서 픽셀 단위로 같았다. 테스트의 절대 RGB 오차는 최대 2/255였다. Graph 셰이더 오류는 0건이었다.

빌야르의 기존 `Olaf_NormalAttack`을 새 Humanoid Avatar에서 평가했을 때 오른손이 약 26.4° 회전했고 도끼는 손에 상대 위치를 유지했다. 명성의 실제 `QueueWeaponSwitchFromPreparation`을 호출해 낙일·적설·백우 순서로 무기 변경을 확인했다. 표시 메시와 각 `MS_Idle_*` 상태가 전투 무기와 일치했다. 히후미와 명성의 무장별 Idle은 FBX의 Generic 애니메이션을 사용한다. 두 캐릭터의 미제작 전투 모션을 이번에 새로 제작하지 않았다.

[세 캐릭터 비교 씬](../Tests/GraphComparison/Trio_Toon_Graph_Comparison.unity) · [실제 전투 외곽선과 눈 비침 캡처](../Tests/GraphComparison/Battle_Toon_Pass_AB.png)

