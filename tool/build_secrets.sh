#!/usr/bin/env bash
#
# 빌드에 넣는 값(dart_defines.local.json)을 비공개 저장소 한 곳에서 주고받는다.
# 여러 앱이 이 파일을 똑같이 쓴다: 저장소의 <앱 저장소 이름>/dart_defines.local.json 이 그 앱의 값이다.
#
#   tool/build_secrets.sh pull            받아 온다 (이 PC의 값이 다르면 멈춘다. --force 로 덮어쓴다)
#   tool/build_secrets.sh pull --missing  파일이 없을 때만 받아 온다 (빌드 스크립트가 부른다)
#   tool/build_secrets.sh push            이 PC의 값을 올린다
#   tool/build_secrets.sh status          같은지 비교한다
#
# GitHub CLI 로그인(gh auth login)이 필요하다. 값은 화면에 출력하지 않는다.

set -euo pipefail

STORE="${BUILD_SECRETS_REPO:-jejezz/app-build-secrets}"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
NAME=dart_defines.local.json
FILE="$ROOT/$NAME"

die() { echo "[build_secrets] $*" >&2; exit 1; }
say() { echo "[build_secrets] $*" >&2; }

CMD="${1:-}"
OPT="${2:-}"
case "$CMD $OPT" in
  "pull " | "pull --force" | "pull --missing" | "push " | "status ") ;;
  *) sed -n '3,12p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//' >&2; exit 2 ;;
esac
if [ "$OPT" = --missing ] && [ -f "$FILE" ]; then exit 0; fi

command -v gh >/dev/null || die "GitHub CLI(gh)가 없습니다: https://cli.github.com"
gh auth status >/dev/null 2>&1 || die "GitHub에 로그인하지 않았습니다: gh auth login"

APP="$(basename "$(git -C "$ROOT" remote get-url origin)" .git)"
API="repos/$STORE/contents/$APP/$NAME"

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

# 저장소의 값을 $TMP/remote 에 받는다. 0 = 받음, 1 = 아직 없음. 그 밖의 실패는 멈춘다.
fetch() {
  if gh api "$API" -H 'Accept: application/vnd.github.raw' >"$TMP/remote" 2>"$TMP/err"; then return 0; fi
  gh api "repos/$STORE" --silent 2>/dev/null || die "$STORE 저장소를 열 수 없습니다 (권한이나 네트워크를 확인하세요)"
  grep -q 'HTTP 404' "$TMP/err" || die "받지 못했습니다: $(head -1 "$TMP/err")"
  return 1
}
same() { cmp -s <(tr -d '\r' <"$TMP/remote") <(tr -d '\r' <"$FILE"); }

case "$CMD" in
  pull)
    fetch || die "$STORE 에 $APP 의 값이 없습니다. 값이 있는 PC에서 먼저 push 하세요."
    if [ -f "$FILE" ]; then
      if same; then say "이미 최신입니다."; exit 0; fi
      [ "$OPT" = --force ] || die "이 PC의 $NAME 이 저장소와 다릅니다. 저장소 값으로 덮어쓰려면 pull --force, 이 PC의 값을 올리려면 push."
    fi
    (umask 077 && cp "$TMP/remote" "$FILE")
    say "$NAME 을 받았습니다."
    ;;
  push)
    [ -f "$FILE" ] || die "$NAME 이 없습니다."
    if LC_ALL=C grep -q '[^[:print:][:space:]]' "$FILE"; then die "$NAME 에 견본 글(한글)이 남아 있습니다. 실제 값을 넣거나 \"\" 로 비우세요."; fi
    grep -qE '"[A-Z0-9_]+"[[:space:]]*:[[:space:]]*"[^"]+"' "$FILE" || die "$NAME 에 값이 없습니다."
    [ "$(gh api "repos/$STORE" --jq .private)" = true ] || die "$STORE 가 비공개 저장소가 아닙니다. 올리지 않습니다."
    SHA=""
    if fetch; then
      if same; then say "이미 같습니다."; exit 0; fi
      SHA="$(gh api "$API" --jq .sha)"
    fi
    # 값이 명령줄에 드러나지 않도록 파일로 넘긴다.
    {
      printf '{"message":"%s: update build values","content":"' "$APP"
      base64 <"$FILE" | tr -d '\r\n'
      printf '"'
      [ -z "$SHA" ] || printf ',"sha":"%s"' "$SHA"
      printf '}'
    } >"$TMP/body"
    gh api -X PUT "$API" --input - --silent <"$TMP/body" || die "올리지 못했습니다."
    say "$STORE 에 $APP 의 값을 올렸습니다."
    ;;
  status)
    if ! fetch; then say "$STORE 에 $APP 의 값이 없습니다."; exit 1; fi
    [ -f "$FILE" ] || { say "이 PC에 $NAME 이 없습니다. pull 로 받으세요."; exit 1; }
    if same; then say "이 PC와 저장소의 값이 같습니다."; else say "이 PC와 저장소의 값이 다릅니다."; exit 1; fi
    ;;
esac
