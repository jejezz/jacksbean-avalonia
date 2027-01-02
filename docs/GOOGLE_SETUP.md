# Google 로그인 등록 (한 번만)

동기화가 Google Drive 를 쓰려면 Google Cloud 에 앱을 등록하고 그 값을 빌드에 넣어야 한다. 화면의 이름은 바뀔 수 있다.

## 1. 프로젝트

<https://console.cloud.google.com/> 에서 새 프로젝트(예: `jacksbean`)를 만들고 **API 및 서비스 → 라이브러리**에서 **Google Drive API** 를 켠다.
나중에 클라이언트를 더 만들어도 이 프로젝트 안에 만든다 — 앱이 볼 수 있는 파일이 프로젝트마다 따로일 수 있다.

## 2. Google Auth Platform

1. [개요](https://console.cloud.google.com/auth/overview) → 시작: 앱 이름 `Memopaw`(지금 등록된 이름은 `Jack’s Bean` — 릴리스 전에 [브랜딩](https://console.cloud.google.com/auth/branding)에서 고친다), 대상은 **외부(External)**.
2. [데이터 액세스](https://console.cloud.google.com/auth/scopes): `https://www.googleapis.com/auth/drive.file` **하나만**.
3. [브랜딩](https://console.cloud.google.com/auth/branding):

| 항목 | 값 |
|---|---|
| 로고 | **비워 둔다** (올리면 확인 절차가 필요해질 수 있다) |
| 홈페이지 | `https://c-a3f19c04.rtc.zoomon.art/repos/en/apps/jacksbean/` |
| 개인정보처리방침 | `https://c-a3f19c04.rtc.zoomon.art/repos/en/apps/jacksbean/privacy/` |
| 서비스 약관 | `https://c-a3f19c04.rtc.zoomon.art/repos/en/apps/jacksbean/terms/` |
| 승인된 도메인 | `zoomon.art` |

세 페이지의 원본은 `introduce-public-repos` 저장소의 `content/apps/jacksbean*.json` 이다. 앱이 다루는 데이터가 바뀌면 함께 고친다.

4. [대상](https://console.cloud.google.com/auth/audience) → **앱 게시**. "테스트" 로 두면 로그인이 7일마다 풀린다.

## 3. 클라이언트

[클라이언트](https://console.cloud.google.com/auth/clients) → 만들기 → **데스크톱 앱** 하나. Windows·macOS·Linux 가 함께 쓴다. 리디렉션 주소는 등록하지 않는다.
**보안 비밀번호는 만든 직후에만 전체를 볼 수 있다.** 바로 아래로 옮긴다.

## 4. 값 넣기

```bash
cp dart_defines.local.example.json dart_defines.local.json   # 처음 한 번. 값을 채운다 (git 제외 파일)
bash tool/build_secrets.sh push                              # 비공개 저장소 app-build-secrets 에 올린다
gh secret set DART_DEFINES_LOCAL_JSON < dart_defines.local.json   # GitHub Actions 릴리스 빌드용
```

그 뒤로는 어떤 PC 에서 어떤 방법으로 빌드해도 `Directory.Build.targets` 가 값을 찾아 넣는다(순서와 동작은 그 파일의 설명).
### 메모의 값

메모는 폰 앱 Notes2Hub 와 같은 파일을 봐야 해서 **Notes2Hub 프로젝트의 데스크톱 클라이언트**를 쓴다. 새로 등록할 것은 없다.
PC 에서는 빌드가 `app-build-secrets` 의 `notes2hub-flutter` 칸을 `dart_defines.notes.local.json`(git 제외)으로 받아 온다. GitHub Actions 에는 한 번 등록한다 — 없으면 릴리스 빌드가 멈춘다.

```bash
gh secret set NOTES_DART_DEFINES_LOCAL_JSON < dart_defines.notes.local.json
```

값이 바뀌었으면 `dart_defines.notes.local.json` 을 지우고 다시 빌드한다.

값을 바꿨으면 이미 파일이 있는 PC 에서는 `bash tool/build_secrets.sh pull --force`.
