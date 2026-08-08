"""解析 dsp2b 20 盾蓝图的 areas 结构（参考实现用）"""
import base64, gzip, struct, sys

BP = ("H4sIAAAAAAAAC42YXUxcRRTHz90PoNCWWkVcrYIWlX5RCwWqgLB7r+IXttpSv8qHWlujTbAPJo0vrNE3TWt8aAyxoU2MX/WlTUpNExKMiTQ+GMWvPpj6INgaeMBEtB+w45yZnTuH6Oy5Nznsf8P97TlzZu6ZM9cDgN88gMflZ0LaV3GAtzytS8GLwzaIwZ/iDa8cvFgcdkMcLohJLwXyCxyQN10QQSwFcXn/UfntG5GM10NCAJwFUD93DJL5/0kl/1eU1Fw9IFdcpH8zBfibJcXaXwrQ35KSGLTKb+Ww2kvAi6CvBGR/8IUYznjvpJoX6fw1VNIJIn8BuTw9wi8JYPW3H1Q1orngmIa/ILDVv9ZNrUEbK3vX+z84jvDC4HkJDCiAai5snIiEl0VgXAFUc3BSJ+wiSdjFyAkrQliIyxoYS41QzcHFOvR54m3+P55dCSvB0IVoDS6LjQqgGmCzj+byvETbQf9H0d6hQ7X6pb/71qG5PJeidw/q/TOiL62yTTQ35jKEc2KTPyuqFEA1N+almDQvO+M3QFaFSjXneRkmzIO2ICfK0wom+tXZY5+gueDlaqo69gUyAF+FSvR70x+uRXPB5aAWSUbObZGvp8pqLuwVFi4lcKkfJWHXWHg8Y+FoD8ZKhHOiTi/JV/acppqDr0V4QZSF65lqDr5Oh70zBKjm4Ao75gEy5miV5HoDy+Kc9s5+1kw1B1ca+Kr4KK2LgdXcVN0AqgwdtNWDasZzCuEYHA2TRPXQ5xVNyhzwjcozvKYBNU6qC3u+CWFPesuJBgVQnZwqGUFzwasMLMRURj+SVnOebzZjnsbqIZck1T+VVZxCc8G3GM9yyn1dw6zuvnq4Cc0FV0lLxiArgf60t+X701RzYVcb+C9xKK2nympzk2uR3IpwTpzwTaGnmiv6twFWT+iz1ZNoLuzVoKrnpJzbQyrDVNeVrmpCc4VdA2qbndRJUtWD6sKebwf1YCwPPJwe9WBYveNKSyOaC75DwWMbgrBiUs1k+04ddk1gxrlYF4ZrDWzHSXXhMa9RYUOXHfMiXRheC2p/HiX782jk/Xkdhr0M+jMzCEhvVHPwegOb9Uw1l7ANOOYEvJ0x46Sa81xnYFU9ZIap5uCNFh4mcLSN7i6EkzARAlRz8CbteWnGFHqqObjehK3KbT5sozm4wcBz+YpJ9c/Zl5vQXPBmaXGc23lRprxRPbHy+AiaC240cAIuhYvEaHOTa5E0IYwV0wBUczDeEPckYEKlmkvYFkyYGDxhO32iOfhu9Iy1elYMq3JLNVe375Hm5USv/7sYzrfMVnNwC4a90L4viGMTg30Y0Rzcin+wQcdP06wbvf3crvVoLrhN3SiPBudygx3mmGA0N1X3ang09Eb17PtHPkZzeW43sPVsdeV305+iuTx3ICsGZ8IMU80lLA1qhbUFv+DcKs9W/7HiwHE0F5wBdQyuCa6If8Idw+rCCfMN7MkKokO1+lJtrBHN5TmA/HYzFx7ErOa22PtAPRi9gWkZqTY3ueD7leeOvUHY3VPNwJ0KzvZYgGomYQ9A/kQXHg2oZjw/aOFxAkc7Vz2k4f1kzPsjj/lhBY91B2HpoZqBHwH9rgSoN/t6Z3gIzQV3IYztoplbquc6h0+hubL9KORXmPXcFXnMWw1szhWLdWF4m/VszhVUF4Yf01MV2AxTzcD6dWG2xT4MRC/0nBlBc8Hb9TzX2yRRzXjeAWHXm1+SVDNwt4UHCBztwdip4dog7ICoZuAnrOci0qxHe0/ypIHD0zrVDPyUgqGaZNjqlsNvHkFzwU8bz+FRn+r85XownkFYtFeGq4pqLuxdkD8a2XcGyyPDPQYOW0aqGbhXjzlJylAysuc+G/YUCTvaI9kPaqOb9O3OaPXWkolGNFe2nzWwwK5PeaO6sOfnTNimTab69eavG9Fc8POgOsDWIAbVGd0BWs21FbtBbbHnffPGkWou7BdAHURP+uZd52JdGN5jPJuWkWoO3quzfdK346S6MPwv1jeWh3UZAAA=")

data = base64.b64decode(BP)
raw = gzip.decompress(data)
print(f"解压后 {len(raw)} 字节")

o = 0
def ri32():
    global o
    v = struct.unpack_from('<i', raw, o)[0]; o += 4; return v
def rbyte():
    global o
    v = raw[o]; o += 1; return v
def rshort():
    global o
    v = struct.unpack_from('<h', raw, o)[0]; o += 2; return v
def rsbyte():
    global o
    v = struct.unpack_from('<b', raw, o)[0]; o += 1; return v

ver = ri32(); cx = ri32(); cy = ri32(); cta = ri32(); dbx = ri32(); dby = ri32(); pa = ri32()
n_area = rbyte()
print(f"Version={ver} cursor=({cx},{cy}) targetArea={cta} dragBox=({dbx},{dby}) primaryArea={pa} areaCount={n_area}")
areas = []
for i in range(n_area):
    idx = rsbyte(); pidx = rsbyte(); ta = rshort(); seg = rshort(); ax = rshort(); ay = rshort(); w = rshort(); h = rshort()
    areas.append((idx, pidx, ta, seg, ax, ay, w, h))
n_build = ri32()
print(f"buildings={n_build}")
for i in range(n_area):
    idx, pidx, ta, seg, ax, ay, w, h = areas[i]
    print(f"  area[{i}]: idx={idx} parent={pidx} tropicAnchor={ta}(={ta/10:.1f}°) segments={seg} anchor=({ax},{ay}) size={w}×{h}")
