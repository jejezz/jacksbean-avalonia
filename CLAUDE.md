# Memopaw (Avalonia) — 옛 이름 Jack’s Bean

Flutter 판(`jacksbean-flutter`, 개발 종료)에서 C#/Avalonia(.NET 10)로 옮겨 온 프로젝트 — 이제 이쪽이 제품이고 Flutter 판에 맞출 필요가 없다(호환 코드는 두지 않는다).
표시 이름 `Memopaw`(2027-01-02 에 `Jack’s Bean` 에서 바꿨다 — **보이는 이름만**. 식별자·데이터 폴더·실행 파일·배포 파일·저장소 이름은 그대로 둬야 설정과 업데이트가 이어진다), 식별자 `art.zoomon.jacksbean.avalonia`, 사용자 데이터 폴더 `JacksBean`(정책 파일 `policy.<os>.json`, 설정은 같은 폴더의 `settings.json`).

**구조·스타일은 형제 프로젝트 `../daylight-commander-avalonia`를 따른다.** 새 화면·설정·업데이트를 만들 때 먼저 거기서 같은 것을 찾아 가져온다
(`ThemeService`, `UiScale`, `Strings`/`IAppStrings`, `DialogBase`, `SettingsWindow`, `AboutDialog`, `LicensesWindow`, `WindowPlacementHelper`, `Updates/`).
공통 규약은 `application-release-templates/conventions`(ui-ux, theming, settings, settings-screen, about-dialog, fonts, icons, licensing).

## 구조 (Presentation(App) → Services → Domain ← Data)
- `src/JackBean.Domain` — UI·IO 없는 모델과 규칙: 분류 결과(`Drop/`), 정책 문서·규칙 판정·검사·"항상 열기" 제안(`Policy/`), 독 위치(`Dock/`),
  설정 모델 `AppSettings`(`Settings/`), 색(`Theme/`), 창 위치 계산(`Window/`), `AppIdentity`/`AppVersion`.
- `src/JackBean.Services` — `PathClassifier`, `PolicyStore`(정책 파일), `AppLauncher`(셸 없이 실행), `DropRouter`, `DockExpansion`, `SettingsController`, `Updates/`.
- `src/JackBean.Data` — `JsonSettingsRepository`(소스 생성 JSON, NativeAOT 안전).
- `src/JackBean.App` — Avalonia UI. 창: `DockWindow`(항상 위 독), `HomeWindow`(규칙·앱 보기, 앱 바 44), `Views/SettingsWindow`, `Dialogs/AboutDialog`, `Views/LicensesWindow`.
- 정체성·버전·업데이트 서버는 `Directory.Build.props` 하나(`AppIdentity`/`AppVersion`이 어셈블리 메타데이터로 읽는다). **저장소 URL(`AppIdentity.RepositoryUrl`)은 업데이트 서버가 앱을 아는 이름이다 — 다른 앱 것을 복사해 두면 그 앱의 릴리스를 업데이트로 내놓는다.**

## 창 크롬·단추 정책 (따를 것)
정책 원문: `snapdock-flutter/docs/WINDOW_CHROME.md`(`D:/01.Work/01.Projects/13.FlutterProject/snapdock-flutter/docs/`). 요약:
- **사용자가 따로 놓고 쓰는 창이면 OS 창(타이틀바 있음), 지금 하던 일에 딸린 질문·정보면 타이틀바 없는 모달.** 애매하면 모달(A)로 시작한다(부모를 막는가 · 결과가 돌아오는가 · 여러 개 띄우는가 · 다른 앱 뒤로 보냈다 다시 찾는가).
- 이 앱의 분류: **A** 정보·확인/취소·메시지·텍스트 입력·GitHub 로그인/저장소·업데이트 안내/진행/확인 중 → 전부 `DialogBase`(`WindowDecorations=None`, 작업 표시줄 없음, 소유 창 가운데, 앱이 그린 둥근 테두리 `Border.dialogframe`, 가로 최대 440 내외(GitHub 대화상자는 내용이 많아 520~600), Esc 로 닫기, 제목은 본문 첫 줄 한 곳). 새 대화상자는 `DialogBase` 를 쓰고 `Content` 에 본문만 넣는다. **`MaxWidth` 를 꼭 정한다**(없으면 가운데에서 벗어나 뜬다). 펫·독(항상 위)에 딸린 대화상자는 `DialogBase.ShowDialog` 가 띄우기 전에 항상 위로 맞춘다 — 안 그러면(뜬 뒤에 맞춰도 다른 앱이 앞에 있으면) 그 위의 대화상자가 뒤에 깔린다.
  **B** 설정·앱 편집·규칙 편집·텍스트 에디터·PDF/이미지/오디오/비디오/압축/VS Code 프로필 도구 창(부모를 막지 않고 따로 쓴다 — OS 타이틀바). **C** 홈 창. **D** 독·스낵바·최근 작업·트레이. **E** 라이선스(원래 부모 전체를 덮는 화면이어야 하나 지금은 B 형태의 별도 창 — 고치려면 정보 대화상자를 거치지 않는 라우트로).
- **대화상자 위의 대화상자는 한 단계까지.** OS 창 안의 대화상자는 다시 A 규칙(창 안의 창 안의 OS 창을 만들지 않는다).
- **단추(`App.axaml` 한 곳에서만 정의)**: 기본 `Button` = 보조 동작, 배경 없는 강조색 글자(회색 칩 금지). `Classes="accent"` = 주 동작, 강조색 채운 알약, 대화상자에 하나, **맨 오른쪽**. `accent danger` = 되돌릴 수 없는 파괴 동작(오류색 채움). `outlined` = 본문 안의 중요한 보조. 글자는 하는 일을 적는다("확인"보다 "저장"·"업데이트"). 단추 모양을 코드에서 따로 정하지 않는다. 누르면 누른 자리에 **발자국**이 옅게 찍혔다 사라진다(`Icons/PawPrint`, 앱의 모든 단추에 한 번에 건다 — 단추마다 할 일은 없다).
- **모서리**: 입력칸·고르는 칸·카드·대화상자는 모두 12, 단추는 알약(18), 아이콘 단추는 6. 입력칸은 `App.axaml` 의 `TextBox, ComboBox …` 스타일 한 곳에서 정한다(`ControlCornerRadius` 를 바꾸면 체크 상자까지 둥글어진다).

## 알림(스낵바)
오류는 `Notifications/Snackbar.Error(메시지, 원문?)` 로 알린다(어느 스레드에서든). 독 옆에 뜨는 별도 창(`SnackbarWindow`)이 포커스를 가져가지 않고, 오류 10초·안내 4초 뒤 닫히며 마우스를 올려 두면 멈춘다. "복사"는 메시지+원문을 클립보드로 보낸다. 같은 알림이 3초 안에 또 오면 거른다(`Services/Notifications/NotificationGate`). UI 스레드의 처리되지 않은 예외도 여기로 온다(`App`). 독의 실행 실패·정책 경고·규칙 저장 실패가 연결되어 있다.

## 빈 상태와 정책 복구
홈 창은 규칙·앱이 모두 없으면 빈 상태 카드(규약 ui-ux §6)를, 한쪽만 없으면 한 줄 안내를 보인다. 정책 파일 **전체**를 못 읽으면(`PolicyDocument.IsFallback`) 기본 정책을 대신 쓰되 파일은 그대로 두고,
홈 창의 [기본 정책 다시 만들기]가 `PolicyStore.ResetToDefaultsAsync` 로 새로 만든다(이전 파일은 `.broken-날짜시각`으로 옮겨 둔다). 규칙 하나만 건너뛴 경우는 경고만 보이고 복구 버튼은 없다.
파일이 멀쩡할 때는 정책 카드의 **[기본 정책으로 되돌리기]**(`PolicyStore.RestoreDefaultsAsync`)가 늘 있다: 확인 대화상자 뒤 규칙·앱만 기본 정책으로 바꾸고(모르는 최상위 키는 보존) 이전 내용을 `.backup-날짜시각` 으로 남기며 [실행 취소]로 되돌릴 수 있다 — 새 기본 규칙을 받고 싶을 때.

