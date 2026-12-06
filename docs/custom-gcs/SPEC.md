# Custom GCS 기능 동작 정의 (D·E·F·G·J)

- 목적: SITL 시험용 커스텀 Mission Planner. 원본 커스텀 MP(KS.JIN, v1.6.3 + 이후 빌드)의 동작을 매뉴얼·CHANGELOG 기준으로 재구현
- 원칙
  - 새 코드는 `Custom/` 폴더, 원본 파일은 연결 코드(훅) 몇 줄만 수정 → upstream 병합 충돌 최소화
  - 팝업은 모두 `Custom/FloatingPanel` 사용 (다크 청록 타이틀바, 드래그, ◐ 투명도, ⟲ 기본 위치, ✕, 위치·크기·투명도 저장)
  - 설정 저장은 `Settings.Instance` (config.xml), 키 접두사 `Custom_` / `Float_`
  - FC 파라미터 쓰기는 `MainV2.comPort.setParamAsync`, 미연결 시 비활성
- 구현 순서: J 공통 → E → F → D → G → J 나머지

---

## J. 공통 (1단계)
| ID | 동작 |
|---|---|
| J4 | `FloatingPanel`: 위 원칙의 팝업 기반. 저장된 위치가 화면 밖이면 기본 위치. `ResetAllToDefault()`로 열린 팝업 전부 기본 위치 |
| J5 | `CustomMessageBox` OKCancel: 버튼 가로 중앙 정렬, `YesText/NoText` 지정 시 그 텍스트 사용 (기본값이면 OK/Cancel) |

## E. DATA 화면 (2단계)
| ID | 기능 | 동작 |
|---|---|---|
| E2 | Alt Profile | 맵 하단 오버레이 차트. X=누적 비행거리(km), Y=고도(m, 홈 기준). FC 미션 WP 고도 + 지형(SRTM) + 실시간 트레이스(기체 아이콘). min/max 점선 드래그(값 저장). 트레이스는 범위 안 노랑, 밖 적색 + 적색 구간 최고 고도 숫자. 전압·전류 보조선. 휠 줌·드래그 팬, 휠 더블클릭 리셋. 상단 바: Clear(Disarm 때만), SITL Rst, Script, Save Image. 맵 하단 "Alt Profile" 체크박스로 표시/숨김 |
| E3 | 비행 통계 오버레이 | Armed→Disarmed 한 사이클마다 세그먼트 중간·최고고도/2 위치에 표시: Dist Traveled(m), Time in Air(m ss), Bat Remaining(%), Bat used EST(mAh, Clear 기준 상대값), Bat efficiency(mAh/km), Bat km left. Clear 전까지 누적 |
| E4 | SITL Rst | SITL 실행 중 + 연결 시 주황 활성. 확인 → 연결 해제 → SITL 프로세스 종료 → 1.5초 후 같은 인자로 재시작 → 2초 후 TCP 5760 재연결 → 차트·통계 초기화 |
| E5 | Script 버튼 | `SCR_ENABLE=1`일 때 파랑, 아니면 회색. 클릭 → `SCRIPTING_CMD STOP_AND_RESTART`. 클릭 후 연결 끊길 때까지 400 ms 파랑↔황금 깜박임 |
| E6 | Message 창 팝아웃 | Messages 탭 더블클릭 → FloatingPanel로 분리(맵 우하단, Alt Profile 있으면 그 위). 창 더블클릭 → 탭 복귀. 기본 투명도 90% |
| E7 | 나침반 팝아웃 | 맵 하단 체크박스 → 원형 나침반 창. 기수(heading), 홈 방위 H 마커, N 적색/S 청색. FC 연결 시 자동 표시, DATA 화면 벗어나면 숨김 |
| E8 | Actions 창 | Speed(m/s), Alt(m), Loiter R(m) 숫자 드래그 + Set. Speed: GUIDED/AUTO/RTL/SMART_RTL 가용(`DO_CHANGE_SPEED`), Alt: GUIDED만(현재 목표 재지정), Loiter R: 연결 시(`WP_LOITER_RAD`/`Q_` 무관). 가용=하늘색(0,200,255), 불가=흰색. 전송 성공 시 초록 깜박, 실패 적색. Fly to Coords: 위도/경도/고도 입력 → GUIDED 이동 |
| E9 | Warnings & Limits 창 | Altitude: AGL High/Low ↔ Alt Profile min/max 실시간 동기. Fuel: Absolute-Low ↔ `BATT_LOW_MAH`, RH-Low ↔ `BATT_CRT_MAH` (Set으로 FC 쓰기). Terrain Avoidance: 전체 WP 고도 +N m (Apply → PLAN 갱신 + FC Write 안내). 비가용 항목 회색 |
| E10 | 기체 정보 말풍선 | 맵 기체 옆 박스: 모드, Armed, 고도(AGL), 지상속도, 배터리 V/%, GCS 레이블(GCS+`MAV_GCS_SYSID`/sysid), VSI 막대(±5 m/s). "Info Box" 체크박스 |
| E11 | Land Here + 착륙 마커 | 맵 우클릭 메뉴 "Land Here": 연결+Armed+고도≥2 m일 때만 표시. 클릭 → GUIDED로 해당 지점 이동 후 LAND(QuadPlane이면 QLAND). 마커: 주황 반투명 원+흰 하향 화살표+LAND 라벨, 툴팁 좌표·시각, 항상 1개, SITL Rst 시 제거 |
| E12 | HUD | HUD 투명도 버튼(◐, 저장), Guided 모드 표기 `Guided(Q:0/1)` (`Q_GUIDED_MODE`) |
| E13 | 배터리 설정 패널 | 맵 하단: BATT WARN(V, mAh) / CRIT(V, mAh) 숫자 드래그 → 놓으면 FC 쓰기, FS_LOW_ACT/FS_CRT_ACT 콤보. WARN>CRIT 검사 실패 시 HUD 경고+메시지. 전압%/용량% 표시. Volt Cond/Cap Cond 체크박스로 각 조건 사용 여부 |
| E14 | 남은 비행 | 현재 소모율(mAh/km, mAh/min) 기반 잔여 거리·시간을 맵 하단 라벨에 표시 |
| E15 | 좌표 클립보드 | 맵 우클릭 "Copy Coords" → `lat, lng` 클립보드 |
| E1 | 빠른 명령 아이콘 | 메뉴바 우측: QSTAB, ARM, AUTO, RTL, ARMCHK(0/1 토글), PREFLT(`PREFLIGHT_CALIBRATION` baro/airspeed), REBOOT, FBWA, CIRCLE, TAKEOFF↔LAND(공중이면 LAND), SITL. 위험 명령은 확인창 |
| E16 | 10 Hz 내보내기 | 현재 tlog → 10 Hz CSV(시간, lat, lng, alt, roll, pitch, yaw, groundspeed, airspeed, volt, current, mode) |

