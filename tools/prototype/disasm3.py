"""D3DDisassemble 规范 COM vtable 调用"""
import struct, ctypes, ctypes.wintypes as wt

raw = open('raw_shader_10236.bin', 'rb').read()
i = raw.find(b'DXBC')
ln = struct.unpack('<I', raw[i-4:i])[0]
blob = raw[i:i+ln]

class ID3DBlobVtbl(ctypes.Structure):
    _fields_ = [("QueryInterface", ctypes.c_void_p), ("AddRef", ctypes.c_void_p), ("Release", ctypes.c_void_p),
                ("GetBufferPointer", ctypes.c_void_p), ("GetBufferSize", ctypes.c_void_p)]
class ID3DBlob(ctypes.Structure):
    _fields_ = [("lpVtbl", ctypes.POINTER(ID3DBlobVtbl))]

d3d = ctypes.WinDLL('d3dcompiler_47.dll')
D3DDisassemble = d3d.D3DDisassemble
D3DDisassemble.argtypes = [wt.LPVOID, ctypes.c_size_t, wt.UINT, wt.LPCSTR, ctypes.POINTER(ctypes.POINTER(ID3DBlob))]
D3DDisassemble.restype = ctypes.HRESULT

pBlob = ctypes.POINTER(ID3DBlob)()
hr = D3DDisassemble(blob, len(blob), 0, None, ctypes.byref(pBlob))
print(f'hr = {hr & 0xffffffff:#010x}')
if hr != 0:
    exit(1)

GetBufferPointer = ctypes.WINFUNCTYPE(wt.LPVOID, ctypes.POINTER(ID3DBlob))(pBlob.contents.lpVtbl.contents.GetBufferPointer)
GetBufferSize = ctypes.WINFUNCTYPE(wt.UINT, ctypes.POINTER(ID3DBlob))(pBlob.contents.lpVtbl.contents.GetBufferSize)
Release = ctypes.WINFUNCTYPE(wt.ULONG, ctypes.POINTER(ID3DBlob))(pBlob.contents.lpVtbl.contents.Release)

buf = GetBufferPointer(pBlob)
size = GetBufferSize(pBlob)
print(f'buffer = {buf:#x}, size = {size}')
asm = ctypes.string_at(buf, size).decode('utf-8', errors='replace')
open('atfield_disasm.txt', 'w', encoding='utf-8').write(asm)
print(f'反汇编完成: {len(asm)} 字符 → atfield_disasm.txt')
Release(pBlob)