## 홈 창 구성
위에서부터: **요약 띠**(규칙 수 · 앱 수[내장 개수] · 동기화 상태·계정·마지막 시각 · 정책 파일 이름과 OS) → 경고(있으면) → **규칙 카드** → **앱 카드** → 정책 파일 카드(경로·[다시 읽기][정책 파일 열기][마지막 변경 되돌리기][기본 정책으로 되돌리기][지금 동기화]).
규칙 카드는 한 줄이 `아이콘 · 대상 이름(+종류) → 확장자 칩(앞 6개 + `+N`) → 연결한 앱 칩`이고, 줄을 누르면 규칙 편집 창이 그 종류의 구역으로 열린다. 줄의 모양은 `Domain/Policy/RulePresentation`(제목: 규칙 id 가 묶음 id 와 같거나 `images` 처럼 복수형이면 묶음 이름, 아이콘: 묶음별).
앱 카드는 타일(아이콘 · 이름 · 명령 한 줄 · [내장] 배지 · 쓰는 규칙 수 · **[열기]**)이다. **[열기]** 는 앱을 한 번 띄워 보는 시험이다: 외부 앱은 대상 없이 실행하고(`AppLauncher.ArgsForTryOut` — `{path}`·`{paths}` 와 그 바로 앞 옵션을 빼고, `explorer.exe`·`open`·`xdg-open` 에는 사용자 폴더를 준다), 내장 도구는 파일 선택 창을 거쳐 그 파일로 연다(`{paths}` 를 받는 앱은 여러 개). 실패하면 스낵바.

## 정책 동기화 (Google Drive)
설정 창 "동기화" 구역: **Google 로그인 → [지금 동기화]**(홈 창 정책 카드에도 같은 버튼). **버튼으로 직접**만 한다(자동 동기화 없음). 공통 설계는 application-release-templates 의 `GOOGLE_DRIVE_SYNC.md`, 등록 방법은 [docs/GOOGLE_SETUP.md](docs/GOOGLE_SETUP.md).
- **로그인**(`Services/Google/GoogleAuth`): 기본 브라우저에서 승인하고 `http://127.0.0.1:임의 포트` 로 돌려받는다(PKCE, `state` 확인). 권한은 **`drive.file` 하나** — 넓히지 않는다(Google 심사 대상이 된다). 갱신 토큰은 **OS 보안 저장소에만**(`ITokenStore`: Windows 자격 증명 관리자 · macOS 키체인 · Linux `secret-tool`, 없으면 이번 실행 동안만 메모리), 액세스 토큰은 메모리에만. 설정 파일에는 계정 이름(`sync_account`)만. 로그아웃은 이 PC 의 토큰만 지운다 — Google 의 revoke 는 다른 PC 의 로그인까지 풀어서 부르지 않는다.
- **빌드에 넣는 값**: `Directory.Build.targets` 가 모든 빌드에서 `dart_defines.local.json`(git 제외) → 환경 변수 `DART_DEFINES_LOCAL_JSON`(CI) → 비공개 저장소 `app-build-secrets` 순으로 찾아 `AppIdentity.GoogleClientId/Secret` 에 넣는다. 없으면 Release 는 멈추고 Debug 는 동기화가 꺼진 채 계속한다. 값 없이 Release 를 만들려면 `GOOGLE_CLIENT_OPTIONAL=1`. 값은 저장소·로그에 적지 않는다.
- **저장**(`DriveApi`, `DrivePolicyRemote`): Drive 의 "Memopaw" 폴더(이름을 바꾸기 전에 만든 것은 "Jack’s Bean")에 `policy.<os>.json` 하나. 이름이 아니라 `appProperties.jacksbean` 표식으로 찾는다. 처음 올리기가 겹쳐 파일이 둘이면 먼저 만든 것에 합치고 나머지는 휴지통으로 보낸다.
- **동기화**(`DriveSyncService` → `PolicySync` → `IPolicyRemote`): 원격·이 PC·base(`sync/base.<os>.<파일 ID>.json`)를 `PolicyMerger` 로 **앱·규칙 단위 3-way 합치기** → 이 PC 파일 고치기(`PolicyStore.ReplaceAsync`, 실행 취소 기록을 비운다) → 달라졌으면 올리기 → base 갱신. **Drive 에는 조건부 쓰기가 없어서** 올리기 직전에 버전을 다시 확인하고, 올린 뒤 버전 기록에서 내가 덮어쓴 다른 PC 의 버전을 찾아 다시 합친다. base 를 파일 ID 마다 두므로 원격 파일이 없어졌거나 다른 계정이어도 이 PC 의 규칙을 지우지 않는다(합집합). 깨졌거나 schema 가 다른 원격은 읽지도 쓰지도 않는다. 로그인 거절은 `NeedsReauth`, 네트워크 실패는 `Offline`.
- **GitHub 에서 옮기기**(`GitHubMigration`, v0.5.0 까지의 `sync_repo` 가 남은 PC): GitHub 의 최신 것을 받아 합치고 → Drive 와 맞추고 → GitHub 파일에 표시(`moved_to`, `schema` 1000)를 sha 잠금으로 남기고 → 이 PC 의 GitHub 설정과 토큰을 지운다. 옛 앱은 모르는 schema 라 읽지도 덮어쓰지도 않는다. 표시 안의 내용(옮긴 때의 모습)은 다음 PC 가 base 로 쓴다. 표시의 파일이 로그인한 계정에 없으면 거절한다. 저장소를 못 쓰게 된 사람은 [GitHub 없이 시작…]. `Services/GitHub` 는 이 일에만 쓴다.
- OS 별 파일을 각자 동기화한다(같은 OS 끼리 공유). 합치기 규칙: 한쪽만 바뀌면 그쪽, 양쪽이 다르게 바뀌면 `updated` 가 더 최근인 쪽(같으면 이 PC), 한쪽에서 지운 것은 이쪽이 그 뒤로 안 고쳤으면 따라 지우고 고쳤으면 남긴다, base 가 없으면(처음) 합집합. 합친 뒤 어긋난 것은 편집 때와 같은 규칙으로 고친다(확장자는 한 규칙에만, 드라이브·폴더·파일 규칙은 하나씩, 없는 앱은 규칙에서 뺌). 앱도 `updated` 를 가진다.
- 시험은 가짜 서버(`FakeGoogle`, `FakeGitHub`)로 한다. 앱이 다루는 데이터가 바뀌면 공개된 개인정보처리방침(`introduce-public-repos` 의 `content/apps/jacksbean*.json`)도 고친다.

## 메모 (Memopaw 통합)
**결정(2027-01-02)**: 이 앱과 폰 앱 `notes2hub-flutter` 의 이름을 **Memopaw** 로 합친다. 기능은 양쪽 다 그대로 두고, 데스크톱에는 메모를, 폰에는 앱 안에서 사는 펫을 더한다.
데스크톱의 이름은 바꿨고(앱 ID 와 데이터 폴더는 유지) 아이콘도 바꿨다. 폰 앱은 아직 Notes2Hub 다. 순서: 저장·동기화(끝) → 펫을 누르면 뜨는 메모 칸·보드와 기본 알람(끝) → Drive 연결(끝, 실제 계정 확인은 남음) → 나머지(휴지통 화면·이미지·버전 기록·링크) → 폰의 펫 → 이름.
- **메모 칸**(`App/Notes/QuickMemoWindow`): 펫을 한 번 누르면 옆에 뜬다(`SidePlacement` — 화면 가운데 쪽, 아래 끝 맞춤). Enter 저장(칸은 열어 둔다) · Shift+Enter 줄바꿈 · Esc·X·펫을 다시 눌러 닫기. 보드를 열면 어디서 열었든 칸은 닫힌다(`NoteBoardWindow.Open`). 다른 앱을 눌러도 닫지 않는다(보면서 옮겨 적게). 떠 있는 동안 펫은 멈춘다(`PetWindow.Talk` 는 말풍선과 겹칠 수 있어 수를 센다). 저장하지 않고 닫은 글은 초안으로 남는다. 한글 조합 중의 Enter 는 `MemoText.CommitAsync` 가 마지막 글자를 기다린다.
  적는 동안 비슷한 메모를 둘까지 보이고 [여기에 이어 쓰기]로 그 메모에 붙인다(같은 목록을 다시 만들지 않게).
