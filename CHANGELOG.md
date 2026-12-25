# Changelog

## 1.9.1 (2026-12-25) — 창 크기와 업데이트 고침 · Window size and update fixes
- MemUp 창을 최대화하거나 최소화했다가 되돌릴 때마다 조금씩 길어져 아래쪽이 화면 밖으로 나가던 문제를 고쳤습니다
- 앱 안에서 업데이트하면 지금 쓰는 MemUp 이 그 자리에서 바뀝니다. 모든 사용자용으로 폴더를 직접 골라 설치했을 때 사용자 폴더에 하나 더 깔리고 쓰던 것은 옛 버전으로 남던 문제를 고쳤습니다

---
- The MemUp window no longer gets taller every time it comes back from maximised or minimised, which pushed its lower part off the screen
- Updating from inside the app now replaces the MemUp you use. If it was installed for all users in a folder of your choice, a second copy went into your user folder and the one in use stayed old

## 1.9.0 (2026-12-25) — 왜 늘었는지 보이는 메모리 · See why memory grew
- **전후 사진** (프로세스 › 사진 찍기 · 전후 비교): 지금 모습을 남겨 두고, 앱을 켜거나 쓴 뒤와 비교합니다. 어떤 앱이 얼마나 늘고 줄었는지, 새로 켜졌는지, 프로세스가 늘었는지가 나옵니다. 이름을 붙일 수 있고 30장까지 보관합니다
- **앱마다 하루 곡선** (프로세스 아래쪽): 고른 앱의 오늘을 0시부터 24시까지 그리고, 어제는 옅은 선으로 겹칩니다. 5분에 한 번만 적고, 이 PC 에만 14일 동안 둡니다. 설정 › 하루 기록 에서 끄거나 지울 수 있습니다
- **한 줄 이유** (한눈에 · 프로세스): "1시간 전보다 540 MB 늘었습니다. 프로세스가 20개에서 24개로 늘어난 만큼입니다" 처럼 왜 늘고 줄었는지 알려 줍니다
- **앱 예산** (제한): 앱 하나가 이만큼까지만 쓰면 좋겠다고 정해 두면 넘었을 때 알려 줍니다. 원하면 작업 집합을 비우거나 메모리 우선순위를 낮춥니다. 지금 쓰는 창이거나 소리를 내는 동안에는 건드리지 않습니다. 평소 쓰는 만큼에 맞춰 예산을 골라 주는 버튼도 있습니다
- **누수 예보** (누수 감지 › 예보): 하루 기록에서 가장 낮을 때의 커밋까지 계속 오르는 앱을 찾아, 하루 뒤 얼마쯤일지와 커밋 한도까지 얼마나 남았는지를 근거와 함께 보여 줍니다. 추정이라 빗나갈 수 있습니다
- **MemUp 이 앱에 한 일** (제한): 언제 어떤 앱에 무엇을 했는지 보이고, 메모리 우선순위를 낮춘 것은 바로 되돌립니다. MemUp 이 갑자기 꺼졌으면 다음에 켤 때 되돌립니다
- 실험실 **쉬는 창 잠재우기** (Windows 11): 오래 쓰지 않고 최소화해 둔 앱을 살펴본 뒤, 고른 앱만 멈추고 RAM 에서 내립니다. MemUp 이 끝나거나 강제로 꺼져도 Windows 가 바로 깨웁니다. 재운 동안 그 앱의 알림 · 내려받기 · 음악은 멈춥니다
- 실험실 **게임 앞 준비**: 게임에 남겨 둘 메모리에 모자란 만큼만 다른 앱을 RAM 에서 내리고, 게임이 끝나면 되돌립니다
- 프로세스 목록이 새로 고쳐져도 고른 줄이 풀리지 않고, 많이 쓰는 순서가 흐트러지지 않습니다
- 명령줄: `memup photo` · `why` · `day` · `forecast` · `budget`

