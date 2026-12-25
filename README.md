# MemUp

(옛 이름: MemNow · Formerly MemNow)

**메모리 정보 · 정리 · 누수 감지 · 제한 · 프리셋** + CLI.
**Memory info, cleanup, leak detection, limits and presets for Windows** + a CLI.

**[🌐 웹사이트 · Website](https://kgy9948.github.io/MemUp/)** · [다운로드 · Download](../../releases/latest)

## 기능
- 사용량 구성: 사용 중 · 수정됨 · 대기(캐시) · 여유 · 압축됨 · 커밋 · 커널, 최근 10분 그래프
- RAM 모듈: 슬롯 위치 · 용량 · 종류(DDR4/DDR5…) · 정격/실제 속도(XMP · EXPO 안내) · 제조사 · 제품명 · 전압 · 빈 슬롯 · 채널
- 프로세스: 작업 관리자와 같은 '개인 작업 집합' + 커밋 + 작업 집합, 앱별 묶기 · 검색 · 작업 집합 비우기 · 메모리 우선순위 · 끝내기
- 누수 감지: 10초마다 기록해 꾸준히 늘기만 하는 앱(분당 증가량 · 직선 적합도) 표시
- 전후 사진 · 앱마다 하루 곡선 · 한 줄 이유: 두 순간 사이에 어떤 앱이 왜 늘었는지 (5분에 한 번 적는 기록은 이 PC 에만 14일, 끌 수 있음)
- 누수 예보: 하루 기록에서 가장 낮을 때의 커밋까지 계속 오르는 앱과, 이대로 두면 어떻게 될지 (추정, 근거와 함께)
- 앱 예산: 앱 하나가 정한 만큼을 넘으면 알림 · 원하면 작업 집합 비우기나 우선순위 낮추기 (쓰는 창 · 소리 내는 앱은 건드리지 않고, 낮춘 것은 되돌림)
- 제한 규칙: 작업 집합 상한(부드럽게) · 커밋 하드 상한(Job Object) · 메모리 우선순위 낮춤 — 새로 뜨는 프로세스에도 자동 적용
- 정리: 가볍게 · 대기 메모리 비우기 · 모두 정리(작업 집합 · 수정된 메모리 · 대기 · 같은 페이지 합치기)
- 자동 정리 프리셋: 끔 · 최적(기본) · 효율 · 극한 — 창을 닫아도 알림 영역에서 계속
- 정리 기록 · 자동 정리 제외 앱 · 페이지 파일 정보 · 프로세스 목록 CSV 저장
- 알림 영역 아이콘에 메모리 사용률(%) 표시
- 실험실 (기본 꺼짐): 유휴 정리 · 전체 화면 정리 · 누수 앱 자동 조치 · 가득 참 예측 · 최소화 앱 비우기 · 페이징 경고 · 쉬는 창 잠재우기 (Windows 11) · 게임 앞 준비
- 실험실 › 시스템 튜닝 (경고 · 원래 값 백업 · 정확히 되돌리기): 커널 메모리 고정 · Edge 미리 실행 끄기 · 백그라운드 앱 끄기 (`memup labs revert` 로 모두 되돌림, 제거할 때도 자동)
- 메모리 경고: 사용률이 기준(80 ~ 95%)을 넘거나 커밋이 한도의 90% 에 가까우면 가장 많이 쓰는 앱과 함께 알림 (관리자 권한 필요 없음)
- 첫 실행 설정 마법사: 화면 · 언어 → 시작 · 알림 영역 → 메모리 → 실험실 → 요약 (모두 건너뛰기 가능, 키보드로 조작, 설정 › '처음 설정 다시')
- 심플 다크 / 심플 라이트(시스템 따름), 한국어 / English, 자체 자동 업데이트
- 설정 › 정보: 버그 리포트(개인정보를 가린 로그 ZIP + 요약이 채워진 메일) · 이메일 · X · 후원

## CLI
```
memup status
memup modules
memup top [--n 20] [--all]
memup clean [--light|--standby|--all]      (관리자)
memup trim <이름|PID>
memup leaks [--watch 300]
memup limit list | add <exe> <MB> [--hard|--low] | remove <exe>
memup alert status|on|off|90|check
memup history [--n 20]
memup exclude list | add <exe> | remove <exe>
memup export <파일.csv>
memup photo take [--note <이름>] | list | compare [번호] [번호] | remove <번호>
memup why [앱]
memup day <앱> [--days 1-14]
memup forecast
memup budget list | add <exe> <MB> [--trim|--low] | remove <exe>
memup pagefile
memup labs revert
memup autostart status | off | normal | admin-quiet | admin-notify | admin-uac [--delay 0-300] [--window] [--protected-copy]
공통: --json  -q  -y
```

![프로세스와 앱의 하루 곡선 · Processes with the day of one app](docs/img/day-light.png)

## 앱 성격
| 항목 | MemUp |
|---|---|
| 관리자 권한 | O (필수) |
| 자동 실행 | O (로그인하면: 일반 · 관리자 조용히 · 관리자 + 알림 · UAC) |
| NowDock 실행 버튼 | O |
| NowDock 관리 · 업데이트 | O · O |
| 앱 자체 자동 업데이트 | O |
| 추가 테마 · 클로드 에디션 | O · O |
| CLI | O |

## 빌드
.NET SDK 6 이상: `dotnet build -c Release` → `bin\Release\MemUp.exe` (.NET Framework 4.8, 런타임 설치 불필요).
공용 코드 `src\Kit` 는 NowKit(NAMU.LABS 공용 UI · 업데이트 · CLI)에서 옵니다.

## English
New in 1.9.0: snapshots to compare before and after, a curve of the day for each app with the reason in one line, app budgets, and a leak outlook (an estimate, shown with its data). In Labs: suspend idle apps (Windows 11) and get ready for a game.

MemUp shows where your RAM goes (in use, modified, standby, free, compressed, commit), reads your RAM modules (slot, size, type, rated vs. actual speed, maker, part number, empty slots), lists processes by private working set like Task Manager, flags apps whose memory keeps growing, applies per-app caps or memory priority, cleans standby/modified memory and working sets manually or with presets, warns when RAM or commit runs high, shows usage on the tray icon, keeps a cleanup history, lets you exclude apps from auto clean, shows page file usage and exports the process list as CSV. A first-run setup wizard (look & language, startup & tray, memory, Labs, summary — every step skippable, keyboard friendly, reopen from Settings) walks you through the main options. Labs (off by default): idle cleanup, fullscreen cleanup, auto-handling of leaking apps, a full-memory forecast, emptying minimized apps and a paging warning, plus system tuning (pin kernel memory, stop Edge preloading, turn off background apps) with a warning, an exact backup of the original values and Revert all. Windows 10/11, ~0.3 MB.

Themes: Auto, Simple light/dark, Light Plus / Dark Plus with palettes you can make and share, and Claude Edition light/dark with its own layout.

MIT License · NAMU.LABS