- **보드**(`NoteBoardWindow`, 펫 두 번 누르기 · 펫/독/트레이 메뉴 · 홈 창 앱 바 · `--board`): 적는 칸이 곧 찾는 칸이다 — 적으면 맞는 메모만 보이고 [여기에 이어 쓰기] 또는 [새로 저장](Enter). 그 아래 자주 쓰는 키워드 8개(누르면 모으기, 다시 누르면 풀기).
  묶음은 북마크 · 오늘 · 일주일 · 한 달 · 일 년 안 · 그 전(`NoteBoard.Arrange`, 달력이 아니라 지난 날수). 메모마다 **나이 색 발자국**(`PawMark`, `AppPaw0~4` ← `Domain/Theme/AgeColors`)이 있고 키워드 칩은 같은 계열의 옅은 바탕(`AppAge0~4`)에 짙은 글자(`AppOnAge`)다. 진하게 채우면 눈이 아프다고 해서 낮췄다 — 바탕은 부드럽게, 글자는 또렷하게. 일주일이 지난 메모는 제목과 키워드만 보인다. 제목을 누르면 펼쳐져 키워드 빼기·더하기, 북마크, 맨 앞으로, 글 고치기(`NoteEditDialog`), 휴지통. 휴지통은 알림의 [실행 취소]로만 되살린다 — 휴지통 화면은 아직 없다.
  **글자를 흐리게 하지 않는다**(사용자가 여러 번 지적했다): 메모 화면의 글은 `AppTextHi`, 칩의 글자 대비는 7 이상(시험이 지킨다), 입력칸은 `memobox` 클래스(Fluent 의 반투명 안내 글을 푼다).
- **키워드**(`Domain/Notes/NoteKeywords`): 글에서 저절로 세 개까지 뽑고(제목 먼저, 흔한 말과 확실한 조사는 뺀다), 저장하지 않는다 — 글을 고치면 따라 바뀐다. 사람이 더하고 뺀 것만 머리말의 `keywords`·`keywords_hidden` 줄에 적는다. 폰 앱은 이 줄을 모르지만 `extra` 로 그대로 지킨다(폰의 `note.dart` 로 확인) — 그래서 `Note.Known` 에 넣지 않고 `Extra` 안에 둔다. 비슷한 메모는 같은 낱말로만 찾는다(뜻은 모른다).
- **알람**(`AlarmBell`): 15초마다 보고, 시각이 되면 펫(독) 머리 위 말풍선(`PetBubble`)에 [10분 뒤][확인]. 확인하면 `remind` 를 지운다. 앱이 꺼져 있거나 펫·독을 숨겨 두면 울리지 않고, 다시 나왔을 때 울린다. 고를 수 있는 시각은 1시간 뒤·오늘 오후 6시·내일 오전 9시뿐이다.
- 화면은 모두 `App.Notes`(`NoteBook` — 파일에 적은 뒤에만 목록을 바꾸고 `Changed` 를 부른다, UI 스레드 전용)를 읽는다. 북마크·알람만 바꾸면 `updated` 는 그대로다(폰과 같다).
- **구조**: `Domain/Notes/Note`(형식) → `Services/Notes`: `NoteStore`(파일·초안), `NotesSync`(Drive 와 맞추기), `NotesDriveApi`, `Notes2HubImport`. 자리는 데이터 폴더 아래 `memo`(`NotesPaths`: `data/{notes,assets}` · `drafts` · `drive_state.json`).
- **폰 앱과 같은 Drive 폴더·같은 파일을 쓴다.** 메모 형식, 폴더 표식(`n2hRole`), 형식 번호(`DataFormat`), 충돌 규칙은 두 저장소를 함께 고친다. 형식이 같은지는 폰 앱의 코드가 만든 `tests/vectors/notes.json` 으로 본다(다시 만들기: `tool/notes/gen_vectors.dart` 첫머리).
- **지우는 쪽이 늘 조심한다**: 기준이 없거나 폴더·계정이 바뀌면 합집합, 목록에 없으면 그 파일을 직접 확인한 뒤에만 지운다, 읽지 못하는 파일이 있으면 동기화를 멈춘다.
- 메모 파일을 고치는 일은 모두 같은 `NoteGate` 를 거친다(저장과 동기화가 서로 덮지 않게). `NoteStore` 와 `NotesSync` 에 **같은 것**을 넘긴다. `NoteGate` 안에서 다시 `NoteGate` 를 부르면 멈춘다.
- **Google 클라이언트는 Notes2Hub 의 것을 쓴다**: `drive.file` 은 앱이 만든 파일만 보이는데 두 앱의 Google Cloud 프로젝트가 다르다. 그래서 **메모와 정책은 로그인이 따로다**(토큰 `TokenStores.Notes`, 계정 이름 `memo_sync_account`). Google 승인 화면에는 Notes2Hub 로 보인다.
  값은 정책 쪽과 같은 방법으로 들어온다: `dart_defines.notes.local.json`(git 제외) → 환경 변수 `NOTES_DART_DEFINES_LOCAL_JSON`(CI) → `app-build-secrets` 의 `notes2hub-flutter` 칸 → `AppIdentity.NotesGoogleClientId/Secret`. 없으면 Release 는 멈추고 Debug 는 메모 동기화만 꺼진다.
- **연결**(`Services/Notes/NotesCloud` 로그인·맞추기·가져오기, `App/Notes/MemoSync` 언제·어떻게 알리나): 설정 "메모" 구역과 보드의 구름 단추. 실행마다·로그인마다 첫 동기화 전에 `ConnectAsync` 를 부른다(다른 계정이면 기준을 버려 이 PC 의 메모를 지우지 않는다). 받은 것이 있으면 `NoteBook.LoadAsync` 로 다시 읽는다.
  저절로 맞추기(`memo_auto_sync`, 기본 꺼짐 — 폰 앱과 같다): 시작 5초 뒤 · 고치고 30초 뒤 · 10분마다. 조용히 하고, 로그인이 풀렸거나 앱이 오래됐거나 충돌 사본이 생겼을 때만 알린다.
- **메모를 고치는 일은 `NoteStore.ChangeAsync`**(디스크의 지금 글을 읽어 고쳐 쓴다)로 한다 — 화면에 있는 옛 글을 저장하면 방금 받은 글을 덮는다. 고치기 창은 고치기 시작한 글(`basis`)을 함께 넘겨, 그사이 다른 글이 들어왔으면 그것을 충돌 사본으로 남긴다.
- Notes2Hub 메모 가져오기(설정 "메모", 로그인 전에만 보인다)는 복사만 하고(원본은 그대로), 이 앱에 메모가 하나라도 있으면 거절한다.
- 확인: `--snapshot <폴더> --notes` 는 메모 화면만 찍고 동작 결과를 `notes.txt` 에 적는다. 이때 메모의 네트워크는 막혀 있다(`Snapshot.NoNetwork`).
- **못 본 것**: 진짜 마우스로 펫 누르기·문지르기(만든 포인터 이벤트로만 확인), 한글 입력기로 조합하다 Enter, 실제 Google 계정으로 메모 로그인·동기화(가짜 서버로만 확인), 실제 폰과 주고받기, Windows·Linux.

## 화면 펫 (`pet_enabled`, 기본 켜짐)
펫(콩·줄무늬 고양이·얼룩 고양이·강아지·푸들 중 하나)이 독 대신 화면을 돌아다닌다: 창의 위쪽 가장자리에 앉고(다리를 늘어뜨린다), 창을 옮기면 타고 가고, 닫거나 가리면 떨어진다. 독의 "콩에 놓아 열기"가 더블클릭보다 빠르지 않아 잘 안 쓰게 되어 장난감 쪽으로 바꿨다 — 파일 열기는 그대로 남겼다.
- **구조**: `Domain/Pet`(순수 — `PetTerrain` 설 수 있는 선, `PetBrain` 움직임, `PetMoods` 기분) → `Services/Pet`(`IDesktopWindows` 창 자리, `SystemVitals` CPU·배터리) → `App/Pet`(`PetWindow` 96 DIP 창을 옮긴다, `PetSprite` 벡터 그림, `PetArt` 고양이·강아지 원본 SVG, `Companion` 펫·독 중 하나만 보이게).
  화면 전체를 덮는 투명 창은 쓰지 않는다(아래 앱의 클릭을 막는다). 색은 그림 고유의 색이라 테마 리소스를 따르지 않는다(이 앱 한정 예외).
