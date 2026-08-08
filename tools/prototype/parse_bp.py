#!/usr/bin/env python3
"""DSP 蓝图结构解析器（BlueprintData.Import 二进制格式，0.10.29+）
用法: parse_bp.py <蓝图.txt> [更多.txt...]
"""
import base64, gzip, struct, sys, urllib.parse

def read_str(r):
    n = struct.unpack('<I', r.read(4))[0]
    return r.read(n).decode('utf-8', errors='replace')

def parse_bp(path):
    raw = open(path, encoding='utf-8', errors='replace').read()
    i1 = raw.find('"')
    i2 = raw.find('"', i1 + 1)
    b64 = raw[i1 + 1:i2]
    data = gzip.decompress(base64.b64decode(b64))
    r = data if isinstance(data, bytes) else data
    off = [0]
    def rd(fmt, size):
        v = struct.unpack_from(fmt, r, off[0]); off[0] += size; return v

    header = raw[:i1]
    # 头部：BLUEPRINT:0,{patch},{icon0..4},{ts},{ver},{name},{desc}
    hp = header.split(',')
    print(f"== {path.split('/')[-1]} ==")
    print(f"patch={hp[1]} icon=({hp[2]},{hp[3]},{hp[4]}) gameVer={hp[7] if len(hp)>7 else '?'}")

    version = rd('<i', 4)[0]
    cursor_x, cursor_y, cursor_ta, drag_x, drag_y, prim = rd('<6i', 24)
    area_count = r[off[0]]; off[0] += 1
    print(f"version={version} cursorOffset=({cursor_x},{cursor_y}) cursorTarget={cursor_ta} "
          f"dragBox=({drag_x},{drag_y}) primaryArea={prim} areas={area_count}")
    areas = []
    for i in range(area_count):
        a = {}
        a['index'] = struct.unpack_from('<b', r, off[0])[0]; off[0] += 1
        a['parent'] = struct.unpack_from('<b', r, off[0])[0]; off[0] += 1
        a['tropic'] = rd('<h', 2)[0]
        a['segments'] = rd('<h', 2)[0]
        a['offx'] = rd('<h', 2)[0]
        a['offy'] = rd('<h', 2)[0]
        a['w'] = rd('<h', 2)[0]
        a['h'] = rd('<h', 2)[0]
        areas.append(a)
        print(f"  area[{a['index']}] parent={a['parent']} seg={a['segments']} "
              f"size={a['w']}x{a['h']} tropic={a['tropic']} off=({a['offx']},{a['offy']})")

    bcount = rd('<i', 4)[0]
    print(f"buildings={bcount}")
    buildings = []
    for i in range(bcount):
        marker = rd('<i', 4)[0]
        if marker <= -101:   # -102 新格式（含 content）；-101 新格式（无 content）
            b = {}
            b['index'] = rd('<i', 4)[0]
            b['itemId'] = rd('<h', 2)[0]
            b['model'] = rd('<h', 2)[0]
            b['area'] = struct.unpack_from('<b', r, off[0])[0]; off[0] += 1
            b['ox'], b['oy'], b['oz'] = rd('<3f', 12)
            b['yaw'] = rd('<f', 4)[0]
            if 2000 < b['itemId'] < 2010:
                b['tilt'] = rd('<f', 4)[0]
            elif 2010 < b['itemId'] < 2020:
                b['tilt'] = rd('<f', 4)[0]
                b['pitch'] = rd('<f', 4)[0]
                b['ox2'], b['oy2'], b['oz2'] = rd('<3f', 12)
                b['yaw2'] = rd('<f', 4)[0]
                b['tilt2'] = rd('<f', 4)[0]
                b['pitch2'] = rd('<f', 4)[0]
            else:
                b['tilt'] = 0.0
            rd('<ii', 8)          # tempOutputObjIdx, tempInputObjIdx
            off[0] += 6           # 6 sbyte slots
            rd('<hh', 4)          # recipeId, filterId
            pc = rd('<h', 2)[0]
            if pc > 0: off[0] += 4 * pc
            if marker <= -102 and rd('<i', 4)[0] > 0:
                read_str(r)
            buildings.append(b)
        else:
            # 旧格式（<=-101 或正常）——本包蓝图都是新格式，标记跳过
            print(f"  !! b[{i}] 旧格式 marker={marker}")
            break

    for b in buildings[:6]:
        print(f"  b[{b['index']}] area={b['area']} item={b['itemId']} "
              f"off=({b['ox']:.2f},{b['oy']:.2f},{b['oz']:.2f}) yaw={b['yaw']}")
    # 统计
    from collections import Counter
    print("  坐标范围: x[%.1f..%.1f] y[%.1f..%.1f] z[%.1f..%.1f]" % (
        min(b['ox'] for b in buildings), max(b['ox'] for b in buildings),
        min(b['oy'] for b in buildings), max(b['oy'] for b in buildings),
        min(b['oz'] for b in buildings), max(b['oz'] for b in buildings)))
    print("  item 分布:", dict(Counter(b['itemId'] for b in buildings)))

    # reform
    if version >= 2:
        patch = rd('<i', 4)[0]
        has_reform = r[off[0]]; off[0] += 1
        if has_reform:
            off[0] += 1  # reformData 版本字节
            rcount = rd('<i', 4)[0]
            print(f"reformRects={rcount} (patch={patch})")
            if rcount > 0:
                rr = struct.unpack_from('<hhhBBh', r, off[0])
                print(f"  reform[0]: x={rr[0]} y={rr[1]} w={rr[2]} h={rr[3]} data={rr[4]} area={rr[5]}")
        else:
            print(f"reform: 无 (patch={patch})")
    print()

if __name__ == '__main__':
    for p in sys.argv[1:]:
        parse_bp(p)
