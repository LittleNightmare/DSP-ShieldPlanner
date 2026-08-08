#!/usr/bin/env python3
"""检查社区蓝图 reformData（正确跳过全部建筑格式分支）"""
import struct, base64, gzip

def load(path):
    raw = open(path, encoding='utf-8', errors='replace').read()
    i1, i2 = raw.find('"'), raw.find('"', raw.find('"')+1)
    return gzip.decompress(base64.b64decode(raw[i1+1:i2]))

def skip_buildings(r, off, bcount):
    for i in range(bcount):
        marker = struct.unpack_from('<i', r, off[0])[0]; off[0] += 4
        if marker <= -102:
            off[0] += 4 + 2 + 2 + 1 + 12 + 4   # index, itemId, model, area, 3f, yaw
            itemId = struct.unpack_from('<h', r, off[0]-6)[0]
            if 2000 < itemId < 2010: off[0] += 4
            elif 2010 < itemId < 2020: off[0] += 32
            off[0] += 8 + 6 + 4
            pc = struct.unpack_from('<h', r, off[0])[0]; off[0] += 2 + 4*pc
            if struct.unpack_from('<i', r, off[0])[0] > 0:
                n = struct.unpack_from('<i', r, off[0]+4)[0]
                off[0] += 4 + n
            else:
                off[0] += 4
        elif marker <= -101:
            off[0] += 4 + 2 + 2 + 1 + 12 + 4
            itemId = struct.unpack_from('<h', r, off[0]-6)[0]
            if 2000 < itemId < 2010: off[0] += 4
            elif 2010 < itemId < 2020: off[0] += 32
            off[0] += 8 + 6 + 4
            pc = struct.unpack_from('<h', r, off[0])[0]; off[0] += 2 + 4*pc
        elif marker <= -100:
            off[0] += 1 + 24 + 12 + 4 + 4       # area, 6f, yaw, yaw2, tilt
            off[0] += 2 + 2 + 8 + 6 + 4          # itemId, model, 2i, 6b, recipe+filter
            pc = struct.unpack_from('<h', r, off[0])[0]; off[0] += 2 + 4*pc
        else:
            off[0] += 1 + 24 + 12 + 4 + 4        # area, 6f, yaw, yaw2, tilt
            off[0] += 2 + 8 + 6 + 4
            pc = struct.unpack_from('<h', r, off[0])[0]; off[0] += 2 + 4*pc

for name, path in [
    ("全球20盾+信号塔", "C:/Users/lvhao/Documents/Dyson Sphere Program/Blueprint/FactoryBluePrints/蓝图包_BP-Book/[TTenYX]全流程蓝图包v11.8/【0】黑雾战斗/0.防中继站/全球20盾+信号塔.txt"),
    ("防中继7行星护盾", "C:/Users/lvhao/Documents/Dyson Sphere Program/Blueprint/FactoryBluePrints/蓝图包_BP-Book/[TTenYX]全流程蓝图包v11.8/【0】黑雾战斗/0.防中继站/防中继7行星护盾.txt"),
    ("防袭击20盾+风电", "C:/Users/lvhao/Documents/Dyson Sphere Program/Blueprint/FactoryBluePrints/蓝图包_BP-Book/[TTenYX]全流程蓝图包v11.8/【0】黑雾战斗/0.防中继站/防袭击 全球20盾+海洋风电.txt"),
]:
    try:
        r = load(path)
    except Exception as e:
        print(name, "读取失败:", e); continue
    off = [0]
    def rd(fmt, size):
        v = struct.unpack_from(fmt, r, off[0]); off[0] += size; return v
    rd('<i',4); rd('<6i',24)
    ac = r[off[0]]; off[0]+=1
    for i in range(ac):
        off[0] += 2 + 2*6
    bc = rd('<i',4)[0]
    skip_buildings(r, off, bc)
    patch = rd('<i',4)[0]
    has = r[off[0]]; off[0]+=1
    if not has:
        print(f"{name}: patch={patch} 无 reformData")
        continue
    off[0]+=1  # reformData 版本字节
    rc = rd('<i',4)[0]
    print(f"{name}: patch={patch} rects={rc}")
    if rc > 0:
        from collections import Counter
        xs, ys, ws, hs, datas, areas = [], [], [], [], [], []
        for j in range(min(rc, 200)):
            x,y,w,h,d,a = struct.unpack_from('<hhhBBh', r, off[0])
            off[0] += 10
            xs.append(x); ys.append(y); ws.append(w); hs.append(h); datas.append(d); areas.append(a)
        print(f"  x[{min(xs)}..{max(xs)}] y[{min(ys)}..{max(ys)}]")
        print(f"  w={dict(Counter(ws))} h={dict(Counter(hs))} data={dict(Counter(datas))} area={dict(Counter(areas))}")
        print(f"  前 8 个 rect: {[(xs[i],ys[i],ws[i],hs[i],datas[i],areas[i]) for i in range(min(8,rc))]}")
