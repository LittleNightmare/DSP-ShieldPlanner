import sys
sys.path.insert(0, '.')
from parse_bp import parse_bp
import struct, base64, gzip

# 复用 parse_bp 的解析逻辑但返回数据
def load(path):
    raw = open(path, encoding='utf-8', errors='replace').read()
    i1, i2 = raw.find('"'), raw.find('"', raw.find('"')+1)
    data = gzip.decompress(base64.b64decode(raw[i1+1:i2]))
    return raw, data

path = "C:/Users/lvhao/Documents/Dyson Sphere Program/Blueprint/FactoryBluePrints/蓝图包_BP-Book/[TTenYX]全流程蓝图包v11.8/【0】黑雾战斗/0.防中继站/全球20盾+信号塔.txt"
raw, r = load(path)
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

print(f"护盾 {len(shields)} 个:")
from collections import Counter
print("area 分布:", dict(Counter(s['area'] for s in shields)))
for s in sorted(shields, key=lambda x: x['oy']):
    a = areas[s['area']]
    print(f"  area={s['area']}(seg={a['segments']},w={a['w']},h={a['h']}) off=({s['ox']:.1f},{s['oy']:.1f}) yaw={s['yaw']:.1f}")