---
- **Before and after** (Processes › Take a snapshot, Before and after): save how things are now and compare after opening or using apps. See which apps grew or shrank, which are new and which have more processes. Snapshots can be named; 30 are kept
- **The day of each app** (bottom of Processes): the selected app from 0:00 to 24:00, with yesterday as a faint line. One sample every 5 minutes, kept only on this PC for 14 days. Switch it off or delete it in Settings › Day record
- **The reason in one line** (Overview, Processes): for example "540 MB more than 1 h ago. It went from 20 to 24 processes"
- **App budgets** (Limits): decide how much one app should use at most and be told when it goes over. If you like, its working set is emptied or its memory priority lowered, but never while it is the window in use or playing sound. A button works out a budget from its usual use
- **Leak outlook** (Leak detection › Outlook): finds apps in the day record whose commit keeps rising even at its lowest, and shows the likely size in a day and the time left to the commit limit, with the data behind it. It is an estimate and can be wrong
- **What MemUp did to apps** (Limits): what was done to which app and when. A lowered memory priority can be undone at once; if MemUp was cut off, it is undone at the next start
- Labs, **Suspend idle apps** (Windows 11): looks for minimised apps you have not used for a while, then stops only the ones you tick and moves them out of RAM. Windows wakes them at once if MemUp closes or is killed. Their notifications, downloads and music stop meanwhile
- Labs, **Get ready for a game**: moves other apps out of RAM only as far as the memory you want to leave is short, and puts them back when the game ends
- When the process list refreshes, the selected row stays selected and the biggest-first order is kept
- Command line: `memup photo`, `why`, `day`, `forecast`, `budget`

## 1.8.0 (2026-12-25) — 새 이름 MemUp (옛 이름 MemNow) · New name: MemUp (formerly MemNow)
- **이름이 MemUp 으로 바뀌었습니다** (옛 이름 MemNow). 설정과 기록은 그대로 이어집니다. 업데이트하면 바로 가기 이름도 함께 바뀝니다. 명령줄 이름은 `memup` 이고, `memnow` 도 계속 됩니다
- 새 아이콘과 새 시작 애니메이션, 새 포인트 색
- **업데이트한 뒤 다시 켜기** (설정 › 업데이트): 끄면 새 버전으로 바꾸기만 하고 앱을 다시 열지 않습니다
- Windows 와 함께 시작에서 관리자 권한으로 켜는 방법들은 아직 여러 PC 에서 확인하는 중이라 **(시험 중)** 이라고 적었습니다

---
- **The app is now called MemUp** (formerly MemNow). Your settings and records carry over, and the shortcuts are renamed when you update. The command is now `memup`; `memnow` keeps working
- New icon, new startup animation and a new accent colour
- **Reopen after updating** (Settings › Updates): when off, it only installs the new version and does not open the app again
- In Start with Windows, the choices that start with administrator rights are marked **(testing)**: they are still being checked on more PCs

## 1.7.0 (2026-12-24) — Windows 와 함께 켜기 · Start with Windows
- **로그인할 때 저절로 켜기** (설정 맨 위 › Windows 와 함께 시작): 일반 실행 · 관리자 권한으로 조용히 · 관리자 권한 + 알림 · 켤 때마다 확인 창 가운데 고릅니다. 관리자 권한으로 켜면 자동 정리 프리셋과 제한 규칙이 로그인하자마자 돕니다
- 0 – 300초 기다렸다가 켜기, 창 없이 알림 영역으로만 켜기
- **안전장치**: 관리자 권한으로 저절로 켜지는 파일은 다른 프로그램이 바꿀 수 없는 곳에 있어야만 등록됩니다. 앱이 그런 폴더에 없으면 Program Files 아래 관리자만 쓸 수 있는 폴더에 복사본을 두고, 실행하기 전 환경 변수도 깨끗이 비웁니다
- **업데이트 확인 강화**: 받은 파일이 릴리스에 적힌 SHA-256 과 다르면 지우고 설치하지 않습니다. 관리자 권한일 때는 관리자만 쓸 수 있는 폴더에 받습니다
- 또 켜면 알림 영역에 숨어 있던 창이 나옵니다. 관리자 권한일 때 연 웹 주소는 보통 권한의 브라우저로 열립니다
- 명령줄 `memnow autostart status | off | normal | admin-quiet | admin-notify | admin-uac` (`--delay`, `--window`, `--protected-copy`, `--json`)
- 제거하면 자동 실행 작업과 복사본도 함께 지워집니다

