"""resources/icon.png から Windows 用のアイコン resources/icon.ico を作る。

小さいサイズ（48px 以下）は余白を詰めてから縮小し、タスクバーやエクスプローラーでも潰れにくくする。
使い方: python tools/make_icon.py   （Pillow が必要: pip install pillow）
"""
from pathlib import Path

from PIL import Image

root = Path(__file__).resolve().parent.parent
src = root / "resources" / "icon.png"
dst = root / "resources" / "icon.ico"

LARGE = (64, 128, 256)
SMALL = (16, 20, 24, 32, 40, 48)

image = Image.open(src).convert("RGBA")

# 描かれている部分を中心に、正方形で少しだけ余白を残して切り出す
left, top, right, bottom = image.getbbox()
side = int(max(right - left, bottom - top) * 1.06)
cx, cy = (left + right) // 2, (top + bottom) // 2
square = Image.new("RGBA", (side, side))
square.paste(image.crop((cx - side // 2, cy - side // 2, cx - side // 2 + side, cy - side // 2 + side)))

frames = [image.resize((s, s), Image.LANCZOS) for s in LARGE] + [square.resize((s, s), Image.LANCZOS) for s in SMALL]
# Pillow は先頭の画像より大きいサイズを捨てるので、大きい順に並べる
frames.sort(key=lambda f: f.size[0], reverse=True)
frames[0].save(dst, format="ICO", sizes=[f.size for f in frames], append_images=frames[1:])
print(f"{dst} ({', '.join(str(f.size[0]) for f in frames)})")
