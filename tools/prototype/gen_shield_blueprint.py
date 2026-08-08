#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
DSP 护盾蓝图生成器（原型）— 生成 .dspb 蓝图文件（-102 版格式，0.10.34.28281+）
用法: python gen_shield_blueprint.py <输出.txt> <itemId> <model> <x> <y> <z> [yaw]
坐标：蓝图本地坐标（米，x 右 / y 高 / z 前），粘贴时对齐星球格点
"""
import base64, gzip, struct, sys, time, urllib.parse

def s7(s):
    """.NET 7-bit encoded int 长度前缀 + UTF-8"""
    b = s.encode('utf-8')
    ln = len(b)
    out = bytearray()
    while True:
        c = ln & 0x7F
        ln >>= 7
        if ln: out.append(c | 0x80)
        else: out.append(c); break
    return bytes(out) + b

def build_building(index, item_id, model, x, y, z, yaw=0.0, area=0):
    """-102 版建筑（护盾 3008：无 tilt/无额外字段/无参数/无信标）"""
    b = bytearray()
    b += struct.pack('<i', -102)          # num 版本
    b += struct.pack('<i', index)         # index
    b += struct.pack('<h', item_id)       # itemId
    b += struct.pack('<h', model)         # model
    b += struct.pack('<b', area)          # area
    b += struct.pack('<3f', x, y, z)      # xyz
    b += struct.pack('<f', yaw)           # yaw
    b += struct.pack('<i', 0)             # outObj
    b += struct.pack('<i', 0)             # inObj
    b += bytes(6)                          # 连接槽×6
    b += struct.pack('<h', 0)             # recipeId
    b += struct.pack('<h', 0)             # filterId
    b += struct.pack('<h', 0)             # params 长度=0
    b += struct.pack('<i', 0)             # content 长度=0（信标）
    return bytes(b)

def make_blueprint(buildings, name='护盾', desc='DSP ShieldPlanner 生成', author='DSP ShieldPlanner',
                   game_version='0.10.34.28529', icon=3008, area_size=(100, 100), tropic=0, seg=0):
    # META
    d = bytearray()
    d += struct.pack('<i', 2)             # version (>=2 含地基数据区)
    d += struct.pack('<2i', 0, 0)         # cursor
    d += struct.pack('<i', 0)             # cursorArea
    d += struct.pack('<2i', 0, 0)         # drag
    d += struct.pack('<i', 0)             # primaryArea
    # areas
    d += struct.pack('<B', 1)             # numAreas
    d += struct.pack('<bbhh2h2h', 0, 0, tropic, seg, 0, 0, area_size[0], area_size[1])  # 14B
    # buildings
    d += struct.pack('<i', len(buildings))
    for bb in buildings:
        d += bb
    # 尾部（version>=2）：patch + hasReform=0
    d += struct.pack('<i', 0)             # patch
    d += struct.pack('<B', 0)             # hasReform（无地基）

    blob = gzip.compress(bytes(d), 9)

    # header cells（URL 编码，逗号分隔）
    cells = [
        '1',                              # flag0：新版（含 author/customVersion/externalFields）
        '0',                              # layout
        str(icon), '0', '0', '0', '0',    # icons×5
        '0',                              # cells[7] 保留?
        str(int(time.time() * 1e7)),      # time (.NET ticks 近似)
        game_version,
        urllib.parse.quote(name),         # shortDesc
        urllib.parse.quote(author),       # author
        '',                               # customVersion
        '',                               # externalFields
        urllib.parse.quote(desc),         # desc
    ]
    b64 = base64.b64encode(blob).decode()
    return f"BLUEPRINT:{','.join(cells)}\"{b64}\""

if __name__ == '__main__':
    out = sys.argv[1]
    item = int(sys.argv[2]); model = int(sys.argv[3])
    x = float(sys.argv[4]); y = float(sys.argv[5]); z = float(sys.argv[6])
    yaw = float(sys.argv[7]) if len(sys.argv) > 7 else 0.0
    bp = make_blueprint([build_building(0, item, model, x, y, z, yaw)])
    open(out, 'w', encoding='utf-8').write(bp)
    print(f"已生成: {out} (建筑 {item} model={model} @ ({x},{y},{z}))")