---
- **Start when you sign in** (top of Settings › Start with Windows): normally, silently as administrator, as administrator with a notification, or with the prompt every time. As administrator, cleanup presets and limits work from the moment you sign in
- Wait 0 – 300 seconds first, and start only in the notification area
- **Safety**: a file is only registered to start with administrator rights if other programs cannot change it. If the app is not in such a folder, a copy is kept in an administrator-only folder under Program Files, and it starts with a clean set of environment variables
- **Stricter updates**: a download that does not match the SHA-256 of the release is deleted, not installed. With administrator rights, downloads go to an administrator-only folder
- Starting the app again brings back the window hidden in the notification area. Web links opened with administrator rights use a normal browser
- Command line: `memnow autostart status | off | normal | admin-quiet | admin-notify | admin-uac` (`--delay`, `--window`, `--protected-copy`, `--json`)
- Uninstalling removes the start-up task and the copy too

## 1.6.0 (2026-12-24) — 새 테마 네 가지 · Four new themes
- **라이트 플러스 · 다크 플러스**: 미리 만든 색 묶음을 고르거나 색 · 모서리 · 간격을 바꿔 나만의 팔레트로 저장하고, 코드로 주고받을 수 있습니다 (설정 › 화면)
- **클로드 에디션 라이트 · 다크**: 메뉴가 왼쪽 여백의 책갈피로 바뀌고, 메모리 정리 버튼은 화면 아래에 늘 떠 있습니다
- 비어 있던 왼쪽 메뉴 아이콘을 채웠습니다
- 키보드로 버튼 · 목록 상자 · 슬라이더를 모두 다룰 수 있습니다
- 기본 테마는 그대로 자동(심플 라이트 · 심플 다크)입니다

---
- **Light Plus and Dark Plus**: pick a ready-made palette, or change colours, corners and spacing, save your own and share it as a code (Settings › Display)
- **Claude Edition light and dark**: the menu becomes bookmarks in the margin, and the memory clean-up buttons stay at the bottom of the page
- The side menu now has its icons, which were missing
- Buttons, drop-down lists and sliders all work from the keyboard
- The default stays Auto (Simple light / Simple dark)

## 1.5.0 (2026-12-22) — 부팅 애니메이션 · Startup animation
- **앱을 켤 때 짧은 부팅 애니메이션**: 램이 꽂히고 칩에 불이 들어옵니다. 이어서 로고 자리에서 원이 열리며 바로 앱 화면이 나옵니다 (약 1.5초)
- **끄기**: 설정 › 화면 의 부팅 애니메이션 항목. 클릭하거나 키를 누르면 그때만 건너뜁니다. Windows 의 애니메이션 효과를 꺼 두었으면 나오지 않습니다

---
- **A short startup animation**: the memory stick slots in and its chip lights up, then a circle opens from the logo onto the app (about 1.5 s)
- **Turn it off** with the startup animation switch in Settings › Display. Click or press a key to skip it once. It does not play when animation effects are off in Windows

## 1.4.0 (2026-12-22) — 앱 안에서 업데이트 · In-app updates
- **MemNow 업데이트 창**: 새 버전 확인 → 달라진 점 → 받기 → 설치 → 다시 열기까지 브라우저를 열지 않고 앱 안에서 끝납니다. MemNow 에 맞는 안내가 나오고, '끝낼 때 설치' 와 '이 버전 건너뛰기' 를 고를 수 있습니다
- 설치 권한 요청을 취소하면 앱을 끄지 않고 지금 버전을 그대로 씁니다

