#!/usr/bin/env python3
"""校准真实全球蓝图的 经纬度→(area,offx,offy) 映射。
模型：lat = φa + offy*g；lon = λa + offx/w*360（λa 同参考，环绕）
扫描 g 使拟合出的锚点纬度与十二面体理论纬圈吻合。
"""
import struct, base64, gzip, itertools, numpy as np

PATH = "C:/Users/lvhao/Documents/Dyson Sphere Program/Blueprint/FactoryBluePrints/蓝图包_BP-Book/[TTenYX]全流程蓝图包v11.8/【0】黑雾战斗/0.防中继站/全球20盾+信号塔.txt"

def load(path):
    raw = open(path, encoding='utf-8', errors='replace').read()
    i1, i2 = raw.find('"'), raw.find('"', raw.find('"')+1)
    return gzip.decompress(base64.b64decode(raw[i1+1:i2]))

r = load(PATH)
off = [0]
def rd(fmt, size):
    v = struct.unpack_from(fmt, r, off[0]); off[0] += size; return v
rd('<i',4); rd('<6i',24)
ac = r[off[0]]; off[0]+=1
areas = []
for i in range(ac):
    a = {}
    a['index'] = struct.unpack_from('<b', r, off[0])[0]; off[0]+=1
    a['parent'] = struct.unpack_from('<b', r, off[0])[0]; off[0]+=1
    a['tropic'] = rd('<h',2)[0]; a['segments'] = rd('<h',2)[0]
    a['offx'] = rd('<h',2)[0]; a['offy'] = rd('<h',2)[0]
    a['w'] = rd('<h',2)[0]; a['h'] = rd('<h',2)[0]
    areas.append(a)
bc = rd('<i',4)[0]
shields = []
for i in range(bc):
    marker = rd('<i',4)[0]
    b = {}
    b['index'] = rd('<i',4)[0]
    b['itemId'] = rd('<h',2)[0]
    b['model'] = rd('<h',2)[0]
    b['area'] = struct.unpack_from('<b', r, off[0])[0]; off[0]+=1
    b['ox'], b['oy'], b['oz'] = rd('<3f',12)
    b['yaw'] = rd('<f',4)[0]
    if 2000 < b['itemId'] < 2010: rd('<f',4)
    elif 2010 < b['itemId'] < 2020: rd('<8f',32)
    rd('<ii',8); off[0]+=6; rd('<hh',4)
    pc = rd('<h',2)[0]
    if pc > 0: off[0]+=4*pc
    if marker <= -102 and rd('<i',4)[0] > 0:
        n = rd('<i',4)[0]; off[0]+=n
    if b['itemId'] == 3008:
        shields.append(b)

# 锚点链：area 锚点相对主 area 的格偏移（offy 链）
def anchor_chain(areas):
    chain = {a['index']: None for a in areas}
    prim = [a for a in areas if a['parent'] == -1][0]
    chain[prim['index']] = 0.0
    changed = True
    while changed:
        changed = False
        for a in areas:
            if a['parent'] >= 0 and chain[a['parent']] is not None and chain[a['index']] is None:
                chain[a['index']] = chain[a['parent']] + a['offy']
                changed = True
    return chain

chain = anchor_chain(areas)
print("锚点格链 (offy):", {k: round(v,1) for k,v in chain.items()})

# 理论纬圈（十二面体，dsp2b 全球盾常见）
THEORY = [0.0, 20.905, 35.264, 69.095, -20.905, -35.264, -69.095]

best = None
for g in np.arange(0.35, 0.41, 0.001):
    lats_rel = [(chain[s['area']] + s['oy']) * g for s in shields]
    votes = {}
    for t in THEORY:
        for lr in lats_rel:
            key = round(t - lr, 2)
            votes[key] = votes.get(key, 0) + 1
    top = sorted(votes.items(), key=lambda x: -x[1])[:3]
    if best is None or top[0][1] > best[0]:
        best = (top[0][1], g, lats_rel, top)

print("\n最佳 g 投票:", best[3], "g =", round(best[1], 4), "票数 =", best[0])
g = 0.38
phi_prim = -30.4
print(f"主 area 锚点纬度 φ_prim = {phi_prim:.2f}°")
print("\n每个盾的映射纬度（对照理论纬圈）:")
for s in sorted(shields, key=lambda x: (x['area'], x['oy'])):
    lat = phi_prim + (chain[s['area']] + s['oy']) * g
    lon_off = s['ox']
    w = areas[s['area']]['w']
    print(f"  area={s['area']}(w={w}) off=({lon_off:.0f},{s['oy']:.0f}) → lat={lat:+.2f}° lon_frac={lon_off/w*360:7.1f}°")
