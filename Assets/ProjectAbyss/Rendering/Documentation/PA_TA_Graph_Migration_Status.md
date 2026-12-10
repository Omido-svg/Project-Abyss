# Project Abyss Shader Graph 이관 현황

기준은 `Default-Battle-Test`의 `89a3ffbb66bbecd7769c33f39bb7207d953f7b5a`다. Unity 6000.0.56f1, URP와 Shader Graph 17.0.4, PC Renderer의 Forward+ 및 Native RenderGraph에서 작업했다.

[히후미 Graph 비교 씬](../Tests/GraphComparison/Hifumi_Toon_Graph_Comparison.unity)에 새 비교 머티리얼 9개를 적용했다. 히후미·빌야르·명성의 원본 캐릭터 머티리얼 23개를 결합 Graph로 전환했다. 빌야르와 명성은 원본 FBX의 임시 인스턴스로 전신·얼굴 확대·측면을 비교했다. 이후 실제 전투 프리팹 `Olaf_Test`, `Hifumi_Test`, `Yujin_Test`의 시각 모델도 이 원본 재질을 쓰도록 연결했다. 세 캐릭터를 [별도 비교 씬](../Tests/GraphComparison/Trio_Toon_Graph_Comparison.unity)에 함께 저장했다.

## 단계별 상태

| 단계 | 상태 | 실행 결과와 남은 조건 |
|---|---|---|
| M0 기준선 | PASS | 기존 프로퍼티, MPB, LightMode, 텍스처 및 렌더 순서를 조사하고 히후미 HLSL 기준 프레임을 캡처했다. |
| M1 패스 연동 | PASS, 히후미 PC 비교 씬 | URP Unlit Graph의 Forward를 `UsePass`로 가져오고 기존 추가 패스를 동일한 머티리얼 버퍼로 컴파일했다. Play Mode의 Native RenderGraph에서 4개 Renderer Feature와 메시 드로우를 확인했다. |
| M2 공용 표면 | PASS, 히후미 검증 범위 | 램프 LUT 및 해석식, 재질 가중치, 환경 차폐, 표면 노멀, 합성을 비교했다. DiffuseRamp 노드 수정이 렌더에 반영되고 복원 후 동일한 화면이 나오는 것을 확인했다. |
| M3 얼굴·헤어 | PARTIAL | High에 얼굴 노멀, 3방향 앞머리 그림자, UV2 헤어 A·B를 연결했다. 히후미 얼굴 근접 캡처와 모드 비교를 완료했다. 빌야르와 명성의 기본 얼굴·헤어 및 무기 렌더를 추가 비교했다. 모드별 금속 장식 대조는 남아 있다. |
| M4 외곽선·화면 | PARTIAL | 기존 ShaderLab 패스를 비교 씬에서 실행했다. 외곽선 팽창·색·FOV, 눈 가림, 내부선, 깊이 림 그래프 6개는 참조용이다. |
| M5 메인 통합 | PASS, PC Editor | 메인 Graph 3개와 결합 ShaderLab 3개를 임포트했다. 결합 셰이더 High·Lite·Environment의 SRP Batcher 호환 결과는 0이다. |
| M6 캐릭터 이관 | PASS, PC 전투 프리팹 | 캐릭터 원본 머티리얼 23개와 새 외형을 세 전투 프리팹에 연결했다. 세 캐릭터 비교 씬을 저장하고 전투 씬에서 각 캐릭터를 플레이어로 소환했다. |
| M7 회귀·정리 | PARTIAL | PC Edit·Play Mode, 픽셀 비교, Frame Debugger, ProfilerRecorder 결과를 기록했다. 같은 앞머리·다른 캐릭터 ID·몸체·벽 가림 조건을 검증했다. PC 전투 씬의 외곽선·눈 비침, 빌야르 공격 모션과 명성 무기 교체를 확인했다. Player 빌드와 Mobile은 확인하지 않았다. |

## 집계

- 메인 `.shadergraph` 3개와 `.shadersubgraph` 26개가 Unity에서 임포트됐다. Sub Graph 26개가 모두 유효했다.
- 표면 그래프가 참조하는 Sub Graph는 **20/26**개다. HairStrandWidth의 Graph 출력은 디버그에 사용하며 실제 외곽선 굵기는 기존 패스에서 계산한다. 나머지 **6/26**개는 특수 패스의 수식 참조다.
- TA **9/16**개는 Graph 표면이 담당한다. **7/16**개는 기존 특수 패스가 담당한다. **16/16**개 기존 경로를 비교 씬에 연결했으며 효과별 검증 범위는 검증 문서에 기록했다.
- 히후미 기본 프레임과 추가 16개 케이스, 빌야르·명성 정적 6개 케이스의 최대 RGB 차이는 채널당 1단계 이하였다. 20개 연결 모듈 중 그래프 수정·렌더·복원 테스트를 별도로 수행한 모듈은 DiffuseRamp **1/26**개다. 모든 모듈에 독립 기능 PASS를 부여하지 않았다.

## 검증 게이트와 롤백

`Materials/Characters`의 23개를 되돌릴 때는 Shader를 `ProjectAbyss/Toon/Character High`로 되돌린다. `Hifumi_Toon_TA_Test.unity`도 같은 원본 머티리얼 에셋을 참조하므로 현재는 Graph를 표시한다. 기존 HLSL 소스와 기준 캡처는 그대로 있다. 전투 프리팹 외형은 `CombatVisuals` 프리팹의 중첩 인스턴스다. 예전 렌더러와 애니메이터는 비활성 상태로 남아 있다. 빌야르 전투 Animator는 기존 컨트롤러와 새 Humanoid Avatar를 사용하며, 히후미·명성은 가져온 Idle 상태를 사용한다.

[모듈 지도](PA_TA_Graph_Module_Map.md) · [HLSL 예외](PA_TA_Graph_Exceptions.md) · [검증 결과](PA_TA_Graph_Validation.md) · [학습 가이드](PA_TA_Graph_StudyGuide.md)