---
- **MemNow update window**: check, read what changed, download, install and reopen without leaving the app or opening a browser. It shows guidance written for MemNow, plus "Install on exit" and "Skip this version"
- Cancelling the administrator prompt now leaves the app running on the current version

## 1.3.1 (2026-12-22) — 깜빡임 · 끊김 고침 · Flicker fixes
- **페이지를 바꿀 때 깜빡이던 것 고침**: 예전에는 덜 그려진 화면이 최대 0.1초 동안 조각조각 보였습니다. 이제 다 그린 뒤 한 번에 바뀝니다
- **창이 사라졌다 나타나지 않음**: 테마 · 언어 · 모니터 배율이 바뀔 때 새 창을 다 그린 뒤 바꿔 끼웁니다. 알림 영역에 있거나 최소화한 창은 저절로 튀어나오지 않고, 다른 프로그램(게임)을 쓰는 중이면 포커스를 가져오지 않으며, 최대화한 창은 그대로 최대화됩니다
- 게임 전체 화면 전환처럼 배율이 잠깐 바뀔 때 여러 번 다시 그리지 않음 · 같은 페이지를 다시 그려도 보던 자리 유지
- **알림 영역 아이콘이 없어졌다 생기지 않음**: 탐색기가 다시 시작되거나 화면 배율이 바뀌어도 아이콘을 다시 넣고 (관리자 권한으로 켠 경우 포함), 끝낼 때 남는 유령 아이콘을 지웁니다
- 창을 열고 닫을 때마다 알림 영역 아이콘을 껐다 켜던 것을 없앰 — '알림 영역에서 계속' 이 켜져 있으면 늘 보입니다

---
- **No more flicker when switching pages**: half-drawn pages used to show for up to 0.1 s; the new page now appears all at once
- **The window no longer vanishes and comes back** when the theme, language or monitor scale changes. Hidden or minimized windows stay put, focus is not taken from the app or game you are using, and maximized windows stay maximized
- Brief scale changes (a game going full screen) no longer redraw the window several times; refreshing a page keeps your scroll position
- **The notification area icon stays**: it is put back when Explorer restarts or the scale changes (also when running as administrator), and no ghost icon is left after exit
- The icon is no longer toggled each time the window opens or closes; it stays visible while 'keep running in the notification area' is on

## 1.3.0 (2026-12-18) — 첫 실행 설정 마법사 · First-run setup
- 새 기능: 처음 켤 때 설정 마법사 — ① 화면 · 언어 (테마 자동 / 심플 라이트 / 심플 다크, 언어 자동 / 한국어 / English) → ② 시작 · 알림 영역 (창을 닫으면 알림 영역에서 계속, 사용률 아이콘, 업데이트 자동 확인 · 자동 설치) → ③ 메모리 (자동 정리 프리셋, 메모리 경고 · 기준, 자동 정리 제외 앱) → ④ 실험실 (실험 기능 · 시스템 튜닝을 켤 수 있음, 시스템을 바꾸는 것은 원래 경고 창을 그대로 거침) → ⑤ 고른 설정 요약
- 모든 단계 건너뛰기 가능, 기본값은 지금 설정 그대로 (아무것도 고르지 않으면 동작이 바뀌지 않음). 중간에 닫아도 다시 뜨지 않고, 이미 쓰던 사람은 업데이트 뒤에 뜨지 않음
- 설정 › 처음 설정 › '처음 설정 다시' 로 언제든 다시 열기
- 키보드로 조작: ↑↓ · Tab 고르기, ←→ 값 바꾸기, Space 켜기/끄기, Enter 다음, PageUp / PageDown 이전 · 다음, Esc 건너뛰기
---
- New: a setup wizard on first launch — ① look & language (theme Auto / Simple light / Simple dark, language Auto / 한국어 / English) → ② startup & tray (keep running in the tray when closed, usage icon, automatic update check / install) → ③ memory (auto-cleanup preset, memory alert and threshold, auto clean exclusions) → ④ Labs (turn on Labs features and system tuning; anything that changes Windows still goes through its usual warning) → ⑤ a summary of your choices
- Every step can be skipped and the defaults are your current settings (choosing nothing changes nothing). Closing it early counts as seen, and existing users don't get it after updating
- Open it again any time with Settings › First-run setup › 'Run setup again'
- Keyboard: ↑↓ / Tab select, ←→ change, Space on/off, Enter next, PageUp / PageDown back / next, Esc skip