- **모습**(`pet_kind`: `bean`·`cat`(줄무늬)·`bicolor`(얼룩)·`dog`·`poodle`, 기본 콩): **한 번에 하나만** 나오고 설정이나 펫 메뉴의 [펫 바꾸기]로 바꾼다(사용자가 정한 것 — v0.5.0 은 여럿이 함께 다니게 했다가 다음 판에서 바꿨다). 창은 그대로 두고 그 자리에서 그림과 평소 성격만 바뀐다(`PetWindow.Become`, `PetNature`: 고양이는 뛰고 자고, 강아지는 빨리 많이 걷는다). 한자리의 독은 늘 콩이다.
  고양이·강아지는 **사용자가 만든 시안 SVG**(`Assets/Pets/{cat,bicolor,dog,poodle}.svg`, 서 있는 자세 하나)가 원본이다. `PetArt` 가 부위(`id`, 회전 중심 `data-pivot`)별로 읽고 `PetSprite.Animal.cs` 가 부위를 돌리고 옮겨 모든 자세를 만든다 — 생김새는 SVG 만, 움직임은 코드만 고친다. 앉은 자세만은 선 부위로 모양이 안 나와 따로 그린 부위(`sit_torso`·`sit_leg_back`·`sit_leg_front_{far,near}`)를 쓴다: 앞다리는 머리가 아니라 **어깨에서** 이어져 보여야 한다(머리를 들어 가슴을 드러낸다 — 서거나 걸을 때도 `HeadLift`). 가까운 쪽 다리의 윤곽선은 몸통 안으로 길게 올리지 않는다(다리가 따로 붙은 조각처럼 보인다). 네 그림의 부위 이름은 같아야 하고, 눈·입은 머리 안의 `eyes`·`mouth` 묶음이다(감기·벌리기는 코드가 그린다). 기분 색은 털색에 섞는다(`PetArt.Tint`). 원본이 창에 꽉 차서 0.88 배로 그린다. 부위를 그대로 둘 때는 `Place.Rest`(`default` 는 크기 0). 왼쪽은 그림 전체를 뒤집는다(Z 같은 몸 밖 표시는 빼고). 모양을 바꾸면 `--snapshot` 의 `pet-poses-{bean,cat,bicolor,dog,poodle}.png` 로 모든 자세를 본다. 새 모습은 시안을 먼저 사용자에게 보인다.
- **기분**: 배터리 20% 이하(충전 중 아님) → 시들고 주로 잔다 · CPU 70% 이상 → 붉어져 땀 흘리며 뛴다 · 충전 중 → 번개, 자주 뛰어오른다. 꺼지는 값은 다르다(25%·50%).
- **조작**: 누르기 = 바로 좋아하고(`PetBrain.Pet`, 1.3초 — 메모 칸이 열리고 닫혀도 끊기지 않는다) 메모 칸(0.25초 기다린다 — 두 번 누르기일 수 있다), 커서로 좌우로 문지르기 = 쓰다듬기(`PetRub`), 끌기 = 집어 들기(놓으면 던져진다), 두 번 누르기 = 메모 보드, 오른쪽 누르기 = 메뉴([독으로 바꾸기] = 한자리의 독으로). **펫일 때는 최근 작업 목록이 없다**(누르기를 메모 칸이 쓴다).
- **제자리에 가만히 있기**(`pet_pinned`, 기본 꺼짐 — 펫 메뉴와 설정 "화면 펫"): 걷기·뛰기·떨어지기만 멈추고 앉았다 섰다(`PetAction.Stand`)·졸기·꼬리·눈 깜박임은 남긴다(`PetBrain.Pin`). 공중이어도 그 자리에 머물고 창을 옮겨도 따라가지 않으며, 끌어다 놓으면 그곳이 새 자리(`pet_position` = 발바닥 좌표, 이 PC 전용)다. 화면 밖이면 보일 때만 안으로 끌어들인다(`PetSpot.Fit` — 저장한 값은 그대로라 모니터를 다시 꽂으면 돌아간다).
  시간은 10분·30분·1시간·3시간·계속(`pet_pin_minutes`, 0 = 계속)이고 끝나는 시각(`pet_pinned_until`)이 지나면 저절로 풀린다. 바꿀 때는 `AppSettings.PinPet`/`UnpinPet` 만 쓴다.
- **파일을 놓으면** 펫이 숨고 그 자리에 독이 나와(`DockWindow.ServeGuest`) 결과·앱 고르기를 맡은 뒤 펫에게 돌려준다(`GuestEnded`). 이때의 자리는 `dock_position` 에 저장하지 않는다. 목록이 화면 아래로 넘치면 독이 위로 올라간다(`_idleTop` 으로 돌아온다).
- 콩에 딸린 창(알림·정보)은 `App.Companion.Anchor` 옆에 연다 — `desktop.MainWindow` 는 비어 있다. 메뉴·정보 창이 붙어 있는 동안 펫은 멈춘다.
- 창 자리는 0.25초, CPU·배터리는 2초마다 UI 스레드 밖에서 읽는다. 앉거나 자면 초당 8번만 그린다. macOS 는 `CGWindowListCopyWindowInfo`(제목을 읽지 않아 화면 기록 권한이 필요 없다), Windows 는 `EnumWindows`+DWM, Linux 는 창을 못 읽어 바닥에서만 논다.

## 최근 작업 (콩 누르기 — 독일 때만)
콩을 **한 번 누르면**(옮기지 않고 떼면) 0.25초 뒤 독 옆(아래, 넘치면 위 · 콩 쪽 끝에 맞춤)에 최근 작업 목록이 뜬다(`Recent/RecentWindow` — 스낵바처럼 포커스를 가져가지 않는 별도 창). 기다리는 사이 또 누르면 두 번 누르기(홈 창)라 열지 않는다. 처음엔 마우스를 올리면 뜨게 했다가 사용자가 클릭으로 바꿨다(원래 클릭은 아무 일도 안 했다). 바로 여는 것도 해 봤지만 두 번 누를 때 번쩍여서 0.25초를 둔다. 기록은 누르는 순간 미리 읽는다. 클릭으로 판정되면 바로 콩 뒤에서 강조색 원이 퍼지며 사라진다(안드로이드 ripple 처럼, `DockWindow.PlayRipple` — 투명도 0.6·0.65초, 사용자가 고른 값).
**클릭 판정**: 누르면 `BeginMoveDrag`(독 옮기기)를 시작하는데 Windows 에서는 이것이 떼기 전에 돌아오고 떼는 이벤트도 오지 않는다 — 그래서 30ms 마다 버튼 상태(`NativeMouse.IsPrimaryDown`, `GetAsyncKeyState`)와 독 위치를 보고, 움직였으면 옮기기, 그대로 뗐으면 클릭(0.8초 넘게 누르고 있었으면 클릭 아님). macOS 는 떼야 돌아온다고 보고 위치만 비교, Linux 는 `PointerReleased`(둘 다 확인 못 함). 창(TopLevel) 자체에는 PointerEntered/Exited 가 오지 않아서 창을 채운 `Root`·목록의 바깥 테두리에 건다.
한 줄은 `아이콘 · 이름(길면 가운데 줄임, 여러 개면 "파일 3개") → 앱 ID`, **누르면 같은 앱으로 다시 열고**(`RecentActions.ReopenAsync`, 맨 위로 올라간다), 커서를 올린 줄에만 X(목록에서 지우기), 맨 아래 [모두 지우기]. 항목이 없거나 앱이 정책에 없으면 흐리게 + 툴팁. 기록이 없으면 "아직 없습니다" 안내.
**독과 목록을 합친 곳이 한 영역**이다: 목록 위에 있는 동안은 닫히지 않고, 둘 다 벗어나고 0.3초 뒤에 닫힌다. 다시 누르기·드래그 시작·드롭·앱 고르기·메뉴에서 닫히고, 드롭 결과 표시 중·알림이 떠 있을 때는 열지 않는다. 포커스가 없어서 Esc 로는 닫지 않는다.
기록(`Domain/Recent/RecentHistory`, 최근 10개, 같은 앱·같은 경로는 한 줄로)은 드롭과 앱 고르기에서 실제로 열린 것(`Opened`)만, 앱마다 한 줄. 저장은 **이 PC 전용** `recent.json`(`Services/Recent/RecentStore`, 경로·종류·앱 ID·시각만, 동기화 안 함, 깨지면 `.broken`).
설정 "동작" 구역의 `recent_history`(기본 켜짐) — 끄면 기록을 지우고 남기지 않는다.
**설정 JSON 주의**: 소스 생성 JSON 은 `init` 속성을 객체 초기화식으로 채우며 **파일에 없는 키에 0·false 를 넣는다** — 기본값이 0·false 가 아닌 설정(`text_scale` `memo_text_scale` `startup_tips` `recent_history` `pet_enabled`)은 `set` 으로 둔다(`AppSettings`, 시험 `키가_없는_옛_파일은…`). 새 설정을 더할 때 같은 것을 지킨다.

