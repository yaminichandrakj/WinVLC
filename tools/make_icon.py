"""WinVLC's icon: VLC's own cone in Windows Media Player's colours.
Usage: make_icon.py <VLC's icon as a 256 px PNG> <assets folder>"""
import sys, numpy as np
from PIL import Image
source, out = sys.argv[1:3]
a = np.asarray(Image.open(source).convert('RGBA')).astype(float)
rgb, alpha = a[..., :3] / 255, a[..., 3]
hi, lo = rgb.max(-1), rgb.min(-1)
orange = np.clip(((hi - lo) / np.maximum(hi, 1e-6) - .12) / .45, 0, 1)[..., None]   # 1 on orange, 0 on the white bands
Y, X = np.mgrid[0:256, 0:256] / 255

# Media Player's ring, read from its icon: orange at the top left through rose to violet at the bottom right.
stops = [(0, (255, 150, 68)), (.30, (250, 138, 84)), (.55, (222, 116, 134)), (.78, (176, 104, 178)), (1, (128, 92, 216))]
t = np.clip((X * .45 + Y * .75 - .12) / .95, 0, 1)
ring = np.stack([np.interp(t, [s[0] for s in stops], [s[1][k] for s in stops]) for k in range(3)], -1) / 255

# VLC's shading is carried over: green rises where the cone catches light and falls in shadow.
shade = np.clip((rgb[..., 1] - .28) / .40, 0, 1)[..., None]
body = ring * (.84 + .22 * shade)
body = body + (1 - body) * np.clip((shade - .55) / .45, 0, 1) * .16
bands = np.array([44, 44, 47]) / 255 + (np.array([88, 88, 93]) - 44) / 255 * np.clip((hi[..., None] - .5) / .5, 0, 1)

icon = np.dstack([np.clip(body * orange + bands * (1 - orange), 0, 1) * 255, alpha]).round().astype('uint8')
big = Image.fromarray(icon, 'RGBA')
big.save(f'{out}/WinVLC.png')
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
images = [big.resize((s, s), Image.LANCZOS) for s in sizes]
images[-1].save(f'{out}/WinVLC.ico', sizes=[(s, s) for s in sizes], append_images=images[:-1])