## 1.2.1 (2026-12-18) — 업데이트 확인 · Update check
- 업데이트 확인이 사이트의 releases.json 을 먼저 읽어 GitHub 요청 한도(403)에 덜 걸립니다 (3시간 이내 정보는 그대로 쓰고, 아니면 GitHub 에 물어봄).
---
- Update checks read the site's releases.json first, so they hit GitHub's rate limit (403) less often (data under 3 hours old is used as is, otherwise GitHub is asked).

## 1.2.0 — 2026-12-18
- 실험실 2차 (모두 기본 꺼짐): 🧪 최소화 앱 비우기 · 🧪 페이징 경고
- 실험실 › 시스템 튜닝 (Windows 설정을 바꿈 — 켤 때 바꾸는 값 · 문제 · 되돌리는 법을 보여 주는 경고, 바꾸기 전 값을 저장해 두었다가 끄면 정확히 되돌림):
  - 🧪 커널 메모리 고정 — `HKLM\…\Memory Management\DisablePagingExecutive = 1` (다시 시작 후 적용, RAM 8 GB 미만은 막음, 문구 입력 확인)
  - 🧪 Edge 미리 실행 끄기 — `HKLM\SOFTWARE\Policies\Microsoft\Edge` 의 `StartupBoostEnabled = 0` · `BackgroundModeEnabled = 0`
  - 🧪 백그라운드 앱 끄기 — `HKCU\…\BackgroundAccessApplications\GlobalUserDisabled = 1` · `HKCU\…\Search\BackgroundAppGlobalToggle = 0`
- 실험실 › 모두 되돌리기 버튼, `memnow labs [list|revert]`, MemNow 를 제거할 때도 자동으로 되돌림

---

- Labs round 2 (all off by default): 🧪 Empty minimized apps · 🧪 Paging warning
- Labs › System tuning (changes Windows settings — a warning shows the values changed, possible problems and how to undo; the value from before is saved and put back exactly when turned off):
  - 🧪 Pin kernel memory — `HKLM\…\Memory Management\DisablePagingExecutive = 1` (after a restart; blocked under 8 GB RAM; typed confirmation)
  - 🧪 Stop Edge preloading — `StartupBoostEnabled = 0` · `BackgroundModeEnabled = 0` under `HKLM\SOFTWARE\Policies\Microsoft\Edge`
  - 🧪 Turn off background apps — `HKCU\…\BackgroundAccessApplications\GlobalUserDisabled = 1` · `HKCU\…\Search\BackgroundAppGlobalToggle = 0`
- Labs › Revert all button, `memnow labs [list|revert]`, and automatic revert when MemNow is uninstalled

## 1.1.0 — 2026-12-18
- 새 기능: 알림 영역 아이콘에 메모리 사용률(%) 표시 — 창이 열려 있어도 늘 보이고 80% 주황 · 90% 빨강, 마우스를 올리면 사용량 (설정 › 알림 영역에서 끔)
- 새 기능: 정리 기록 — 수동 · 알림 영역 · 프리셋 · 명령 줄로 정리한 시각 · 확보량 · 한 일을 남기고 한눈에 페이지에 오늘 / 전체 합계 (`memnow history`)
- 새 기능: 자동 정리 제외 앱 — 효율 · 극한 프리셋과 실험 기능이 게임 · 방송 앱 등을 건드리지 않게 (제한 페이지, 프로세스 오른쪽 클릭, `memnow exclude`)
- 새 기능: 페이지 파일(가상 메모리) 정보 — 파일마다 크기 · 사용량 · 최고, 페이지 파일이 없거나 가득 찬 적이 있으면 안내 (`memnow pagefile`)
- 새 기능: 프로세스 목록을 CSV 로 저장 (프로세스 페이지 버튼, `memnow export <파일.csv>`)
- 실험실(설정 아래 새 페이지, 모두 기본 꺼짐): 🧪 유휴 정리 · 🧪 전체 화면 정리 · 🧪 누수 앱 자동 조치 · 🧪 가득 참 예측

