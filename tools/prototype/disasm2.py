"""D3DDisassemble 独立调试：正确 argtypes + vtable 调用"""
import struct, ctypes, ctypes.wintypes as wt

raw = open('raw_shader_10236.bin', 'rb').read()
i = raw.find(b'DXBC')
ln = struct.unpack('<I', raw[i-4:i])[0]
blob = raw[i:i+ln]

d3d = ctypes.WinDLL('d3dcompiler_47.dll')
D3DDisassemble = d3d.D3DDisassemble
D3DDisassemble.argtypes = [wt.LPVOID, ctypes.c_size_t, wt.UINT, wt.LPCSTR, ctypes.POINTER(ctypes.c_void_p)]
D3DDisassemble.restype = ctypes.HRESULT

pBlob = ctypes.c_void_p()
hr = D3DDisassemble(blob, len(blob), 0, None, ctypes.byref(pBlob))
print(f'D3DDisassemble hr = {hr & 0xffffffff:#010x}, pBlob = {pBlob.value:#x}')
if hr != 0:
    exit(1)

vtbl = ctypes.cast(pBlob, ctypes.POINTER(ctypes.c_void_p))
for i in range(5):
    print(f'  vtable[{i}] = {vtbl[i]:#x}')

# GetBufferPointer / GetBufferSize / Release
func_ptr = vtbl[3]
GetBufferPointer = ctypes.WINFUNCTYPE(wt.LPVOID, wt.LPVOID)(func_ptr)
func_ptr = vtbl[4]
GetBufferSize = ctypes.WINFUNCTYPE(wt.UINT, wt.LPVOID)(func_ptr)
func_ptr = vtbl[2]
Release = ctypes.WINFUNCTYPE(wt.ULONG, wt.LPVOID)(func_ptr)

buf = GetBufferPointer(ctypes.c_void_p(pBlob.value))
size = GetBufferSize(ctypes.c_void_p(pBlob.value))
print(f'buffer = {buf:#x}, size = {size}')
asm = ctypes.string_at(buf, size).decode('utf-8', errors='replace')
open('atfield_disasm.txt', 'w', encoding='utf-8').write(asm)
print(f'反汇编完成: {len(asm)} 字符 → atfield_disasm.txt')
Release(ctypes.c_void_p(pBlob.value))