## 사용 팁
시작하고 1.5초 뒤 독 옆(알림 자리)에 팁 하나를 말풍선으로 12초 보인다(`Snackbar.Tip`, `NotificationKind.Tip` — 포커스를 가져가지 않고 마우스를 올리면 멈춘다).
어느 팁인지는 `Domain/Tips/StartupTips`: 독에 한 번도 놓아 보지 않았으면(`dock_dropped_once`) "콩에 끌어다 놓으세요"만 — 첫 드롭에서 저절로 그친다 — 그 뒤에는 실행마다 하나씩 돌아가며(`startup_tips_next`: 앱 고르기 · 항상 이렇게 열기 · 홈 창 · 독 숨기기 · 동기화).
끄기: 말풍선의 [다시 보지 않기] 또는 설정 "동작" 구역의 스위치(`startup_tips`, 기본 켜짐 — 그래서 "동작" 구역은 어느 OS 에나 있다). 독 메뉴·트레이 메뉴의 [사용 팁 보기]는 꺼 두어도 다음 팁을 보인다.
**로그인할 때 자동 시작이면 보이지 않는다**: 시작 프로그램 등록 명령에 `--autostart` 를 붙인다(`LaunchCommand.WithAutostart`). 이 인자가 생기기 전에 등록한 것은 스위치를 껐다 켜야 붙는다. 확인용 실행(`--snapshot`·`--tool`)에도 보이지 않는다.

## 트레이·전역 단축키·시작 프로그램
**시작 프로그램**(로그인할 때 자동 시작)은 설정 창 "동작" 구역의 스위치다(`Services/Startup`). 등록 여부는 설정 파일이 아니라 OS 의 등록이 원본이다(스위치가 늘 실제 상태를 보인다): Windows `HKCU\…\Run` 값, macOS `~/Library/LaunchAgents/<앱 ID>.plist`, Linux `~/.config/autostart/jacksbean.desktop`.
macOS 에서 등록된 앱이 없어졌으면(이름이 바뀐 `Memopaw.app`) 시작할 때 지금 앱으로 고쳐 등록한다(`RepairIfMissing`). 실행 명령은 지금 실행 중인 앱의 경로(`LaunchCommand.Current` — 개발 중 `dotnet run` 이면 `dotnet "…dll"`). 등록하지 못하면 알림을 띄우고 스위치를 되돌린다.
알림 영역 아이콘(`Tray/TrayService`, Avalonia `TrayIcon` — macOS 는 메뉴 막대; 그림은 발자국 `tray_icon.png`, macOS 는 단색 `tray_icon_mac.png`)이 항상 있다: 누르면 독 숨기기·보이기, 메뉴는 독 숨기기·보이기 / 홈 / 설정 / 정보 / 종료. 독 메뉴에도 [독 숨기기]가 있다(`DockWindow.ToggleVisible`, 숨겨도 위치는 기억하고 다음 실행에는 다시 보인다).
전역 단축키 **Ctrl+Alt+J**(독 숨기기·보이기)는 설정 창 "동작" 구역의 스위치로 켠다(`global_hotkey`, 기본 꺼짐 — 다른 앱과 겹칠 수 있어서). `Services/Hotkeys`: Windows 만(`WindowsGlobalHotkey` — 전용 스레드에서 `RegisterHotKey` + 메시지 루프), 그 밖의 OS 는 `IsSupported=false` 라 설정 항목이 숨는다(macOS 는 접근성 권한, Linux Wayland 는 막혀 있다). 등록에 실패하면(다른 앱이 쓰는 중) 알림을 띄우고 설정을 다시 끈다(`HotkeyService`). 조합을 바꾸는 화면은 아직 없다.

## 다른 앱에서 끌기 시작 감지 (시험 중, Windows 만)
다른 앱에서 파일을 끌기 시작하면 독이 미리 펼쳐져 "여기에 떨어뜨리세요"를 보인다(테두리 색만 활성, 두께는 평소). 독 위에 올라오면 지금처럼 "놓으면 열립니다", 놓거나 버튼을 떼면 줄어든다(`DockWindow.OnOutsideDrag`).
Windows 의 OLE 드래그는 알림이 없어서 **추정**한다(`Services/DragWatch`): 전용 스레드의 저수준 마우스 후크 + 끄는 동안 50ms 마다 드래그의 흔적 — 왼쪽 버튼을 누른 채 6px 넘게 움직였고 ① 셸 드래그 이미지 창(`SysDragImage`)이 보이거나 ② 커서가 보통 커서(화살표·I빔·크기 조절 …)가 아니거나 "놓을 수 없음"(IDC_NO)이면 시작(`DragDetector`). **①이 필요하다**: 탐색기는 드롭 대상 위에서 커서를 화살표로 두고 효과를 드래그 이미지에 그려서, 커서만 보면 제목 막대처럼 놓을 수 없는 곳에 머물 때에야 펼쳐졌다. 창 끌기·글자 선택은 커서가 그대로라 걸러진다.
시험해 본 것(2026-11-11 탐침): 탐색기 `EVENT_OBJECT_DRAGSTART`·`EVENT_SYSTEM_DRAGDROPSTART` 는 오지 않는다, 드래그 커서 핸들은 앱·때마다 다르다(그래서 "보통 커서가 아니다"로 판정). 탐색기에서 끌자마자 펼쳐지는 것은 사용자가 확인했다. 설정 스위치는 아직 없다(늘 켜짐), 단축키와 같은 이유로 시작 3초 뒤 UI 스레드 밖에서 건다.
macOS(드래그 보드 `NSPasteboard .drag` 의 changeCount)·Linux X11(XFixes 로 `XdndSelection` 주인 변경)은 가능할 것으로 보지만 아직 없다. Wayland 는 막혀 있다.

## 정책 편집(룰 메이커)
홈 창은 **보기 전용**이고 편집은 별도 창에서 한다(JSON 을 직접 고치지 않아도 되게 폼으로). 지금은 **앱 편집 창**(`Views/AppsEditorWindow`: 왼쪽 앱 목록 + 오른쪽 폼 — 이름·실행 파일·인자)만 있고,
홈 창 "앱" 카드의 [앱 편집]과 빈 상태의 [앱 추가]로 연다. 저장·삭제는 `PolicyStore.UpsertAppAsync/RemoveAppAsync`(임시 파일에 쓰고 교체, 사용자가 적은 모르는 키는 보존, 깨진 파일은 쓰지 않음).
앱 ID 는 규칙이 가리키는 이름이라 만들 때만 정하고 바꾸지 않으며(`AppRules`), 지울 때 그 앱을 쓰는 규칙은 지우지 않고 그 규칙의 앱 목록에서만 뺀다(앱이 하나도 안 남으면 그 규칙은 운영체제 기본 방식으로 열린다). 정책을 바꾸면 `App.NotifyPolicyChanged()` 로 홈 창 등이 다시 읽는다.
**규칙 편집 창**(`Views/RulesEditorWindow`, 홈 창 "규칙" 카드의 [규칙 편집]으로 연다)은 네 가지 대상 — 드라이브 · 폴더 · 파일 형식 · 그 밖의 파일 — 을 왼쪽 목록으로 고르고, 대상마다 연결한 앱(0~10개, 순서 바꾸기·빼기·등록된 앱에서 추가)을 고친다. 등록되지 않은 앱은 [다른 앱 찾아보기…]로 파일을 골라 바로 연결할 수 있다 — 이름은 파일 이름에서 정하고(`AppRules.SuggestId`), 같은 실행 파일이 이미 있으면 그 앱을 쓰며, 새 앱은 규칙을 **저장할 때** 정책의 `apps` 에 등록된다(저장하지 않으면 남지 않는다).
파일 형식 구역은 확장자 규칙 목록 + 묶음 칩(누르면 그 묶음의 확장자가 들어가고 빠진다) + 확장자 입력칸이며, 저장 전에 `RuleCheck`로 겹침·한도·없는 앱을 보여 준다(저장할 때 서비스가 한 번 더 막는다). 규칙 ID 는 사용자가 정하지 않는다(묶음과 똑같으면 묶음 이름, 아니면 `ext-첫확장자`). 규칙 모델은 아래.

