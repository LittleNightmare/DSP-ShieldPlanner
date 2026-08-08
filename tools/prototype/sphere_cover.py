#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
DSP ShieldPlanner — 球面覆盖求解器原型 (M3)

问题：在球面上放置最少"护盾塔"（球面帽，角半径 alpha，允许重合），
使整个球面被覆盖；部分位置被禁（建筑/矿脉占位）时自动寻找替代方案。

算法：最优种子布局 → 种子修复（邻域最优替代）→ 贪心集合覆盖补漏 → 删除测试。
判定网格用 Fibonacci 球面均匀采样，覆盖查询用 scipy cKDTree（3D 弦长判等）。

用法示例：
  # 满盾 100% 覆盖（alpha=30°，理论最优 20 盾），无禁点
  python sphere_cover.py --mode full --out fig_full.png
  # 防降落（alpha=52°，理论最优 7 盾），禁掉十二面体 4 个理想点
  python sphere_cover.py --mode translucent --blocked "35.264,45;35.264,135;35.264,225;35.264,315" --out fig_blocked.png
"""
import argparse
import math
import sys

import numpy as np
from scipy.spatial import cKDTree

# ---------------------------------------------------------------- 基础几何

def fib_sphere(n: int) -> np.ndarray:
    """Fibonacci 球面均匀采样，返回 (n,3) 单位向量。"""
    ga = math.pi * (3.0 - math.sqrt(5.0))
    i = np.arange(n, dtype=np.float64)
    y = 1.0 - 2.0 * (i + 0.5) / n
    r = np.sqrt(np.maximum(0.0, 1.0 - y * y))
    th = ga * i
    pts = np.stack([r * np.cos(th), r * np.sin(th), y], axis=1)
    return pts

def latlon(lat_deg: float, lon_deg: float) -> np.ndarray:
    """经纬度(度) -> 单位向量。lat∈[-90,90]，lon∈[0,360)。"""
    lat, lon = math.radians(lat_deg), math.radians(lon_deg)
    return np.array([
        math.cos(lat) * math.cos(lon),
        math.cos(lat) * math.sin(lon),
        math.sin(lat),
    ])

def to_latlon(v: np.ndarray) -> tuple[float, float]:
    """单位向量 -> (lat_deg, lon_deg)。"""
    v = v / np.linalg.norm(v)
    lat = math.degrees(math.asin(v[2]))
    lon = math.degrees(math.atan2(v[1], v[0])) % 360.0
    return lat, lon

def chord_of(alpha_deg: float) -> float:
    """角距离 alpha 对应的 3D 弦长（覆盖判定的欧氏阈值）。"""
    return 2.0 * math.sin(math.radians(alpha_deg) / 2.0)

# ---------------------------------------------------------------- 种子布局

def seeds_7() -> np.ndarray:
    """五边形双锥体：两极 + 赤道 5 等分（7 点最优覆盖，半径 51.03°）。"""
    s = [latlon(90, 0), latlon(-90, 0)]
    s += [latlon(0, i * 72) for i in range(5)]
    return np.array(s)

def seeds_8() -> np.ndarray:
    """立方体顶点：±35.264° 各 4（8 点，防降落经典布局）。"""
    s = []
    for lat in (35.26438968, -35.26438968):
        s += [latlon(lat, lon) for lon in (45, 135, 225, 315)]
    return np.array(s)

def seeds_20() -> np.ndarray:
    """正十二面体顶点（20 点最优覆盖，半径 29.62°）。"""
    phi = (1.0 + math.sqrt(5.0)) / 2.0
    raw = [
        (1, 1, 1), (1, 1, -1), (1, -1, 1), (1, -1, -1),
        (-1, 1, 1), (-1, 1, -1), (-1, -1, 1), (-1, -1, -1),
        (0, 1 / phi, phi), (0, 1 / phi, -phi), (0, -1 / phi, phi), (0, -1 / phi, -phi),
        (1 / phi, phi, 0), (1 / phi, -phi, 0), (-1 / phi, phi, 0), (-1 / phi, -phi, 0),
        (phi, 0, 1 / phi), (phi, 0, -1 / phi), (-phi, 0, 1 / phi), (-phi, 0, -1 / phi),
    ]
    s = np.array(raw, dtype=np.float64)
    return s / np.linalg.norm(s, axis=1, keepdims=True)

SEEDS = {"7": seeds_7, "8": seeds_8, "20": seeds_20}

# ---------------------------------------------------------------- 求解器

def build_candidates(grid_deg: float, blocked: np.ndarray, inflate_deg: float) -> np.ndarray:
    """
    经纬网格候选点（grid_deg 间隔），剔除禁点膨胀区（角距离 < inflate_deg）。
    返回 (m,3) 单位向量。
    """
    lats = np.arange(-90, 90 + 1e-9, grid_deg)
    lons = np.arange(0, 360 - 1e-9, grid_deg)
    latm, lonm = np.meshgrid(lats, lons, indexing="ij")
    latr, lonr = np.radians(latm), np.radians(lonm)
    cand = np.stack([
        np.cos(latr) * np.cos(lonr),
        np.cos(latr) * np.sin(lonr),
        np.sin(latr),
    ], axis=2).reshape(-1, 3)
    if len(blocked):
        tree = cKDTree(blocked)
        d, _ = tree.query(cand, k=1)
        keep = d > chord_of(inflate_deg)  # 弦长阈值
        cand = cand[keep]
    return cand

def solve(
    candidates: np.ndarray,
    samples: np.ndarray,
    alpha_deg: float,
    seed_name: str | None,
    blocked_seed_tol_deg: float = 8.0,
    verbose: bool = True,
) -> tuple[list[int], float]:
    """
    球面覆盖求解。返回 (选中候选索引列表, 覆盖率)。
    流程：种子布局 → 种子修复（被禁种子邻域内找增益最大替代）→ 贪心补漏 → 删除测试。
    """
    r = chord_of(alpha_deg)
    tree = cKDTree(samples)
    # 每个候选点覆盖的样本索引（弦长 <= r）
    cover_lists = tree.query_ball_point(candidates, r=r)
    cover_masks = [np.zeros(len(samples), dtype=bool) for _ in candidates]
    for i, idx in enumerate(cover_lists):
        cover_masks[i][idx] = True

    uncovered = np.ones(len(samples), dtype=bool)
    chosen: list[int] = []
    n_cov = np.zeros(len(samples), dtype=bool)

    def gain_of(c: int) -> int:
        return int(np.count_nonzero(cover_masks[c] & uncovered))

    # ---- 阶段 1+2：种子 + 修复 ----
    # 策略：种子点首选"最近可用候选"（无禁点时即纯吸附）；若最近点增益为 0
    # （被禁/与其他种子塌缩重叠），改选邻域内增益最大的替代点。
    if seed_name:
        seeds = SEEDS[seed_name]()
        stree = cKDTree(candidates)
        for s in seeds:
            _, idx = stree.query(s)  # 全局最近候选（吸附）
            if gain_of(int(idx)) > 0:
                chosen.append(int(idx))
                n_cov |= cover_masks[int(idx)]
                uncovered &= ~cover_masks[int(idx)]
                continue
            near = stree.query_ball_point(s, r=chord_of(blocked_seed_tol_deg))
            near = [c for c in near if c not in chosen]
            if not near:
                continue
            best = max(near, key=gain_of)
            if gain_of(best) > 0:
                chosen.append(best)
                n_cov |= cover_masks[best]
                uncovered &= ~cover_masks[best]

    # ---- 阶段 3：松弛优化（回收吸附误差，先于贪心）----
    # 对每个选中点，去掉它后计算"仍未被覆盖"集合；在其邻域内找覆盖该集合
    # 最多的替代格点；若替代贡献 > 原贡献则替换。迭代直到稳定。
    # 关键：20 盾最优布局只留 0.38° 余量，网格吸附误差必须靠松弛收回。
    stree = cKDTree(candidates)
    relaxed = list(chosen)
    improved = True
    while improved:
        improved = False
        cur_cov = np.zeros(len(samples), dtype=bool)
        for c in relaxed:
            cur_cov |= cover_masks[c]
        cur_uncovered = ~cur_cov
        for i, c in enumerate(relaxed):
            others = cur_cov & ~cover_masks[c]
            still_uncovered = ~others
            near = stree.query_ball_point(candidates[c], r=chord_of(3.0))
            best_alt = c
            best_cnt = int(np.count_nonzero(cover_masks[c] & still_uncovered))
            for alt in near:
                if alt in relaxed:
                    continue
                cnt = int(np.count_nonzero(cover_masks[alt] & still_uncovered))
                if cnt > best_cnt:
                    best_cnt = cnt
                    best_alt = alt
            if best_alt != c:
                relaxed[i] = best_alt
                improved = True
                cur_cov = np.zeros(len(samples), dtype=bool)
                for c2 in relaxed:
                    cur_cov |= cover_masks[c2]
                cur_uncovered = ~cur_cov
    chosen = relaxed
    n_cov = np.zeros(len(samples), dtype=bool)
    for c in chosen:
        n_cov |= cover_masks[c]
    uncovered &= ~n_cov

    # ---- 阶段 4：贪心补漏 ----
    # 活跃候选池：增益为 0 的候选永久淘汰（uncovered 只减不增）。
    active = np.arange(len(candidates), dtype=np.int64)
    while uncovered.any():
        best = -1
        best_gain = 0
        keep = []
        for c in active:
            g = int(np.count_nonzero(uncovered[cover_lists[c]]))
            if g > 0:
                keep.append(c)
                if g > best_gain:
                    best_gain = g
                    best = int(c)
        active = np.array(keep, dtype=np.int64)
        if best_gain == 0:
            break  # 无法再覆盖（禁点过多，几何上不可行）
        chosen.append(best)
        n_cov |= cover_masks[best]
        uncovered &= ~cover_masks[best]

    # ---- 阶段 5：删除测试 ----
    removed = True
    while removed:
        removed = False
        for i in range(len(chosen) - 1, -1, -1):
            trial = np.zeros(len(samples), dtype=bool)
            for j, c in enumerate(chosen):
                if j != i:
                    trial |= cover_masks[c]
            if trial.all():
                chosen.pop(i)
                removed = True

    cov = float(np.count_nonzero(n_cov)) / len(samples)
    return chosen, cov

def verify(chosen_cands: np.ndarray, alpha_deg: float, n_indep: int) -> float:
    """独立验证：用不同数量/生成的采样网格复验覆盖率。"""
    indep = fib_sphere(n_indep)
    tree = cKDTree(indep)
    r = chord_of(alpha_deg)
    covered = np.zeros(len(indep), dtype=bool)
    for c in chosen_cands:
        idx = tree.query_ball_point(c, r=r)
        covered[idx] = True
    return float(covered.mean())

# ---------------------------------------------------------------- 可视化

def cap_edge(center: np.ndarray, alpha_deg: float, n: int = 120) -> np.ndarray:
    """球面帽边缘圆（3D 点列）。"""
    c = center / np.linalg.norm(center)
    ref = np.array([1.0, 0.0, 0.0]) if abs(c[0]) < 0.9 else np.array([0.0, 1.0, 0.0])
    u = np.cross(c, ref)
    u /= np.linalg.norm(u)
    v = np.cross(c, u)
    th = np.linspace(0, 2 * math.pi, n)
    pts = (math.cos(math.radians(alpha_deg)) * c[:, None]
           + math.sin(math.radians(alpha_deg)) * (np.cos(th) * u[:, None] + np.sin(th) * v[:, None]))
    return pts.T

def plot_result(
    chosen_cands: np.ndarray, samples: np.ndarray, alpha_deg: float,
    blocked: np.ndarray, out_path: str,
) -> None:
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    fig = plt.figure(figsize=(9, 9))
    ax = fig.add_subplot(111, projection="3d")
    # 球面线框
    u, v = np.mgrid[0:2 * np.pi:40j, 0:np.pi:20j]
    xs = np.cos(u) * np.sin(v)
    ys = np.sin(u) * np.sin(v)
    zs = np.cos(v)
    ax.plot_wireframe(xs, ys, zs, color="0.85", linewidth=0.3, alpha=0.4)
    # 未覆盖样本（理论上应为空）
    tree = cKDTree(samples)
    covered = np.zeros(len(samples), dtype=bool)
    for c in chosen_cands:
        covered[tree.query_ball_point(c, r=chord_of(alpha_deg))] = True
    miss = samples[~covered]
    if len(miss):
        ax.scatter(miss[:, 0], miss[:, 1], miss[:, 2], s=1.5, c="red", label=f"未覆盖 {len(miss)}")
    # 禁点
    if len(blocked):
        ax.scatter(blocked[:, 0], blocked[:, 1], blocked[:, 2], s=30, c="darkred",
                   marker="x", label=f"禁点 {len(blocked)}")
    # 护盾：中心点 + 帽边缘
    for c in chosen_cands:
        ax.scatter(*c, s=60, c="lime", edgecolors="black", zorder=5)
        edge = cap_edge(c, alpha_deg)
        ax.plot(edge[:, 0], edge[:, 1], edge[:, 2], color="lime", linewidth=0.8, alpha=0.7)
    ax.set_box_aspect((1, 1, 1))
    ax.axis("off")
    ax.legend(loc="upper left", fontsize=9)
    fig.tight_layout()
    fig.savefig(out_path, dpi=130)
    print(f"  图已保存: {out_path}")

# ---------------------------------------------------------------- 主流程

def main() -> None:
    ap = argparse.ArgumentParser(description="DSP 护盾球面覆盖求解器原型")
    ap.add_argument("--alpha", type=float, default=None, help="覆盖角半径(度)，覆盖 --mode")
    ap.add_argument("--mode", choices=["full", "translucent"], default="full",
                    help="full=满盾100% (α=30°) / translucent=防降落 (α=52°)")
    ap.add_argument("--seed", choices=["7", "8", "20", "none"], default=None,
                    help="种子布局（默认：full→20，translucent→7）")
    ap.add_argument("--blocked", default="", help="禁点 \"lat,lon;lat,lon\"（度）")
    ap.add_argument("--grid", type=float, default=3.0, help="候选经纬网格间隔(度)")
    ap.add_argument("--samples", type=int, default=20000, help="判定采样点数")
    ap.add_argument("--inflate", type=float, default=1.5, help="禁点膨胀半径(度)")
    ap.add_argument("--out", default="cover.png", help="输出 3D 图路径")
    args = ap.parse_args()

    alpha = args.alpha if args.alpha is not None else (30.0 if args.mode == "full" else 52.0)
    seed = args.seed or ("20" if args.mode == "full" else "7")

    blocked = np.array([latlon(float(p.split(",")[0]), float(p.split(",")[1]))
                        for p in args.blocked.split(";") if p.strip()], dtype=np.float64)

    print(f"α={alpha}°  种子={seed}  禁点={len(blocked)}  网格={args.grid}°  采样={args.samples}")
    samples = fib_sphere(args.samples)
    candidates = build_candidates(args.grid, blocked, args.inflate)
    print(f"候选点: {len(candidates)}   判定采样: {len(samples)}")

    chosen, cov = solve(candidates, samples, alpha, seed)
    chosen_pts = candidates[chosen]
    print(f"\n== 结果 ==\n护盾数量: {len(chosen)}  (最优无禁点为 {len(SEEDS[seed]())})")
    print(f"覆盖(优化网格): {cov * 100:.3f}%")

    if chosen:
        indep_cov = verify(chosen_pts, alpha, min(50000, args.samples * 2 + 1000))
        print(f"覆盖(独立网格复验 {min(50000, args.samples * 2 + 1000)} 点): {indep_cov * 100:.4f}%")
        print("\n放置坐标（纬度,经度 —— 游戏内北纬为正）：")
        for i, c in enumerate(chosen_pts, 1):
            lat, lon = to_latlon(c)
            print(f"  {i:2d}. 护盾 @ ({lat:+7.2f}°, {lon:7.2f}°)")
        plot_result(chosen_pts, samples, alpha, blocked, args.out)
    else:
        print("!! 无解：禁点过多导致几何上无法全覆盖。建议调大 α 或减少禁点。")


if __name__ == "__main__":
    sys.exit(main())
