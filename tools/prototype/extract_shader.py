# 提取护盾相关 shader 源码（UnityPy）
import UnityPy, sys, re

GAME = "D:/Steam/steamapps/common/Dyson Sphere Program/DSPGAME_Data"
targets = ["resources.assets", "sharedassets0.assets", "globalgamemanagers.assets"]

found = []
for tf in targets:
    path = f"{GAME}/{tf}"
    try:
        env = UnityPy.load(path)
    except Exception as e:
        print(f"[skip] {tf}: {e}")
        continue
    for obj in env.objects:
        try:
            if obj.type.name in ("Shader", "ComputeShader", "Material"):
                d = obj.read()
                name = getattr(d, 'm_Name', '') or ''
                if any(k in name.lower() for k in ('atfield', 'shield', 'field', 'planet')):
                    found.append((tf, obj.type.name, name, obj.path_id, d))
        except Exception:
            pass
    print(f"[done] {tf}")

print(f"\n== 命中 {len(found)} 个护盾相关资源 ==")
for tf, t, name, pid, d in found:
    print(f"  {tf} | {t} | {name} | path_id={pid}")

# 导出 shader 源码
for tf, t, name, pid, d in found:
    if t in ("Shader", "ComputeShader"):
        try:
            blob = d.m_Shader if hasattr(d, 'm_Shader') else None
            # UnityPy: shader 导出文本
            txt = d.export()
            out = f"shader_{name.replace(' ', '_')}.txt"
            open(out, 'wb').write(txt if isinstance(txt, bytes) else txt.encode('utf-8', errors='replace'))
            print(f"  -> 已导出 {out} ({len(txt)} bytes)")
        except Exception as e:
            print(f"  !! 导出失败 {name}: {e}")