**실행 취소(한 단계)**: 편집 창의 저장·삭제와 "항상 이렇게 열기"는 `PolicyStore.UndoAsync` 로 되돌릴 수 있다(앱을 끌 때까지, 마지막 변경 하나). 알림에 [실행 취소]가 붙고(`PolicyNotices.Saved`), 홈 창 정책 카드에 [마지막 변경 되돌리기]가 있다. 한 번 더 누르면 다시 실행. 그 뒤 파일을 손으로 고쳤으면 그 수정을 덮어쓰지 않도록 거절하고, [기본 정책 다시 만들기]는 기록을 비운다.

## 규칙 모델 (정책 파일 schema 2)
```
{ "schema": 2, "os": "windows",
  "apps":  { "<앱 ID>": { "command": "...", "args": ["{path}"] } },
  "rules": [ { "id": "...", "when": { "kind": "drive" | "folder" | "file" | "extension", "extensions": ["png"] }, "open": ["<앱 ID>", ...] } ] }
```
대상은 **네 가지**(`RuleKind`): 드라이브 · 폴더 · 그 밖의 파일(`file` = 기본 앱) · 확장자 묶음(`extension`). 드라이브·폴더·파일 규칙은 하나씩만, 확장자는 어느 규칙에서든 한 번만 나올 수 있다(`RuleCheck`가 저장을 막는다).
**Git 저장소 규칙은 없다**: 폴더는 폴더 하나, 저장소를 어떻게 다룰지는 지정한 앱이 정한다. 이름 패턴 규칙도 없다.
규칙 하나는 앱을 0~10개 가진다(`Rule.Choices` ← JSON `open` 배열, `PolicyLimits.MaxAppsPerRule`): 1개면 바로 열고, 2개 이상이면 **그 앱들만** 독에서 고르게 하고(`Ask.Candidates` → `NeedsChoice.Candidates` → `RoutePlan.ChoiceApps()`, 여러 항목이면 교집합), 0개면 **운영체제 기본 방식**으로 연다 — 카탈로그의 `default`(Windows 탐색기 · macOS Finder(`open`) · Linux `xdg-open`, `PolicyDocument.DefaultApp`)이고 정책의 `apps` 에 등록하지 않아도 늘 쓸 수 있다. 어느 규칙에도 안 맞는 항목도 마찬가지라 아무 설정이 없어도 OS 가 하는 대로 동작한다. 등록된 앱 전부를 보여 주며 묻지는 않는다(폴더에 pdf 앱이 뜨면 안 된다). 항목마다 겹치는 앱이 없으면 독이 "종류별로 따로 놓아 달라"고 알린다. 기본 정책은 드라이브 → 파일 관리자, 폴더 → 파일 관리자·터미널 중에서 고르기(있는 OS 만), 파일 → 기본 앱이다.
정책의 규칙은 255개까지(`PolicyLimits.MaxRules`) — 읽을 때는 넘어도 지우지 않고 경고만, 편집할 때만 막는다. 모양이 틀린 규칙·앱은 건너뛰고 경고(`PolicyDocument.Warnings`), schema 가 다르면 파일 전체를 못 읽은 것으로 보고 기본 정책을 쓴다(`IsFallback`, 홈 창의 [기본 정책 다시 만들기]).
확장자 묶음은 `ExtensionGroups`(이미지·음악·영상·PDF·문서·스프레드시트·프레젠테이션·압축·텍스트·코드, 한 확장자는 한 묶음에만) — 저장은 확장자 목록이라 묶음 정의가 바뀌어도 저장한 규칙은 그대로다.
저장할 때 규칙은 구체적인 것이 위로 정렬된다(`RuleOrder`: 확장자 → 드라이브·폴더 → 그 밖의 파일). `PolicyStore` 의 `UpsertRuleAsync`/`RemoveRuleAsync`(편집), `RememberAsync`("항상 이렇게 열기": 드라이브·폴더는 있는 규칙의 앱을 바꾸고, 확장자는 다른 규칙에서 빼서 `auto-ext-확장자` 로 옮긴다)가 이것을 한다. 앱을 지우면 규칙은 지우지 않고 그 규칙의 앱 목록에서만 빠진다.

## 한 번에 하나만 (단일 실행)과 설치
앱은 하나만 뜬다(`SingleInstance`, `Program.Main`): 이름 있는 뮤텍스(`AppIdentity.Id`)를 먼저 잡은 쪽이 본체이고, 나중에 실행한 쪽은 본체에 **보이기** 신호(Windows 의 이름 있는 이벤트 — 독이 숨어 있으면 보인다)를 보내고 바로 끝난다. 다른 OS 는 신호 없이 조용히 끝난다.
`JacksBean.exe --quit` 는 떠 있는 앱에 **종료**를 알린다(없으면 아무것도 안 한다) — 설치 프로그램이 쓴다. 확인용 `--snapshot`·`--tool` 은 단일 실행을 건너뛴다.
Windows 설치 프로그램(`installer/windows/app.iss`)은 트레이에 숨어 있는 앱을 Setup 의 기본 감지(Restart Manager)가 놓치므로 `CloseApplications=no` 로 끄고 **직접** 멈춘다([Code] `StopRunningApp`): 뮤텍스가 있으면 `--quit` 로 정상 종료를 요청하고 몇 초 기다린 뒤, 남은 `JacksBean.exe` 는 `taskkill /F`(뮤텍스·`--quit` 이 없던 옛 버전용). 설치·제거 모두. 뮤텍스 이름(`art.zoomon.jacksbean.avalonia`)은 `SingleInstance` 와 `.iss` 가 같아야 한다. **Inno Setup 이 이 PC 에 없어 `.iss` 는 컴파일해 보지 못했다 — 릴리스 워크플로에서 처음 돈다.**

## 알려진 문제 (다른 PC 에서 이어 볼 때)
- **시작 직후 알약 위에 대기 커서·유휴 CPU 상승(2026-11-10 해결)**: 설정 `global_hotkey` 가 켜진 채 시작하면 NativeAOT 설치본에서 간헐적으로(6번 중 5번) UI 가 멈춘 듯했다. 같은 데이터로 6번씩: 즉시 등록 5/6, 단축키 끔 0/6, **3초 뒤 등록 0/6** → `App.OnFrameworkInitializationCompleted` 가 단축키를 3초 뒤에 등록한다(등록은 되는 것을 확인). **진짜 원인(시작 중 `WindowsGlobalHotkey.Register` 의 `ready.Wait()` 가 UI 스레드를 막는 경합으로 의심)은 아직 모른다** — 단축키를 UI 스레드가 아닌 곳에서 등록하게 바꾸거나 메시지 전용 창으로 옮기면 근본 해결될 수 있다. 재현: 설치본/AOT 게시본을 실제 `%APPDATA%\JacksBean` 복사본으로 실행해 9초 뒤 알약 위로 커서를 옮겨 `GetCursorInfo` 가 IDC_WAIT 인지 본다(디버그 JIT 빌드와 `--tool` 실행은 재현되지 않았다).
- 설치 프로그램 `.iss` 는 Inno 가 없는 PC 에서 컴파일해 보지 못했다(릴리스 워크플로에서 처음 돈다).

## 멀티 윈도우와 내장 도구
- 독은 항상 떠 있고, 홈·설정·도구는 **별도 창**이다. 종료는 독 메뉴의 "종료"(`ShutdownMode.OnExplicitShutdown`).
  **알약을 펼쳐도 콩은 제자리**: 콩은 정원일 때의 자리(`_idleLeft`)에 그대로 있고 창은 콩의 반대쪽으로 자란다(`GrowsRight`: 화면 왼쪽 절반이면 오른쪽으로 `콩 글자`, 오른쪽 절반이면 왼쪽으로 `글자 콩`). 저장하는 독 위치(`dock_position.right`)는 정원 크기일 때의 오른쪽 끝이다.
