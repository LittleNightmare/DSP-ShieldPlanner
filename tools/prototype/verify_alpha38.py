import math
import numpy as np
from sphere_cover import seeds_20, seeds_7, fib_sphere, chord_of, to_latlon, latlon

R = 200.0
for alt in (60.8, 12.5, 0.0):
    Rm = R + alt
    alpha = 2 * math.degrees(math.asin(Rm / (4 * R)))
    print(f'FieldAltitude={alt}m: R_mesh={Rm}, α={alpha:.2f}°')

ALPHA = 2 * math.degrees(math.asin((R + 60.8) / (4 * R)))
samples = fib_sphere(50000)
r = chord_of(ALPHA)
ideal = seeds_20()

def cov(pts):
    c = np.zeros(len(samples), dtype=bool)
    for p in pts:
        c |= np.linalg.norm(samples - p, axis=1) <= r
    return c.mean() * 100

print(f'α={ALPHA:.2f}° 理想 20 点: {cov(ideal):.4f}%')
for grid in (1.0, 0.5):
    snapped = []
    for v in ideal:
        lat, lon = to_latlon(v)
        la = round(lat / grid) * grid
        n = max(1, round(360 / grid))
        lo = round(lon / (360 / n)) * (360 / n)
        snapped.append(latlon(la, lo % 360))
    print(f'α={ALPHA:.2f}° 网格{grid}° 吸附: {cov(np.array(snapped)):.4f}%')

s7 = seeds_7()
print(f'α={ALPHA:.2f}° 7 点(五边形双锥体): {cov(s7):.4f}%')
