# Custom GCS Design System — MASTER

- 상태: **확정 v1** (2026-12-06)
- 적용 범위: Custom GCS(Mission Planner 포크) 전 화면. 화면별 예외는 `design-system/pages/<page>.md` 가 MASTER 를 덮어쓴다.
- 근거: ui-ux-pro-max `--design-system "drone ground control telemetry dark" --density 8 --variance 3 --motion 2`
  → 패턴 "App Shell + Status Strip", 스타일 "Minimalism & Swiss". 색은 사용자 확정 시맨틱 팔레트로 대체, 타이포는 `Dashboard Data`(Fira Code + Fira Sans) 채택.
- 구현 경로: **B → A**. HTML 목업(`design-system/prototypes/`)으로 확정 → WinForms `Custom/` 에 구현(원본 파일은 훅 1줄).

---

## 1. 원칙

1. **지도가 주인공.** 화면의 기본 면적은 지도. 나머지는 상단 상태 바와 지도 위 카드 패널.
2. **한눈에 판단.** 연결·모드·ARM·GPS·배터리는 상단 바에서 0.5초 안에 읽힌다.
3. **색만으로 말하지 않는다.** 모든 상태색에는 글자 또는 아이콘이 함께 붙는다 (색각 이상·야외 직사광 대비).
4. **숫자는 흔들리지 않는다.** 텔레메트리 수치는 고정폭 숫자(tabular nums), 오른쪽 정렬, 자릿수 고정.
5. **위험한 버튼은 한 번 더 확인.** 비행 상태를 바꾸는 명령은 누름 유지(hold) 또는 확인창을 거친다.
6. **야간 운용.** 순백(#FFF) 큰 면적 금지, 밝은 면은 작은 강조에만. 최고 휘도 텍스트는 `text`(#E6EDF3).

---

## 2. 색 토큰

### 2.1 바탕 (Deep Slate)

| 토큰 | 값 | 쓰임 |
|---|---|---|
| `bg` | `#0B0F14` | 앱 바탕, 지도 밖 여백 |
| `surface` | `#111821` | 상단 상태 바, 보조 면 |
| `card` | `#17202B` | 카드 패널 바탕 (불투명) |
| `card-raised` | `#1D2835` | 카드 안 입력칸·버튼 기본 바탕, hover 행 |
| `border` | `#263241` | 1px 테두리, 구분선 |
| `border-strong` | `#34445A` | 포커스 없는 강조 테두리, 버튼 테두리 |

### 2.2 글자

| 토큰 | 값 | 대비 (card 기준) | 쓰임 |
|---|---|---|---|
| `text` | `#E6EDF3` | 13.9:1 | 본문, 수치 |
| `text-muted` | `#94A3B8` | 6.4:1 | 라벨, 단위 |
| `text-faint` | `#64748B` | 3.5:1 | 비활성 글자 (본문 금지, 보조 표시만) |

### 2.3 시맨틱

| 토큰 | 값 | 의미 | 함께 쓰는 단서 |
|---|---|---|---|
| `safe` | `#10B981` 에메랄드 | 정상, 연결됨, GPS 3D Fix 이상, DISARMED 안전 | ● 점 / ✓ / "OK" |
| `warn` | `#F59E0B` 앰버 | 주의, BATT WARN, GPS 약함, 링크 지연 | ▲ / "WARN" |
| `danger` | `#DC2650` 크림슨 | 위험, failsafe, BATT CRIT, 링크 끊김, **ARMED** | ■ / "CRIT", "ARMED" |
| `path` | `#22D3EE` 시안 | 비행 경로, 현재 WP, 선택·포커스, 정보성 강조 | 선 / 링 |
| `path-strong` | `#2563EB` 일렉트릭 블루 | 주 버튼(primary), 활성 탭 (흰 글자 5.2:1) | — |
| `danger-text` | `#FF5C80` | 어두운 바탕 위 **크림슨 글자** 전용 (card 대비 5.6:1) | — |

- `danger`(#DC2650)는 어두운 바탕 위 글자로 쓰면 3.5:1 로 부족하다 → 글자·아이콘은 `danger-text`, 면(배경·막대·배지)은 `danger`.
- 시맨틱 색 위 글자: `safe`/`warn`/`path` 위는 `#0B0F14`, `danger`/`path-strong` 위는 `#FFFFFF`.
- 옅은 배경(배지·행 강조): 시맨틱 색 14% 불투명 (`rgba(…, .14)`) + 같은 색 1px 테두리 40%.
- **ARMED 는 danger.** 프로펠러가 돌 수 있는 상태 = 사람에게 위험. DISARMED 는 safe.

### 2.4 HUD 전용

| 토큰 | 값 | 쓰임 |
|---|---|---|
| `hud-sky-top` / `hud-sky-bottom` | `#1B3352` / `#2C5179` | 하늘 (채도 낮춘 남색, 야간 눈부심 방지) |
| `hud-ground-top` / `hud-ground-bottom` | `#4A3A24` / `#2E2416` | 땅 |
| `hud-line` | `#E6EDF3` | 피치 사다리, 수평선, 눈금 |
| `hud-symbol` | `#F59E0B` | 기체 심볼(W), 목표 버그 |
| `hud-tape` | `rgba(11,15,20,.72)` | 속도/고도 테이프 바탕 |

---

## 3. 타이포그래피

- 글꼴: **Fira Sans**(라벨·본문·제목) + **Fira Code**(모든 수치·좌표·로그). 둘 다 SIL OFL 1.1 → 앱에 TTF 동봉 가능 (`OFL.txt` 함께 배포).
- WinForms: `PrivateFontCollection` 으로 TTF 로드. 로드 실패 시 Segoe UI / Consolas 로 대체.
- 수치는 항상 `font-variant-numeric: tabular-nums` (Fira Code 는 기본 고정폭).
- 한글은 Fira 에 없으므로 폴백: **Malgun Gothic**(WinForms) / `"Malgun Gothic", "Apple SD Gothic Neo", sans-serif`(HTML).

| 이름 | 글꼴 | 크기/굵기 | 쓰임 |
|---|---|---|---|
| `display` | Fira Code | 28 / 600 | HUD 고도·속도 박스, 큰 수치 |
| `metric` | Fira Code | 20 / 500 | Quick 카드 수치 |
| `metric-sm` | Fira Code | 14 / 500 | 상태 바 수치, 표 |
| `title` | Fira Sans | 13 / 600, 대문자 + 자간 .06em | 카드 제목 |
| `body` | Fira Sans | 13 / 400 | 본문, 버튼 |
| `label` | Fira Sans | 11 / 500, 대문자 + 자간 .04em | 수치 라벨, 단위 |
| `mono-sm` | Fira Code | 12 / 400 | 메시지 로그, 좌표 |

- 최소 글자 크기 11px (라벨만). 본문 13px 이상.
- 수치 자릿수 고정: 고도 `0000.0`, 속도 `00.0`, 방위 `000°`, 좌표 소수 7자리.

---

## 4. 간격·모양

- 간격 단위: **4 / 8 / 12 / 16 px** (그 밖의 값 금지, 큰 간격은 16 의 배수).
  - 카드 안 여백 12, 카드 사이 8, 카드와 화면 가장자리 12, 상태 바 항목 사이 16.
- 모서리: 카드 **6px**, 버튼·입력 **4px**, 배지 **999px**(알약).
- 테두리: 1px `border`. 그림자는 카드에만 `0 4px 16px rgba(0,0,0,.35)` (WinForms 에서는 생략 가능).
- 아이콘: 선 아이콘 16/20px, 선 굵기 1.5px (Lucide 계열). 이모지 금지.
- 최소 클릭 영역 32×32px (마우스 전용 데스크톱 기준), 위험 버튼은 40px 높이.

---

## 5. 레이아웃 (DATA 화면)

```
┌──────────────────────────── 상태 바 44px (surface) ─────────────────────────────┐
│ GCS │● LINK 98% │ FBWA ▾ │ DISARMED │ GPS 3D 14 │ BAT 12.4V 78% │ 00:12:31 │ DATA PLAN … │
├───────────────────────────────────────────────────────────────────────────────┤
│ ┌ HUD ─────────┐                     지도 (풀스크린 캔버스)        ┌ ACTIONS ────┐ │
│ │ 인공수평선     │                                                │ TAKEOFF RTL │ │
│ └──────────────┘          경로(시안) · WP · 기체 · 홈            │ LAND  모드…  │ │
│ ┌ TELEMETRY ───┐                                                 └────────────┘ │
│ │ ALT GS VS …  │                                                 ┌ FLIGHT PLAN ┐ │
│ └──────────────┘                                                 │ WP 목록      │ │
│                                                                  └────────────┘ │
│ ┌ MESSAGES (접힘 가능, 하단) ───────────────────────────────────────────────────┐ │
└───────────────────────────────────────────────────────────────────────────────┘
```

- 왼쪽 열 폭 320px, 오른쪽 열 폭 300px. 지도 위에 떠 있고 화면 가장자리에서 12px.
- **카드 독립성:** 각 카드는 자기 상태(접힘/펼침, 위치)만 가진다. 다른 카드에 의존하지 않으므로 나중에 별도 오버레이 창(`FloatingPanel`)으로 그대로 옮길 수 있다.
- 카드 접기: 제목 줄 클릭 또는 ▾ 버튼. 접힌 카드는 제목 줄(36px)만 남는다. 상태는 설정에 저장 (`Custom_Card_<id>_Collapsed`).
- 열 전체 숨기기: 상태 바 오른쪽 `◧` / `◨` 토글 → 지도 100%.

---

## 6. 컴포넌트

### 6.1 상태 바 (Status Bar)
- 높이 44, 바탕 `surface`, 아래 1px `border`.
- 항목 = 라벨(label) + 값(metric-sm) + 상태 점. 각 항목은 클릭 시 해당 상세(연결 설정, 모드 선택, GPS 상세, 배터리 탭)로 이동.
- 연결 끊김: 연결 항목 `danger` 배경 + "LINK LOST n s" 카운트, 나머지 값은 `text-faint` 로 바래고 마지막 값 유지.

### 6.2 카드 (Card)
- `card` 바탕, 1px `border`, 6px 모서리, 안 여백 12.
- 제목 줄: `title` 글꼴 + 오른쪽에 보조 정보/접기 버튼. 제목 줄 아래 1px `border` 구분선.

### 6.3 버튼

| 종류 | 기본 | Hover | Active(눌림) | Focus | Disabled |
|---|---|---|---|---|---|
| `secondary` | `card-raised` 바탕, `border-strong` 테두리, `text` | 바탕 +6% 밝게, 테두리 `text-muted` | 바탕 −4%, 1px 아래로 | 2px `path` 링 (바깥 2px) | 바탕 `card`, 글자 `text-faint`, 커서 금지, 툴팁에 **이유** |
| `primary` | `path-strong` 바탕, 흰 글자 | +8% 밝게 | −8% | 2px `path` 링 | 위와 같음 |
| `critical` | 시맨틱 색 14% 바탕 + 1px 시맨틱 테두리 + 시맨틱 글자 | 바탕 24% | 채워지는 진행 막대(hold) | 2px 링 | 위와 같음 |

- 전환 시간 150ms (색), 누름 피드백 0ms 아님 → 80ms.
- **Disabled 는 숨기지 않는다.** 왜 못 누르는지 툴팁/부제로 표시 (예: "연결 필요", "ARM 상태 필요").

### 6.4 위험 명령 (Takeoff · Land · RTL · ARM/DISARM · 모드 변경)
- 버튼 높이 40, 아이콘 + 글자 + 단축 설명.
- 실행 방식: **누름 유지 1.0초**(버튼 안에 진행 막대가 채워짐) → 실행. 중간에 떼면 취소.
  - 마우스를 쓸 수 없는 경우(키보드) Enter → 확인창.
- 실행 후 상태: `pending`(진행 막대 점멸 + "전송 중") → `ack OK`(safe 테두리 1초) / `NACK·timeout`(danger 테두리 + 사유).
- 현재 상태와 같은 명령(이미 RTL 인데 RTL)은 `active` 표시(채운 배경)로 구분.
- 색: Takeoff `safe`, Land `warn`, RTL `path`, ARM `danger`, DISARM `safe`.

### 6.5 배지 (Badge)
- 알약 모양, `label` 글꼴, 옅은 시맨틱 배경 + 시맨틱 테두리/글자. 반드시 글자 포함.

### 6.6 HUD
- 인공수평선 + 피치 사다리(10° 간격, 5° 짧은 선) + 롤 눈금(10/20/30/45/60°).
- 좌: 속도 테이프, 우: 고도 테이프, 위: 방위 테이프. 현재 값 박스는 `display` 글꼴, 고정폭.
- 기체 심볼 `hud-symbol`. 목표값(속도/고도/방위 목표)은 시안 버그(▸).
- HUD 위 상태 문구: 모드(좌상), ARM(우상, 색+글자), 경고는 가운데 `danger` 박스 + 글자.
- 큰 면적은 채도 낮은 하늘/땅 색 → 야간 눈부심 최소화.

### 6.7 텔레메트리 그리드 (Quick)
- **MP Quick 과 같은 선택 방식:** 칸을 더블클릭(키보드 Enter)하면 "Display this" 창에서 `CurrentState` 항목을 골라 그 칸에 표시한다. 검색칸으로 항목 이름·설명을 거른다. 선택은 칸별로 저장(`Custom_Tele_Fields`).
- 칸 수: 카드 제목 줄의 `3×3` 버튼으로 2×2 / 3×2 / 3×3 / 3×4 / 2×4 순환 (MP Quick 의 열·행 설정). 저장 `Custom_Tele_Grid`.
- 라벨은 MP 항목 이름 그대로(`alt`, `groundspeed`, `battery_voltage` …, Fira Code 10px). 잘리면 툴팁에 전체 이름 + 한글 설명.
- 2열 또는 3열. 칸 = 라벨(label, muted) 위 + 수치(metric) 아래 + 단위(label) 수치 오른쪽.
- 경고 범위의 값은 수치 색만 바꾸지 않고 칸 왼쪽 2px 시맨틱 막대 + 작은 ▲ 표시.

### 6.7b Actions 명령 행 (MP Actions 탭 구성)
- 위: 위험 명령 hold 버튼 4개 (ARM/DISARM · TAKEOFF · LAND · RTL, §6.4).
- 아래: **[드롭다운 / 숫자 입력] + [실행 버튼]** 행. 왼쪽 칸은 가변, 버튼 칸 108px.

| 행 | 왼쪽 | 버튼 | 전송 |
|---|---|---|---|
| Set Mode | 비행 모드 드롭다운 (펌웨어 모드 목록, 현재 모드 선택된 상태) | `Set Mode` | `setMode` |
| Set WP | WP 드롭다운 (`01 WAYPOINT` 형식, 현재 WP 선택) | `Set WP` | `setWPCurrent` |
| Do Action | MP `actions` 목록 20개 | `Do Action` | MP `BUTactiondo` 와 같은 명령 |
| Change Speed | 숫자 스테퍼 ±1, m/s | `Change Speed` | `DO_CHANGE_SPEED` |
| Change Alt | 숫자 스테퍼 ±5, m (표시 단위) | `Change Alt` | GUIDED 고도 변경 |
| Set Loiter Rad | 숫자 스테퍼 ±10, m | `Set Loiter Rad` | `WP_LOITER_RAD` 파라미터 |

- 모든 행은 확인창을 거친다. 확인창에 **현재값 → 새 값**, 비행 중이면 ▲ 경고 문구.
- 되돌릴 수 없는 Do Action(`Preflight_Reboot_Shutdown`, `Parachute_Release`, `Engine_Stop`, `Terminate_Flight`, `Format_SD_Card`)은 확인창에 ■ `danger-text` 경고, 확인 버튼은 primary 가 아닌 secondary.
- 스테퍼: [− 숫자 단위 +], 숫자 Fira Code 오른쪽 정렬, 포커스 시 휠로 증감, 범위 밖 값은 최소/최대로 맞춤.
- 연결 전·링크 끊김: 드롭다운·스테퍼·버튼 모두 Disabled(§6.3) + 툴팁에 이유.

### 6.8 메시지 로그
- `mono-sm`. 행 앞에 심각도 배지(INFO/WARN/CRIT). 최신이 위. 접힘 상태에서는 최신 1줄만 보인다.

---

### 6.9 지도 위 미션 표시 (MP `WPOverlay` 형식, 색만 교체)
| 요소 | MP 원래 | 이 디자인 |
|---|---|---|
| 경로 (WP 사이) | 노랑 실선 4px | `path` 시안 실선 4px |
| 홈 경로 (홈→첫 WP, 마지막 WP→홈) | 노랑 점선 2px | `path` 시안 점선 2px (8/6) |
| WP 마커 | 초록 핀 + 번호 | 핀 모양 유지, 바탕 `bg` + 2px `path` 테두리 + 번호(Fira Code). 현재 WP 는 `path` 로 채움, 선택 WP 는 테두리 3.5px |
| WP 반경 원 | 초록 원 | `path` 1px 점선, 55% |
| Loiter 반경 원 | 하늘색 원 | `path-strong` 1.5px + 8% 채움 |
| 고도 라벨 | — | 핀 오른쪽 위 `text-muted` Fira Code 11px `60 m` |
| 비행 궤적 | 빨강 | `text` 2px 55% (경로와 구분) |
| 지오펜스 | 빨강/분홍 | `warn` 점선 |

## 7. 움직임
- 색·테두리 전환 150ms ease-out. 카드 접기 180ms (높이 대신 내용 페이드 + 높이 즉시 — WinForms 이식 고려).
- 깜박임은 **위험(danger)에만**, 1Hz, 밝기 차이 작게. `prefers-reduced-motion`(HTML) / 설정 `Custom_ReduceMotion`(WinForms) 시 깜박임 대신 고정 강조.

## 8. 접근성 체크리스트
- [ ] 글자 대비 4.5:1 이상 (`text-faint` 는 본문 금지)
- [ ] 모든 상태색에 글자/아이콘 동반
- [ ] 키보드 포커스 링 표시 (2px `path`)
- [ ] 위험 명령은 hold 또는 확인창
- [ ] Disabled 버튼은 이유 표시
- [ ] 수치 tabular-nums, 자릿수 고정 (값 바뀔 때 흔들림 없음)

## 9. WinForms 이식 메모 (A 단계)
- 토큰은 `Custom/Design/Tokens.cs` 한 곳에 (`static readonly Color`, `Font`). 화면 코드에 hex 직접 쓰기 금지.
- `ThemeManager` 덮어쓰기 대응: 기존 `StyleLock` 사용.
- 카드 = `Custom/Design/CardPanel.cs` (OwnerDraw: 둥근 모서리 6px, 1px 테두리, 제목 줄, 접기). 카드는 독립 `Control` 이라 `FloatingPanel` 에 그대로 넣을 수 있다.
- 지도 위 카드: 불투명 카드(기본). 반투명이 꼭 필요하면 카드를 소유 창(`Form`, `Opacity`) 으로 옮긴다.
- hold 버튼 = `Custom/Design/HoldButton.cs` (Timer 로 진행률 그림).
- 글꼴: `Custom/Design/Fonts/` 에 FiraSans-*.ttf, FiraCode-*.ttf + OFL.txt, 빌드 출력으로 복사.
