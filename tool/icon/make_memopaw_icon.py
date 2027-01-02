#!/usr/bin/env python3
"""Memopaw 아이콘을 모든 플랫폼 크기로 만든다.

    uv run --with pillow python tool/icon/make_memopaw_icon.py      # macOS(swift 로 SVG 를 그린다), Pillow 필요

메모 뒤에서 고개를 내민 고양이(화면 펫 cat.svg 의 머리를 그대로 쓴다) + 메모의 발자국. 아주 작은 곳(트레이, Windows 의 24px 이하)은 얼굴이
뭉개져서 발자국만 쓴다. 그림은 assets/icon/memopaw.svg 로 남기고, 크기·판은 generate_icons.py(공통 파일, 고치지 않는다)의 함수를 쓴다.
결과 이미지는 손으로 고치지 않는다.
"""
from __future__ import annotations

import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import generate_icons as gi  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / 'src/JackBean.App/Assets'
PLATE = (0xE4, 0xEB, 0xF7)
LINE = '#41434E'             # 고양이 그림의 윤곽선 색
NOTE = '#FFD873'
PAW = '#A85B24'
TRAY = '#D9764F'             # 밝은 작업 표시줄과 어두운 작업 표시줄 양쪽에서 보이는 밝기
PAW_ONLY_MAX = 24

ET.register_namespace('', 'http://www.w3.org/2000/svg')


def paw(x: float, y: float, scale: float, color: str) -> str:
    """메모의 발자국(Icons/PawMark)과 같은 모양."""
    toes = ''.join(f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" transform="rotate({turn} {cx} {cy})"/>'
                   for cx, cy, rx, ry, turn in ((5.5, 14, 3, 4, -20), (12, 7.5, 3.2, 4.4, -6), (20, 7.5, 3.2, 4.4, 6), (26.5, 14, 3, 4, 20)))
    pad = ('M16 14.5c-4.6 0-8.5 5-8.5 9 0 3 2.2 4.6 4.6 4.6 1.6 0 2.5-.8 3.9-.8s2.3.8 3.9.8c2.4 0 4.6-1.6 4.6-4.6 0-4-3.9-9-8.5-9z')
    return f'<g fill="{color}" transform="translate({x - 16 * scale} {y - 16 * scale}) scale({scale})">{toes}<path d="{pad}"/></g>'


def cat_behind_note() -> str:
    parts = {e.get('id'): ET.tostring(e, encoding='unicode') for e in ET.parse(ASSETS / 'Pets/cat.svg').getroot().iter() if e.get('id')}
    head = parts['ear_left'] + parts['ear_right'] + parts['head']
    return (f'<g transform="translate(-14 3) scale(1.72)">{head}</g>'
            f'<rect x="26" y="88" width="128" height="72" rx="14" fill="{NOTE}" stroke="{LINE}" stroke-width="4.3"/>' + paw(90, 125, 1.7, PAW))


def svg(art: str) -> str:
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 180 180">{art}</svg>\n'


def render(art: str) -> Image.Image:
    with tempfile.TemporaryDirectory() as tmp:
        source, out = Path(tmp) / 'art.svg', Path(tmp) / 'art.png'
        source.write_text(svg(art), encoding='utf-8')
        subprocess.run(['swift', str(Path(__file__).with_name('render_svg.swift')), str(source), str(out), str(gi.MASTER)], check=True)
        return Image.open(out).convert('RGBA').copy()


def on_canvas(glyph: Image.Image, size: int, fraction: float) -> Image.Image:
    return gi.centre(Image.new('RGBA', (size, size), (0, 0, 0, 0)), gi.fit(glyph, round(size * fraction)))


def main() -> None:
    art = cat_behind_note()
    gi.ICON_DIR.mkdir(parents=True, exist_ok=True)
    (gi.ICON_DIR / 'memopaw.svg').write_text(svg(art), encoding='utf-8')
    cat, tray, mono = render(art), render(paw(90, 90, 5.4, TRAY)), render(paw(90, 90, 5.4, '#000000'))
    cat.save(gi.ICON_DIR / 'source_glyph.png')

    gi.gradient = lambda size: Image.new('RGB', (size, size), PLATE)
    gi.MAC_GLYPH = 640
    gi.WINDOWS_GLYPH_FRACTION = 1.0
    mac = gi.macos_icon(cat)
    small = mac.resize((256, 256), Image.LANCZOS)
    mac.save(gi.ICON_DIR / 'app_icon_1024.png')
    small.save(gi.ICON_DIR / 'app_icon.png')
    small.save(ASSETS / 'app_icon.png')                                  # 정보 창·README
    mac.save(ROOT / 'installer/macos/app_icon_1024.png')                 # package-macos.sh 가 .icns 로 만든다

    frames = [gi.windows_icon(tray if s <= PAW_ONLY_MAX else cat, s) for s in gi.WINDOWS_ICON_SIZES]
    frames[0].save(ASSETS / 'app_icon.ico', format='ICO', sizes=[(s, s) for s in gi.WINDOWS_ICON_SIZES], append_images=frames[1:])
    on_canvas(cat, 512, 1.0).save(ROOT / 'installer/linux/app_icon.png')
    on_canvas(tray, 64, 1.0).save(ASSETS / 'tray_icon.png')              # Windows·Linux 알림 영역
    on_canvas(mono, 64, 0.86).save(ASSETS / 'tray_icon_mac.png')         # macOS 메뉴 막대: 모양만 쓰고 색은 OS 가 정한다


if __name__ == '__main__':
    main()
