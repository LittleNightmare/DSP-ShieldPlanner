# 验证：α=29.4°（真实值）下，理想十二面体 20 点吸附到网格后的覆盖率
import numpy as np, math
from sphere_cover import seeds_20, fib_sphere, chord_of as chord, to_latlon, latlon

ALPHA = 29.4
samples = fib_sphere(50000)
r = chord(ALPHA)
ideal = seeds_20()

def snap(v, grid):
    lat, lon = to_latlon(v)
    la = round(lat / grid) * grid
    # 经度按纬线周长缩放（极点附近直接用赤道网格）
    n = max(1, round(360 / grid))
    lo = round(lon / (360 / n)) * (360 / n)
    return latlon(la, lo % 360)

def coverage(pts):
    covered = np.zeros(len(samples), dtype=bool)
    for c in pts:
        d = np.linalg.norm(samples - c, axis=1)
        covered |= d <= r
    return covered.mean() * 100

print(f"α={ALPHA}° 理想 20 点: 覆盖率 = {coverage(ideal):.4f}%")
for grid in (1.0, 0.5, 0.25):
    snapped = np.array([snap(v, grid) for v in ideal])
    print(f"α={ALPHA}° 网格 {grid}° 吸附后: 覆盖率 = {coverage(snapped):.4f}%")

# 对照：α=30°（我之前的保守值）理想 20 点
r30 = chord(30.0)
def coverage30(pts):
    covered = np.zeros(len(samples), dtype=bool)
    for c in pts:
        d = np.linalg.norm(samples - c, axis=1)
        covered |= d <= r30
    return covered.mean() * 100
print(f"α=30° 理想 20 点: 覆盖率 = {coverage30(ideal):.4f}%")