## F. PLAN 화면 (3단계)
| ID | 동작 |
|---|---|
| F1 | Mission Alt Profile: PLAN 우하단 차트. WP 고도 + 지형, WP 번호 라벨. 점 드래그로 고도 변경 → 그리드 Alt 동기. 휠 줌/팬. 최고 지형 고도 표시 |
| F2 | Undo/Redo: WP 그리드 변경(추가/삭제/이동/고도) 스냅샷, Ctrl+Z / Ctrl+Y, 차트 우상단 버튼. 최대 50단계 |
| F3 | Alt Warn: Write 시 Alt Warn 값보다 낮은 WP 있으면 "Low alt on WP#X" 경고(원본 기능 확인 후 차트 점선 표시) |
| F4 | Verify Height / Terrain Avoidance: 체크 시 Terrain Avoidance 값 활성, Apply → 모든 WP 고도 +N |

## D. 튜닝 (4단계)
| ID | 동작 |
|---|---|
| D1 | Custom Slider Tuning: 프롭 크기(라디오 5~30") + 중량(kg) → 기본 PID 표(참고 문서 값) 적용, 파라미터별 슬라이더, Write/Revert, PID만 파일 저장/로드 |
| D2 | PID 튜닝 매뉴얼: 7단계 가이드 팝업 + `pid_*_reference.md` 열기 |
| D3 | QP 확장 튜닝: QuadPlane `Q_A_*`/`Q_P_*` 핵심 파라미터 화면, Auto-Link PIDs(롤↔피치 동기), 변경사항 비교 |
| D4 | AutoTune 가이드(Copter): AXES/AGGR 쓰기 → RC 옵션 17 → 단계 안내 |
| D5 | Harmonic Notch 자동: `FFT_FREQ_HOVER`/`FFT_THR_REF` → `INS_HNTCH_*` 계산·적용 |
| D6 | Quick 탭 경고 색상: 항목별 min/max·색 설정 대화상자, `quickview_warnings.xml` |
| D7 | 파라미터 설명 한글화: 파라미터 Desc 번역 테이블 적용 |

## G. 지도·3D·재생 (5단계)
| ID | 동작 |
|---|---|
| G4 | 지도 공급자: VWorld(위성/기본, API 키 필요), NGII(API 키), Esri World Imagery(원본 ArcGIS 확인) |
| G1/G2 | 3D 지도: 원본 `OpenGLtest2` 기반 확장(지형+기체+WP), FPV 시점 토글 |
| G3 | 비행 다시보기: 여러 tlog/BIN 선택 → 3D/2D에서 동시 재생, 기체별 표시 토글, 재생 속도 |

## J. 나머지 (6단계)
| ID | 동작 |
|---|---|
| J1 | 업데이트 확인: 설정 URL의 버전 정보와 비교, HELP에 빌드 정보 |
| J2 | Guided 보조 / J3 VTOL 캘리브레이션 / J6 안정성 수정(messageHigh 30초 쿨다운 등) / J7 보류(용도 불명) |