---

- New: memory usage (%) on the tray icon — always visible, even with the window open; orange at 80%, red at 90%, usage on hover (turn off in Settings › Tray)
- New: cleanup history — time, amount freed and what was done for manual, tray, preset and command-line cleanups, with today / total on the Overview page (`memnow history`)
- New: auto clean exclusions — keep the Efficient / Extreme presets and Labs features away from games, streaming apps and so on (Limits page, right-click a process, `memnow exclude`)
- New: page file (virtual memory) info — size, usage and peak per file, with a hint when there is no page file or it has been nearly full (`memnow pagefile`)
- New: save the process list as CSV (button on the Processes page, `memnow export <file.csv>`)
- Labs (new page under Settings, all off by default): 🧪 Idle cleanup · 🧪 Fullscreen cleanup · 🧪 Auto-handle leaking apps · 🧪 Full-memory forecast

## 1.0.5 — 2026-12-18
- 고침: 다른 프로세스(명령 줄 · 관리자로 다시 실행 등)가 바꾼 설정을 켜져 있는 앱이 몰랐고, 나중에 저장하면서 그 값을 덮어쓰던 문제 (설정 파일이 바뀌면 다시 읽고, 저장 직전에도 다시 읽음)

## 1.0.4 — 2026-12-16
- 고침: 창을 열거나 페이지를 바꿀 때 잠깐 검은 화면 · 반쯤 그린 회색 칸으로 깨져 보이던 문제 (다 그린 뒤 한 번에 보이도록)

## 1.0.3 — 2026-12-15
- 고침: 숫자 칸에 직접 입력한 값이 Enter 없이 바로 다른 버튼을 누르면 적용되지 않던 문제 (입력하는 대로 바로 반영)

## 1.0.2 — 2026-12-11
- 설정 › 정보에 버그 리포트 버튼: 개인정보(사용자 이름 · 경로 · 이메일 · 토큰)를 가린 로그 ZIP 을 만들고, 기기 · 조건 · 오류 · 시각 · 원인 요약이 채워진 메일 창을 엽니다 (요약 복사도 가능)
- 이메일 · X · 후원 버튼 추가 (후원은 웹사이트의 후원 안내로 연결)
- 버그 리포트에 Windows '이 장치로 듣기'가 켜진 마이크 감지 포함 (방송 · 녹화에서 목소리가 울리는 원인)

## 1.0.1 — 2026-12-09
- 새 설치 프로그램: 나만 / 모든 사용자, 설치 위치 고르기, 바탕 화면 · 작업 표시줄 · Windows 로그인 시 실행 등록
- 웹사이트에서 설치 파일 · 포터블을 바로 받기, LauncherNow 에서 실행

## 1.0.0 — 2026-12-09
- 첫 출시: 사용량 구성 · 그래프, RAM 모듈 · 슬롯 정보, 프로세스(개인 작업 집합), 누수 감지, 제한 규칙(작업 집합 · 하드 상한 · 우선순위), 정리 3단계, 자동 정리 프리셋(끔 · 최적 · 효율 · 극한), 메모리 경고(사용률 · 커밋, 가장 많이 쓰는 앱), 알림 영역 실행
- CLI: status · modules · top · clean · trim · leaks · limit · alert (`--json`)
- 심플 다크 / 라이트(자동), 한국어 / English, 자체 자동 업데이트
