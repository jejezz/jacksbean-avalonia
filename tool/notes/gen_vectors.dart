// 폰 앱(notes2hub-flutter)의 메모 코드로 공용 시험 데이터를 만든다 → tests/vectors/notes.json
// 데스크톱(C#)의 `NoteVectorTests` 가 같은 결과를 내는지 본다. 메모 형식을 고치면 다시 만든다:
//   dart --packages=<notes2hub-flutter>/.dart_tool/package_config.json tool/notes/gen_vectors.dart > tests/vectors/notes.json
import 'dart:convert';
import 'dart:io';

import 'package:notes2hub/notes/note.dart';

const _head = '---\nid: n1\ncreated: 2026-10-04T12:00:00.000Z\nupdated: 2026-10-04T13:00:00.123456Z\n';

const _raw = {
  '기본': '$_head---\n# 제목\n\n둘째 줄\n---\n본문 속 구분선',
  '모든 항목': '${_head}bookmarked: true\nremind: 2026-10-05T00:30:00.000Z\ndeleted: 2026-10-06T00:00:00.000Z\n---\n글',
  '모르는 항목 보존': '${_head}color: red\ntags:\n  - a\n  id: nested\n---\nbody',
  '항목 순서가 달라도 같은 순서로 쓴다': '---\nremind: 2026-10-05T00:30:00.000Z\nupdated: 2026-10-04T13:00:00.000Z\nid: n2\ncreated: 2026-10-04T12:00:00.000Z\n---\n글',
  '시간대가 있는 시각': '---\nid: n3\ncreated: 2026-10-04T21:00:00+09:00\nupdated: 2026-10-04T21:00:00.5+09:00\n---\n글',
  '틀린 시각': '---\nid: n4\ncreated: nonsense\nupdated: 10/04/2026\nremind: tomorrow\n---\n글',
  'id 가 비었다': '---\nid: \ncreated: 2026-10-04T12:00:00.000Z\n---\n글',
  'frontmatter 없음': '그냥 글\r\n둘째',
  '닫히지 않은 frontmatter': '---\nid: x\n글',
  'CRLF': '---\r\nid: n5\r\ncreated: 2026-10-04T12:00:00.000Z\r\nupdated: 2026-10-04T12:00:00.000Z\r\n---\r\n첫 줄\r\n둘째 줄',
  '빈 본문': '$_head---\n',
  '공백뿐인 본문': '$_head---\n  \n\n',
  '체크리스트': '$_head---\n- [ ] 우유\n- [x] 달걀\n* [X] 빵\n+ [ ] 치즈',
  '이미지와 링크': '$_head---\n![shot](../assets/p1.jpg)\n\n# Trip **notes**\n![x](../assets/p%202.png)\nFlights and [hotel](https://x.y) `booked`\n\n- car ~~bus~~',
  '이미지만': '$_head---\n![only](../assets/%ED%95%9C%EA%B8%80.jpg)',
  '메모 링크': '$_head---\n[[회의 메모]] 참고\n본문 [[다른 것]] 끝',
  '표시만 있는 첫 줄': '$_head---\n#\n진짜 제목\n내용',
  '충돌 사본': '$_head---\n# 계획 (충돌 PC 2026-10-04)\n내 것',
  '이모지': '$_head---\n🐈 고양이\n간식 🍪',
};

void main() {
  final time = DateTime.utc(2026, 1, 2, 3, 4, 5);
  final now = DateTime.utc(2026, 12, 31, 23, 59, 59, 7);
  final raw = {..._raw, '긴 글': '$_head---\n제목\n${'낱말 ' * 100}'};
  final cases = [
    for (final MapEntry(key: name, value: text) in raw.entries)
      () {
        final n = Note.parse(text, fallbackId: 'fallback', fallbackTime: time);
        return {
          'name': name,
          'raw': text,
          'id': n.id,
          'body': n.body,
          'title': n.title,
          'excerpt': n.excerpt(),
          'excerpt10': n.excerpt(max: 10),
          'cover': n.coverAsset,
          'conflict': n.isConflictCopy,
          'serialized': n.serialize(),
          'copy': conflictCopyOf(n, newId: 'copy', label: 'PC 2026-12-31', now: now).serialize(),
        };
      }(),
  ];
  stdout.writeln(const JsonEncoder.withIndent('  ').convert({
    'fallbackTime': time.toIso8601String(),
    'now': now.toIso8601String(),
    'cases': cases,
  }));
}
