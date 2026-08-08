import UnityPy, re
GAME = "D:/Steam/steamapps/common/Dyson Sphere Program/DSPGAME_Data"
env = UnityPy.load(f"{GAME}/resources.assets")
for obj in env.objects:
    if obj.type.name == "ComputeShader" and obj.path_id in (10236, 10239):
        raw = obj.get_raw_data()
        print(f"path_id={obj.path_id} size={len(raw)}")
        # 找可读字符串里的关键词
        for kw in [b'Generator', b'_K', b'FieldAlt', b'Radius', b'hlsl', b'DXBC', b'cos', b'pow']:
            cnt = raw.count(kw)
            if cnt: print(f"  {kw.decode()}: {cnt} 处")
        # 提取所有可打印字符串（shader 源码/常量池线索）
        strs = re.findall(rb'[\x20-\x7e]{6,}', raw)
        interesting = [s for s in strs if any(k in s.lower() for k in (b'generator', b'field', b'radius', b'atfield', b'cos', b'pow', b'dist'))]
        for s in interesting[:30]:
            print("   >", s.decode(errors='replace')[:120])
        # 保存原始字节供深度分析
        open(f"raw_shader_{obj.path_id}.bin", 'wb').write(raw)