- 정책의 앱 `command`가 `jackbean:<id>`면 프로세스를 띄우지 않고 `ToolRegistry`가 `IBuiltInTool.CreateWindow(path)`로 창을 연다(파일 하나당 창 하나).
  텍스트 에디터·PDF 뷰어·압축 도구는 `IBuiltInTool`을 구현해 `App.OnFrameworkInitializationCompleted`에서 `Tools.Register`한다. 도구: `image-viewer`, `audio-player`(비디오 플레이어와 같은 방식 — OS 웹뷰가 재생, 형식은 웹뷰가 아는 것만), `video-player`(OS 웹뷰가 파일을 직접 재생 — `Tools/WebFileWindow` 를 PDF 뷰어와 공유; 웹뷰가 아는 형식만, 안 되면 위쪽 띠의 [기본 앱으로 열기]; 컨트롤은 웹뷰의 것), `archive`(zip 풀기·압축하기 — `Services/Archive/ArchiveService`, 표준 라이브러리만; 하나의 .zip 이면 풀기 창, 그 밖의 항목은 압축하기 창; 이미 있는 파일은 덮어쓰지 않고 멈추고 폴더 밖으로 나가는 zip 항목은 거절), `pdf-viewer`(OS 웹뷰 `NativeWebView` 로 PDF 를 연다 — WebView2 데이터 폴더는 `%LOCALAPPDATA%\JacksBean\WebView2`, 웹뷰가 없거나 실패하면 [기본 앱으로 열기]), `text-editor`(AvaloniaEdit + TextMate 구문 강조, 5MB 한도, UTF-8·BOM·줄바꿈 보존, 찾기·바꾸기·줄 이동; 파일 로직은 `Services/Text`). 같은 도구로 같은 파일을 다시 열면 열려 있는 창을 앞으로 가져온다(`ToolRegistry`).
  **여러 항목을 한 번에**: 앱의 `args` 에 `{paths}` 가 있으면(`AppLauncher.AcceptsMany`) 같은 앱으로 열 항목을 모아 **한 번만** 띄우고 경로를 인자 여러 개로 펼친다(`ExpandArgsMany`, `DropRouter` 가 앱별로 묶음). `{path}` 만 있는 앱은 항목마다 따로. 내장 도구는 `IBuiltInTool.CreateWindow(IReadOnlyList<string>)` 로 받는다(기본은 첫 항목만).
  **도구 공통 조건**: 등록은 가벼운 팩토리만, 무거운 초기화·스타일 로드(`EditorStyles`)는 `CreateWindow` 안에서 — 안 쓸 때 메모리·시작 시간이 늘지 않아야 한다. 정책에 연결하려면 앱의 `command` 를 `jackbean:text-editor` 로 적는다— **내장 도구는 정책 파일에 적지 않아도 앱 목록에 늘 있다**(`KnownApps.BuiltInTools` → `PolicyDocument.Apps` 가 더함, `IsImplicitApp`; 합치기 복구도 이 앱을 있는 것으로 본다). 새 기본 정책은 이미지(`png jpg jpeg gif webp bmp ico`) → 이미지 뷰어, `pdf` → PDF 뷰어(Linux 제외), `zip` → 압축 도구, `video`(`mp4 m4v webm mov`) → 비디오 플레이어(Linux 제외), `audio`(`mp3 wav flac aac m4a ogg oga opus`) → 오디오 플레이어(Linux 제외), 텍스트·코드 묶음 → 에디터 규칙(`images` `pdf` `video` `audio` `zip` `text` `code`)과 폴더 규칙에 압축하기(`folders`: 파일 관리자·터미널·압축하기 중 고르기)를 포함한다(이미 있는 정책 파일은 그대로 — 새로 만들거나 [기본 정책 다시 만들기]를 할 때만).
  형제 앱에 에디터(`EditorWindow`)·뷰어(`ViewerWindow`)·압축(`ArchiveService`)이 이미 있으니 새로 만들지 말고 가져온다.

## 규약 적용
- **색·글꼴·크기는 리소스로만 읽는다**: `AppBg AppSurface AppSurfaceHi AppStroke AppStrokeStrong AppTextHi AppTextMid AppPrimary AppOnPrimary AppAccent AppDanger AppCursor AppHover`,
  `AppFont`, `FsBody FsMid FsSmall FsTitle`(글자 크기 배율 적용). `{DynamicResource}`/`GetResourceObservable`로 읽고 색 값을 직접 쓰지 않는다. 적용은 `ThemeService.Apply(settings)`.
- **문구**: `IAppStrings`(인터페이스 → `KoreanStrings` → `EnglishStrings` 순으로 모두 추가, 빠뜨리면 컴파일 오류). 코드는 `Strings.Current`, XAML은 `{DynamicResource Str.*}`(새 문구를 XAML에서 쓰면 `Strings.PublishResources`에 더한다).
- **글꼴(fonts.md)**: Gowun Dodum 400 번들 + 설정에서 시스템 글꼴 선택. 파일 이름·경로는 `user` 클래스(시스템 글꼴), 고정폭은 `mono`. 메모 내용과 적는 칸은 `memo` 클래스·`AppMemoFont`·`FsMemo`/`FsMemoSub`(설정 "메모" 구역의 `memo_font_family`, 기본은 시스템 글꼴 · `memo_text_scale`, `text_scale` 에 곱한다). 겉모습 설정을 더하면 `App.ApplyAppearance` 의 비교에도 넣는다(빠뜨리면 다시 켤 때까지 안 바뀐다).
- **앱 아이콘**: 메모 뒤에서 고개를 내민 고양이(펫 `cat.svg` 의 머리) + 메모의 발자국(사용자가 시안에서 고름). `uv run --with pillow python tool/icon/make_memopaw_icon.py`(macOS — swift 로 SVG 를 그린다)가 `assets/icon/`·`app_icon.ico/png`·`tray_icon{,_mac}.png`·`installer/{macos,linux}` 를 모두 만든다 — 결과 이미지는 손으로 고치지 않는다. **작은 곳(트레이, ico 의 24px 이하)은 발자국만** 쓴다. macOS 메뉴 막대는 단색 템플릿 그림이라 색을 OS 가 정한다. 독의 `dock_icon.png`(콩)는 별개다.
- **아이콘(icons.md)**: Phosphor Duotone 하나(`Icons/DuoIcon`). 쓸 아이콘은 `scripts/gen-phosphor-icons.py`의 `ICONS`에 더하고 다시 돌린다(`PhosphorIcons.g.cs`는 직접 고치지 않는다). 단, `+` `x` `✓` 같은 단순 기호는 18px 에서 채움 사각형이 윤곽을 흐리므로 `OUTLINE_ONLY` 에 넣어 **윤곽 층만** 쓴다(규약 "Duotone 하나로 통일"의 이 앱 한정 예외 — 같은 duotone 파일의 윤곽 층이라 선 모양은 같다).
- **설정**: 저장 키 `theme_mode accent_palette text_scale app_locale ui_font_family memo_font_family memo_text_scale memo_sync_account memo_sync_last_at memo_auto_sync window_placement dock_position global_hotkey sync_repo sync_login sync_last_at startup_tips startup_tips_next dock_dropped_once recent_history pet_enabled pet_kind pet_pinned pet_pin_minutes pet_pinned_until pet_position`. `SettingsController.Update(...)`로 바꾸면 바로 적용·(모아서)저장되고 열린 모든 창이 따라온다.
- **창 위치**: 홈 창은 `PlacementMath`로 기억·복원(window-placement.md), 새 독립 창은 `WindowPlacementHelper.OpenNear`.
- **창 제목**: 홈 창(앱 창)은 `Memopaw`, 그 밖의 보조 창·대화상자는 항상 `창 이름 — Memopaw`(`WindowTitle.Of`). 새 창을 만들면 이것으로 제목을 정한다.
- **제목 표시줄과 앱 바**: 규약 `title-bar.md`를 적용했다(2026-12-30). OS가 그리는 제목 표시줄을 `Platform/TitleBarStyle`(규약 템플릿 사본)이 바로 아래 면과 같은 색으로 칠하고, 창 테두리는 구분선 색을 섞은 색이다. 홈 창과 텍스트 에디터만 제목을 숨긴다. 앱 바의 포커스 물들임은 없앴다. 독·펫·스낵바·대화상자는 OS 제목 표시줄이 없어 대상이 아니다. 새 OS 창을 만들면 생성자에서 `TitleBarStyle.Attach`를 부른다. macOS는 **미확인**, Linux는 그대로다.
- **단축키**: 설정 ⌘,/Ctrl+, · 정보 F1 · 새로 고침 F5/⌘R · 창 닫기 ⌘W · 대화상자 Esc. macOS 메뉴 막대에 정보·설정·종료.
- **업데이트**: 형제 앱과 같은 흐름(`Services/Updates` + `App/Updates`). 시작 5초 뒤, 그리고 켜져 있는 동안 계속 하루 1회 자동 확인(`UpdateSchedule` 이 1시간마다 24시간이 지났는지 본다). 알림은 홈 창이 있으면 대화상자, **펫만 있으면 펫 위의 말풍선**(`UpdateBubble` — [자세히]가 대화상자를 열고 X 는 "나중에"; 저절로 닫히지 않고 포커스를 가져가지 않는다; 떠 있는 동안 펫은 `PetWindow.Talk` 로 제자리에 머물고 손으로 옮기면 말풍선이 따라간다; 펫이 숨거나 파일을 받으면 닫혔다가 다시 나오면 또 알린다), 독이면 독에 대화상자. 숨겨 두었으면 나타날 때까지 기다린다, 정보 창의 [업데이트 확인]. 서버 주소는 `AppUpdateServer`(`-p:AppUpdateServer=`로 바꿈, 빈 값이면 끔).

