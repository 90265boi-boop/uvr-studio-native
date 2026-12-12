"""Render Assets/app.svg into a multi-size app.ico for WPF.

Run with the PySide6 UI environment:
  E:\\UVR5\\.venv-ui\\Scripts\\python.exe native\\tools\\make_icon.py
"""

from __future__ import annotations

import os
import struct
from pathlib import Path

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")

from PySide6.QtCore import QBuffer, QRectF, Qt
from PySide6.QtGui import QColor, QGuiApplication, QImage, QPainter, QPen
from PySide6.QtSvg import QSvgRenderer

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "UvrNative.App" / "Assets"
SVG = ASSETS / "app.svg"
ICO = ASSETS / "app.ico"
PNG = ASSETS / "app.png"


def render(size: int, renderer: QSvgRenderer) -> bytes:
    image = QImage(size, size, QImage.Format.Format_ARGB32)
    image.fill(Qt.GlobalColor.transparent)

    painter = QPainter(image)
    painter.setRenderHint(QPainter.RenderHint.Antialiasing)

    inset = max(0.6, size * 0.035)
    radius = size * 0.22
    painter.setPen(QPen(QColor("#3a3a3a"), max(1.0, size * 0.012)))
    painter.setBrush(QColor("#1b1b1b"))
    painter.drawRoundedRect(
        QRectF(inset, inset, size - inset * 2, size - inset * 2),
        radius,
        radius,
    )

    # The SVG has its own 6/48 padding; leave a little air around it.
    glyph = size * 0.12
    renderer.render(painter, QRectF(glyph, glyph, size - glyph * 2, size - glyph * 2))
    painter.end()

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
        entries += struct.pack(
            "<BBBBHHII",
            entry_size,
            entry_size,
            0,
            0,
            1,
            32,
            len(png),
            offset,
        )
        offset += len(png)
        payload += png
    return header + bytes(entries) + bytes(payload)


def main() -> int:
    ASSETS.mkdir(parents=True, exist_ok=True)
    app = QGuiApplication([])
    renderer = QSvgRenderer(str(SVG))
    if not renderer.isValid():
        raise SystemExit(f"Invalid SVG: {SVG}")

    sizes = [256, 128, 64, 48, 32, 16]
    pngs = [render(size, renderer) for size in sizes]
    ICO.write_bytes(pack_ico(sizes, pngs))
    PNG.write_bytes(pngs[0])
    app.quit()
    print(f"wrote {ICO} ({ICO.stat().st_size} bytes)")
    print(f"wrote {PNG} ({PNG.stat().st_size} bytes)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
