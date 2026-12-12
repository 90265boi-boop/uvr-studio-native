"""Generate a transparent icon variant and a comparison sheet.

  E:\\UVR5\\.venv-ui\\Scripts\\python.exe native\\tools\\make_icon_preview.py
"""

from __future__ import annotations

import os
import struct
from pathlib import Path

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")
os.environ.setdefault("QT_QPA_FONTDIR", r"C:\Windows\Fonts")

from PySide6.QtCore import QBuffer, QRectF, Qt
from PySide6.QtGui import QColor, QFont, QGuiApplication, QImage, QPainter, QPen
from PySide6.QtSvg import QSvgRenderer

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "UvrNative.App" / "Assets"
SVG = ASSETS / "app.svg"
ICO = ASSETS / "app-transparent.ico"
PNG = ASSETS / "app-transparent.png"
PREVIEW = ROOT.parent / "design" / "uvr-studio" / "qt-shots" / "icon-transparent-preview.png"


def render(size: int, renderer: QSvgRenderer, tile: bool) -> QImage:
    image = QImage(size, size, QImage.Format.Format_ARGB32)
    image.fill(Qt.GlobalColor.transparent)
    painter = QPainter(image)
    painter.setRenderHint(QPainter.RenderHint.Antialiasing)

    if tile:
        inset = max(0.6, size * 0.035)
        radius = size * 0.22
        painter.setPen(QPen(QColor("#3a3a3a"), max(1.0, size * 0.012)))
        painter.setBrush(QColor("#1b1b1b"))
        painter.drawRoundedRect(
            QRectF(inset, inset, size - inset * 2, size - inset * 2), radius, radius
        )
        glyph = size * 0.12
    else:
        glyph = size * 0.04

    renderer.render(painter, QRectF(glyph, glyph, size - glyph * 2, size - glyph * 2))
    painter.end()
    return image


def png_bytes(image: QImage) -> bytes:
    buffer = QBuffer()
    buffer.open(QBuffer.OpenModeFlag.WriteOnly)
    image.save(buffer, "PNG")
    return bytes(buffer.data())


def pack_ico(sizes: list[int], pngs: list[bytes]) -> bytes:
    header = struct.pack("<HHH", 0, 1, len(sizes))
    offset = 6 + 16 * len(sizes)
    entries = bytearray()
    payload = bytearray()
    for size, png in zip(sizes, pngs):
        entry_size = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", entry_size, entry_size, 0, 0, 1, 32, len(png), offset)
        offset += len(png)
        payload += png
    return header + bytes(entries) + bytes(payload)


def text(painter: QPainter, value: str, rect: QRectF, size: int, color: str, weight=QFont.Weight.Normal, align=Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignVCenter):
    font = QFont()
    font.setFamilies(["Segoe UI", "Microsoft YaHei UI"])
    font.setPixelSize(size)
    font.setWeight(weight)
    painter.setFont(font)
    painter.setPen(QColor(color))
    painter.drawText(rect, align, value)


