#!/usr/bin/env python3
"""Jack's Bean 아이콘을 그려서 모든 플랫폼 아이콘을 만든다.

    python3 tool/icon/make_jacksbean_icon.py        # Pillow 필요

새싹이 난 콩(화면 펫과 같은 캐릭터) + 오른쪽 아래 고양이 발자국 도장. 그림은 이 파일이 직접 그린다(원본 이미지가 필요 없다).
그린 글리프를 assets/icon/source_glyph.png(1024px)에 저장하고, 플랫폼별 크기·모양은 generate_icons.py(공통 파일, 고치지 않는다)의
함수를 그대로 쓴다. 판은 크림색 단색이고, Windows·Linux 아이콘은 판 없이 콩만 쓴다.
application-release-templates 의 conventions/icons.md "방식 2". daylight-commander-avalonia 의 make_commander_icon.py 와 같은 틀이다.
"""
from __future__ import annotations

import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw

sys.path.insert(0, str(Path(__file__).resolve().parent))
import generate_icons as gi  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / 'src/JackBean.App/Assets'

UNITS = 220          # 그리는 좌표. 규약은 180 이지만 긴 싹까지 들어가게 넓혔다(마지막에 캔버스에 맞추므로 결과 크기는 같다)
SS = 4096            # 그리는 캔버스 (UNITS → SS)
K = SS / UNITS
WHITE = (255, 255, 255, 255)
BEAN = (0xA8, 0x5B, 0x24, 255)       # 갈색(도장 테두리·발자국도 같은 색)
BEAN_LIGHT = (0xC9, 0x7F, 0x42, 255)
SHINE = (0xF3, 0xD3, 0xA6, 255)
INK = (0x33, 0x1C, 0x0C, 255)
LEAF_DARK = (0x2E, 0x8B, 0x47, 255)
LEAF_LIGHT = (0x56, 0xC1, 0x5B, 255)
CREAM = (0xF3, 0xEE, 0xE8)
HEIGHT = 0.96        # 모양+도장의 높이(캔버스 비율). 싹 때문에 세로가 길어 폭이 아니라 높이가 크기를 정한다. 규약(약 91%)보다 조금 가득 채운다(사용자 결정)
STAMP_PX = 388.5     # 도장 바깥 지름(마스터 1024px 기준). 모든 앱이 같다 (conventions/icons.md)


def circle(d, cx, cy, r, fill) -> None:
    d.ellipse(((cx - r) * K, (cy - r) * K, (cx + r) * K, (cy + r) * K), fill=fill)


def ellipse(d, cx, cy, rx, ry, rot, fill) -> None:
    a = math.radians(rot)
    poly = []
    for i in range(180):
        t = 2 * math.pi * i / 180
        x, y = rx * math.cos(t), ry * math.sin(t)
        poly.append(((cx + x * math.cos(a) - y * math.sin(a)) * K,
                     (cy + x * math.sin(a) + y * math.cos(a)) * K))
    d.polygon(poly, fill=fill)


def paw(d, cx, cy, s, fill) -> None:
    ellipse(d, cx, cy + 8 * s, 12 * s, 10 * s, 0, fill)
    for dx, dy, rot in ((-15, -4, -20), (-6, -14, 0), (6, -14, 0), (15, -4, 20)):
        ellipse(d, cx + dx * s, cy + dy * s, 4.5 * s, 6 * s, rot, fill)


def curve(p0, p1, p2, n: int = 60) -> list[tuple[float, float]]:
    """2차 베지어 곡선 위의 점들(UNITS 좌표)."""
    out = []
    for i in range(n + 1):
        t = i / n
        out.append(tuple((1 - t) ** 2 * a + 2 * t * (1 - t) * b + t ** 2 * c for a, b, c in zip(p0, p1, p2)))
    return out


def line(d, points, w, fill) -> None:
    for x, y in points:       # 촘촘한 원으로 그려 이음매와 끝이 둥글다
        circle(d, x, y, w / 2, fill)


def leaf(d, tip, end, bulge_up, bulge_down, fill) -> None:
    d.polygon([(x * K, y * K) for x, y in curve(tip, bulge_up, end) + curve(end, bulge_down, tip)], fill=fill)


def draw_glyph() -> Image.Image:
    """도장 크기가 앱마다 같도록, 모양을 맞춰 키운 뒤의 도장 지름이 STAMP_PX 가 되게 도장 배율을 조정한다."""
    sc = 1.0
    for _ in range(8):
        glyph, px = _draw(sc)
        if abs(px - STAMP_PX) < 0.5:
            break
        sc *= STAMP_PX / px
    return glyph


