import numpy as np
from sphere_cover import seeds_20, seeds_7, fib_sphere

s20 = seeds_20()
print("seeds_20 shape:", s20.shape)
print("模长:", np.linalg.norm(s20, axis=1)[:5])
# 覆盖半径：fib 样本到最近种子的最大角距离
samples = fib_sphere(50000)
dmin = np.min(np.linalg.norm(samples[:, None, :] - s20[None, :, :], axis=2), axis=1)
r_deg = np.degrees(np.arcsin(np.clip(dmin / 2, 0, 1)) * 2)
print(f"seeds_20 实测覆盖半径: {r_deg.max():.3f}° (中位 {np.median(r_deg):.3f}°)")
# 最弱点位置
worst = samples[np.argmax(dmin)]
print("最弱点:", worst)