def main() -> int:
    app = QGuiApplication([])
    renderer = QSvgRenderer(str(SVG))
    if not renderer.isValid():
        raise SystemExit("invalid svg")

    sizes = [256, 128, 64, 48, 32, 16]
    transparent = {s: render(s, renderer, tile=False) for s in sizes}
    tiled = {s: render(s, renderer, tile=True) for s in sizes}

    ICO.write_bytes(pack_ico(sizes, [png_bytes(transparent[s]) for s in sizes]))
    transparent[256].save(str(PNG))

    W, H = 1440, 880
    canvas = QImage(W, H, QImage.Format.Format_ARGB32)
    canvas.fill(QColor("#f3f3f3"))
    p = QPainter(canvas)
    p.setRenderHint(QPainter.RenderHint.Antialiasing)
    p.setRenderHint(QPainter.RenderHint.TextAntialiasing)

    text(p, "应用图标对比", QRectF(48, 30, 800, 44), 28, "#1a1a1a", QFont.Weight.DemiBold)
    text(p, "深色圆角底（当前） vs 纯透明（无底色）", QRectF(48, 74, 900, 28), 14, "#5c5c5c")

    cards = [
        ("深色圆角底（当前）", "浅色 / 深色标题栏都清晰", "tile", "light"),
        ("纯透明 · 浅色标题栏", "线条偏淡，16px 下更难辨认", "transparent", "light"),
        ("纯透明 · 深色标题栏", "对比清晰，适合暗色主题", "transparent", "dark"),
    ]

    x0, top, width, height, gap = 48, 128, 400, 560, 30
    for i, (title, note, kind, bar) in enumerate(cards):
        x = x0 + i * (width + gap)
        p.setPen(QPen(QColor("#e0e0e0"), 1))
        p.setBrush(QColor("#ffffff"))
        p.drawRoundedRect(QRectF(x, top, width, height), 14, 14)

        text(p, title, QRectF(x + 24, top + 20, width - 48, 28), 17, "#1a1a1a", QFont.Weight.DemiBold)
        text(p, note, QRectF(x + 24, top + 52, width - 48, 24), 12, "#777777")

        # Large icon
        icon = tiled[256] if kind == "tile" else transparent[256]
        p.drawImage(QRectF(x + 100, top + 110, 200, 200), icon)

        # Title-bar strips
        strip_top = top + 340
        p.setPen(QPen(QColor("#d0d0d0"), 1))
        p.setBrush(QColor("#f3f3f3" if bar == "light" else "#202020"))
        p.drawRoundedRect(QRectF(x + 24, strip_top, width - 48, 58), 8, 8)
        strip_icon = tiled[32] if kind == "tile" else transparent[32]
        p.drawImage(QRectF(x + 40, strip_top + 13, 32, 32), strip_icon)
        text(p, "UVR Studio 人声分离", QRectF(x + 84, strip_top, width - 120, 58), 13,
             "#1a1a1a" if bar == "light" else "#ffffff")

        # 32 / 16 px row
        small_top = strip_top + 82
        p.setPen(QPen(QColor("#d0d0d0"), 1))
        p.setBrush(QColor("#f7f7f7"))
        p.drawRoundedRect(QRectF(x + 24, small_top, width - 48, 66), 8, 8)
        p.drawImage(QRectF(x + 54, small_top + 8, 32, 32), tiled[32] if kind == "tile" else transparent[32])
        p.drawImage(QRectF(x + 124, small_top + 16, 16, 16), tiled[16] if kind == "tile" else transparent[16])
        text(p, "32 px", QRectF(x + 44, small_top + 42, 52, 18), 10, "#888888",
             align=Qt.AlignmentFlag.AlignHCenter | Qt.AlignmentFlag.AlignVCenter)
        text(p, "16 px", QRectF(x + 106, small_top + 42, 52, 18), 10, "#888888",
             align=Qt.AlignmentFlag.AlignHCenter | Qt.AlignmentFlag.AlignVCenter)

    # Taskbar preview at the bottom
    bar_y = 724
    text(p, "任务栏预览", QRectF(48, bar_y - 30, 300, 22), 12, "#666666", QFont.Weight.DemiBold)
    for row, (bg, fg, label) in enumerate((("#202020", "#ffffff", "深色任务栏"), ("#f3f3f3", "#1a1a1a", "浅色任务栏"))):
        y = bar_y + row * 70
        p.setPen(QPen(QColor("#d0d0d0"), 1))
        p.setBrush(QColor(bg))
        p.drawRoundedRect(QRectF(48, y, 1240, 56), 8, 8)
        text(p, label, QRectF(70, y, 110, 56), 11, fg)
        p.drawImage(QRectF(200, y + 12, 32, 32), tiled[32])
        text(p, "深色底", QRectF(240, y, 70, 56), 11, fg)
        p.drawImage(QRectF(330, y + 12, 32, 32), transparent[32])
        text(p, "透明", QRectF(370, y, 50, 56), 11, fg)
        p.drawImage(QRectF(470, y + 12, 32, 32), transparent[16].scaled(32, 32, Qt.AspectRatioMode.KeepAspectRatio, Qt.TransformationMode.SmoothTransformation))
        text(p, "透明放大到 32", QRectF(510, y, 100, 56), 11, fg)

    p.end()
    PREVIEW.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(str(PREVIEW))
    app.quit()
    print(f"wrote {ICO}")
    print(f"wrote {PNG}")
    print(f"wrote {PREVIEW}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