def _draw(sc: float) -> tuple[Image.Image, float]:
    page = Image.new('RGBA', (SS, SS), (0, 0, 0, 0))
    d = ImageDraw.Draw(page)
    # 새싹: 줄기는 콩 뒤에서 나온다. 잎은 16px 에서도 초록 덩어리로 남게 크게.
    line(d, curve((93, 74), (99, 52), (88, 34)), 8.5, LEAF_DARK)
    leaf(d, (91, 36), (28, 27), (51, 4), (50, 49), LEAF_DARK)
    leaf(d, (85, 36), (151, 23), (112, -8), (128, 52), LEAF_LIGHT)
    # 콩: 짙은 테두리 + 밝은 몸 + 반사광
    ellipse(d, 92, 129, 65.25, 64.6, 0, BEAN)
    ellipse(d, 91, 128, 58, 57.4, 0, BEAN_LIGHT)
    ellipse(d, 53, 92, 12.5, 5.5, -45, SHINE)
    # 얼굴: 도장이 오른쪽 아래를 가리므로 조금 위, 왼쪽으로 치우친다.
    for ex in (63, 105):
        ellipse(d, ex, 115, 10, 13, 0, INK)
        circle(d, ex + 3.2, 109.5, 3.6, WHITE)
    line(d, curve((73, 135), (84, 149), (95, 135)), 5.5, INK)
    page = page.rotate(6, resample=Image.BICUBIC, center=(UNITS / 2 * K, UNITS / 2 * K))  # -6° (반시계)

    d = ImageDraw.Draw(page)
    circle(d, 146, 157, 32 * sc, BEAN)
    circle(d, 146, 157, 28 * sc, WHITE)
    paw(d, 146, 157 + 3 * sc, 0.8 * sc, BEAN)
    art = page.crop(page.getbbox())
    scale = min(gi.MASTER / art.width, HEIGHT * gi.MASTER / art.height)
    return (gi.centre(Image.new('RGBA', (gi.MASTER, gi.MASTER), (0, 0, 0, 0)), gi.fit(art, round(max(art.size) * scale))),
            64 * sc * K * scale)


def cream_plate(size: int) -> Image.Image:
    return Image.new('RGB', (size, size), CREAM)


def main() -> None:
    glyph = draw_glyph()
    box = glyph.getbbox()
    print(f'glyph    {box[2] - box[0]} x {box[3] - box[1]} (높이 {(box[3] - box[1]) / gi.MASTER:.0%})')
    gi.ICON_DIR.mkdir(parents=True, exist_ok=True)
    glyph.save(gi.ICON_DIR / 'source_glyph.png')

    gi.gradient = cream_plate      # 판 색: 크림 단색
    # gi 의 함수는 긴 변을 이 값에 맞춘다. 기준 값(730·0.80·1.0 — 730 은 daylight-commander 와 같다)은 긴 변이 캔버스를 채울 때의 값이라 채운 비율을 곱한다.
    fill = max(box[2] - box[0], box[3] - box[1]) / gi.MASTER
    gi.MAC_GLYPH = round(730 * fill)
    gi.DESKTOP_GLYPH_FRACTION = 0.80 * fill
    gi.WINDOWS_GLYPH_FRACTION = 1.0 * fill

    mac = gi.macos_icon(glyph)
    small = mac.resize((256, 256), Image.LANCZOS)
    mac.save(gi.ICON_DIR / 'app_icon_1024.png')
    small.save(gi.ICON_DIR / 'app_icon.png')
    small.save(ASSETS / 'app_icon.png')                                  # 정보 창·README
    mac.save(ROOT / 'installer/macos/app_icon_1024.png')                 # package-macos.sh 가 .icns 로 만든다

    frames = [gi.windows_icon(glyph, s) for s in gi.WINDOWS_ICON_SIZES]  # 판 없이 콩만
    frames[0].save(ASSETS / 'app_icon.ico', format='ICO',
                   sizes=[(s, s) for s in gi.WINDOWS_ICON_SIZES], append_images=frames[1:])
    glyph.resize((512, 512), Image.LANCZOS).save(ROOT / 'installer/linux/app_icon.png')
    print('assets/icon, src/JackBean.App/Assets/app_icon.ico+png, installer/macos/app_icon_1024.png, installer/linux/app_icon.png')


if __name__ == '__main__':
    main()
