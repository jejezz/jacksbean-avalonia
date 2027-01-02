# 테스트 조사 기록

- 조사한 날짜와 커밋: 2027-01-01, `50cd601`(v0.11.0) — 테스트 667개 모두 통과(Windows).
- 다음부터는 이 커밋 뒤에 바뀐 부분과 그때의 변경에 걸린 테스트만 본다.

## 조사 방법
1. OS 의존: `OperatingSystem.Is…` 조건, 레지스트리·셸·Windows 경로를 쓰는 테스트를 검색했다. 릴리스 워크플로는 Windows·Linux·macOS 에서 세 테스트 프로젝트를 모두 돌리고, v0.11.0 실행이 성공했다.
2. 없어진 기능: `src` 에서 정의 말고는 쓰는 곳이 없는데 테스트가 부르는 공개 이름을 스크립트로 찾았다(이름만 비교하므로 같은 이름이 다른 곳에 있으면 놓친다).

## 결과
- OS 의존 테스트는 모두 조건이 있다(전역 단축키, 시작 프로그램, 자격 증명, 프로세스 실행, 드래그 감지). `Skip` 표시가 아니라 처음에 `return` 하는 방식이라 다른 OS 에서는 "통과"로 센다.
- 없어진 기능을 검사하는 테스트는 찾지 못했다. 앱이 직접 쓰지 않고 테스트만 부르는 이름: `CodeProjectMemory.ForgetAsync`, `TextSearch.IsValidRegex`, `DragWatcher.IsStarted`, `SettingsMerge` 의 `Segments`, `CodeProfileService` 의 `Cli`·`Memory`, `MemoryUpdateStateStore`(시험용 저장소).
- 고친 것: 없음. 지울 후보: 없음(위 이름들은 있는 기능의 일부이거나 시험을 위한 것).

## 그 뒤의 변경
- 2027-01-01 업데이트 말풍선: `BubblePlacementTests`(6), `UpdateScheduleTests`(2)를 더했다 — 675개.
