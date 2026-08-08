"""提取 ComputeShader 的 DXBC 字节码并用 d3dcompiler_47.dll 反汇编，找 _K 公式。"""
import struct, ctypes, ctypes.wintypes as wt
import re

raw = open('raw_shader_10236.bin', 'rb').read()

# 在序列化数据里找 DXBC 魔数（Unity 存 [u32 chunkLen]["DXBC"...]）
i = raw.find(b'DXBC')
print(f"DXBC 魔数 @ {i}, 文件总长 {len(raw)}")

ln = struct.unpack('<I', raw[i-4:i])[0]
print(f"chunk 长度: {ln}")
# Unity 布局：DXBC 魔数后有 16 字节扩展头，totalSize 在 offset 24（此处=8260 与 chunk 长一致）
blob = raw[i:i+ln]   # 从魔数开始
print(f"DXBC 头: version={struct.unpack('<I', blob[20:24])[0]}, totalSize={struct.unpack('<I', blob[24:28])[0]}, chunks={struct.unpack('<I', blob[28:32])[0]}")
open('atfield.dxbc', 'wb').write(blob)

# D3DDisassemble
d3d = ctypes.WinDLL('d3dcompiler_47.dll')
D3DDisassemble = d3d.D3DDisassemble
D3DDisassemble.restype = ctypes.HRESULT

class ID3DBlob(ctypes.Structure):
    pass
ID3DBlobPtr = ctypes.POINTER(ID3DBlob)

pBlob = ID3DBlobPtr()
hr = D3DDisassemble(blob, len(blob), 0, None, ctypes.byref(pBlob))
if hr != 0:
    print(f"!! D3DDisassemble 失败 HRESULT=0x{hr & 0xffffffff:08X}")
    exit(1)

# ID3DBlob vtable: [0]=QueryInterface [1]=AddRef [2]=Release [3]=GetBufferPointer [4]=GetBufferSize
vtbl = ctypes.cast(pBlob, ctypes.POINTER(ctypes.c_void_p))
GetBufferPointer = ctypes.WINFUNCTYPE(wt.LPVOID, wt.LPVOID)(vtbl[3])
GetBufferSize = ctypes.WINFUNCTYPE(wt.UINT, wt.LPVOID)(vtbl[4])
Release = ctypes.WINFUNCTYPE(wt.ULONG, wt.LPVOID)(vtbl[2])

buf = GetBufferPointer(pBlob)
size = GetBufferSize(pBlob)
asm = ctypes.string_at(buf, size).decode('utf-8', errors='replace')
open('atfield_disasm.txt', 'w', encoding='utf-8').write(asm)
Release(pBlob)
print(f"反汇编成功: {len(asm)} 字符 → atfield_disasm.txt")

# 找 _K / 2.1 常量相关指令
print("=== 常量 2.1f (0x40066666) 相关指令 ===")
k2 = struct.pack('<f', 2.1)
for m in re.finditer(re.escape(k2), raw):
    pass
lines = asm.splitlines()
hits = [l for l in lines if '2.1' in l or '40066666' in l.lower() or '2.100000' in l.lower()]
print(f"含 2.1 的行: {len(hits)}")
for l in hits[:10]:
    print("  ", l.strip()[:120])