## 빌드·테스트·실행
```
dotnet build JackBean.slnx
dotnet test JackBean.slnx
dotnet run --project src/JackBean.App            # --home --board --settings --about 로 그 창도 함께 띄움, --tool <id> <파일> 로 내장 도구를 바로 엶
./scripts/publish-aot.sh                          # NativeAOT 게시 → publish/aot/JacksBean (의존성을 더할 때마다 확인)
dotnet src/JackBean.App/bin/Debug/net10.0/JacksBean.dll --snapshot <폴더>   # 모드·색·크기·언어를 바꿔 가며 창을 PNG 로 저장(설정·정책은 매번 새 임시 폴더 — 실제 설정을 건드리지 않는다)
```
테스트 751개(Domain 298 · Services 439 · Data 14, 조사 기록 `docs/TEST_AUDIT.md`). 앱이 실행 중이면 실행 파일이 잠기므로 `dotnet test tests/<프로젝트>`로 개별 실행.

## VS Code 프로필 도구 (`vscode-profile`, Windows 전용·선택)
Code Profiler(Flutter)를 옮긴 내장 도구. 프로젝트 폴더를 분석해 VS Code 프로필·확장·`.vscode/settings.json` 을 추천하고, 확인을 받아 적용한 뒤 `code --profile` 로 연다.
- **꺼짐이 기본**: 설정 `vscode_profile_enabled`(설정 창 "VS Code 프로필" 구역, Windows 만). 꺼져 있으면 홈의 앱 타일·앱 편집 목록·규칙의 앱 고르기에서 숨기고(`App.IsHiddenApp`), 규칙이 연결돼 있어도 실행하면 안내와 함께 실패한다(`App.OpenBuiltIn`). 기본 정책·정책 스키마(2)는 건드리지 않는다. `code.cmd` 경로는 `vscode_path`(비우면 자동 탐지).
- 구조: Domain `CodeProfiles/`(규칙·분석·추천·JSONC·병합·diff, 순수) → Services `CodeProfiles/`(스캔·프로세스·`VsCodeCli`·설정 파일·`CodeProfileService`·화면 상태 `CodeProfileFlow`) → App `Tools/{VsCodeProfileTool,CodeProfileWindow}`. 규칙은 JSON(`DefaultProfileRules`, 사용자 규칙은 `code-profile-rules.user.json`), 기억은 `code-profile-projects.json`(이 PC 전용, 동기화 안 함).
- **사용자 규칙 편집**: 별도 편집 화면은 없다. 설정 창의 [규칙 파일 열기]가 `code-profile-rules.user.json` 이 없으면 빈 틀(`CodeProfileRulesStore.EnsureUserFileAsync`, 있으면 건드리지 않음)을 만들어 내장 텍스트 에디터로 연다. 분석할 때마다 파일을 다시 읽으므로 저장하면 다음 분석부터 반영되고, 잘못된 JSON 이면 분석이 파일 경로·줄 번호와 함께 실패한다. 이 파일의 GitHub 동기화는 아직 없다.
- **빠른 경로(`IQuickTool`)**: 이 폴더에 적용해 둔 프로필이 VS Code 에 아직 있으면 창 없이 바로 연다. 처음 보는 폴더·사라진 프로필이면 설정 창, 유형을 알 수 없는 폴더면 [프로필 없이 열기]. 앱의 `args` 가 `{paths}` 라 여러 폴더를 놓으면 **첫 번째만** 처리하고 알린다.
- **VS Code CLI 사실**: 프로필 생성 명령이 없다 — 새 이름으로 폴더를 열면 빈 프로필이 만들어지고(그 뒤 1초 간격·60초 폴링), `--install-extension` 은 있는 프로필에만 된다. `code.cmd` 는 **셸 없이** 직접 실행하고(공백 경로·프로필 이름), 셸 특수문자(`& | < > ^ % "` 등)가 든 인자는 거부한다. VS Code 의 사용자 데이터 폴더에는 **절대 쓰지 않는다**. 출력은 UTF-8 로 읽고 안 되면 OEM 코드 페이지(cp949)로 다시 읽는다. 성공 중의 Node 경고(stderr `DEP0169`)는 실패가 아니다(로그에서 실패했을 때만 빨갛게).
- 프로젝트 파일(`.vscode/settings.json`)은 쓰기 전에 diff 를 보여 주고, 기존 파일은 `.bak.<타임스탬프>` 로 백업, 주석이 사라지면 경고한다.
- macOS·Linux 는 이 도구를 등록하지 않는다(맥에서 따로 구현).

## 확인 상태
- 설정·정보·홈 창은 `--snapshot` PNG 로 라이트/다크/고대비/색 구성/영어/글자 크기를 확인했고(열린 창에 즉시 반영), NativeAOT 게시본이 뜨고 정책 파일을 만드는 것까지 확인했다.
- **못 본 것**: 실제 파일 드롭·물어보기 목록, 최근 작업 목록의 macOS·Linux 클릭 판정, 독 끌기·위치 기억, 여러 모니터, Windows/Linux, 업데이트 흐름(서버에 이 앱이 아직 없다), 설정 창 좁은 배치(<700).
- **화면 펫**: macOS 에서 창 가장자리에 앉고 걷고 떨어지는 것(창 좌표로 측정), 놓은 뒤 독 ↔ 펫 전환(`--snapshot` 의 `pet.txt`), NativeAOT 실행을 확인했다. **못 본 것**: 마우스로 집어 던지기·쓰다듬기, Finder 에서 실제로 끌어다 놓기, 여러 모니터, 전체 화면 앱 위, Windows·Linux 전부.
- **업데이트 말풍선**: Windows 에서 가짜 서버로 확인 → 말풍선 → [자세히] → 대화상자 → [나중에] 뒤 펫이 다시 움직이는 것을, `--snapshot`(`bubble-*.png`, `pet.txt`)으로 자리·따라가기·펫을 숨기면 닫히기를 확인했다. **못 본 것**: 마우스로 끌 때의 움직임, 하루를 실제로 켜 두기, 배율이 다른 여러 모니터, macOS·Linux.
- **고양이·강아지**(시안 SVG 4종): Windows 에서 `--snapshot` 으로 모든 자세·기분과 창 하나가 그 자리에서 바뀌는 것을, NativeAOT 게시본에서 같은 그림이 나오는 것을 확인했다. 그 전 그림은 macOS 에서 창 하나가 그 자리에서 콩 → 고양이 → 강아지로 바뀌는 것을 창 좌표(`pet.txt`)로 확인했다. **못 본 것**: 움직이는 모습(정지 그림만), 마우스 조작, 실제 파일 드롭, macOS·Linux 의 새 그림.
- **VS Code 프로필 도구에서 못 본 것**: 실제 VS Code 로 처음부터 끝까지(프로필 생성 → 확장 설치 → 열기), 새 프로필 창이 먼저 열린 뒤 설치한 확장이 **재시작 없이 활성화되는지**, 60초 폴링이 느린 PC 에서 충분한지, 독에 폴더를 놓는 경로(규칙 연결), 빠른 경로가 프로필이 사라진 경우 설정 창으로 이어지는 것(시험은 서비스 단위로만 했다).

## 아직 없는 것
정책 GitHub 동기화, 트레이·전역 단축키, 다른 앱의 드래그 감지(macOS·Linux — Windows 는 시험 중),
데모 GIF. 설치 파일(`installer/`)·릴리스 워크플로(`.github/workflows/release.yml`)·README 는 작성했지만 Windows AOT 게시만 확인했고 Inno/Linux/macOS/워크플로는 아직 돌려 보지 않았다.
