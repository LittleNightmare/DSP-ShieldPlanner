# TODO

## 蓝图机制分析结论（2026-08-09 定案，反编译验证）

多 area 全球蓝图（7-area 分层模板）的**游戏机制限制**，全部经
`BlueprintUtils.RefreshBuildPreview / SnapTropic / GenerateAreaGratBoxByBPData /
RecalculateCursorPos` 反编译确认，非 mod bug：

1. **经度相位跟随光标**：多 area 蓝图锚点 = 光标（`RecalculateCursorPos` 多 area 分支不做
   cursorOffset 补偿），建筑经度 = 光标经度 + 蓝图内偏移 → **蓝图无法表达绝对经度**。
   - 社区 20 盾蓝图覆盖全球（每经度都有盾）→ 漂移视觉无差别；
   - **补洞蓝图（少数盾）漂移后无法与已有护盾对齐** → 补洞场景已定案用 F10 代拍。
2. **旋转/高纬限制**：`GenerateAreaGratBoxByBPData` 主 area 覆盖 = 光标纬度 ± 主 area 高；
   旋转（R，yaw=90° 宽高互换）或光标 |纬度| 过高 → 覆盖越出极点 → 报
   **"蓝图子区域被分割"**（BlueprintAreaNotEnoughSpace）。正确姿势：**赤道附近 + 0° 旋转**。
   （UXAssist 的"移除部分建造条件"只 patch 建筑级条件，不解除此区域级限制。）
3. **自带地基不可行**：`RefreshBuildPreview` 中 reform rect 内任一纬度的经度格数与锚点
   不一致（每 5 纬度格 = 1.8° 变化一次）即报 BlueprintAreaCrossTropic（"被子回归线分割"）。
   多 area 蓝图 + rects 必然触发 → **社区全球蓝图全都不带地基**；地基由游戏粘贴时原生补
   （BuildingNeedReform + Shift+F）。`PlannerOptions.BlueprintReform` 保留但恒降级。
4. **坐标映射校准**：g=0.38°/格、主锚点 -30.4°（对社区蓝图 20 盾最小二乘拟合）；
   纬圈 {0, ±20.9, ±58.9} 为社区布局（非标准十二面体 ±35.3/±69.1——后者放不进 area 分层）。
   `tools/prototype/calibrate_bp.py` 可复现校准；`generated_bp_coords.txt`（mod 导出）+
   `parse_bp.py` 可交叉验证。

## UI（后续主项）

- [ ] mod 配置界面（BepInEx 配置或游戏内 UI）：α 覆盖角、防降落/满盾档位、禁点选项
      （建筑/矿脉/膨胀）、地基行为、F10 代拍后自动验证开关
- [ ] F11 蓝图模式下的视觉引导：生成时在日志/屏幕提示"赤道 + 0° 旋转"（当前仅日志）
- [ ] 求解进度可视化（当前仅日志"后台计算中…"）

## 边界安全（待处理）

- [ ] **F10 连续触发**：点击后约 10-15s 求解期间再次按 F10/F11——当前状态机
      `_task != null` 时新触发会覆盖 `_taskPlanet/_taskExisting` 等字段，**旧任务完成后
      用新字段落地 → 可能把蓝图/建筑放错星球或错模式**。需防重入（忽略新触发或排队）。
- [ ] **求解期间离开星球**：`_taskPlanet` 持有旧星球引用，完成后对非当前星球
      `AddPrebuildData` 的行为未验证（建筑会建在旧星球？预建造队列归属？）。
      需实测：离开后任务完成是否报错/落错星球，是否应取消任务或加提示。
- [ ] **求解期间打开粘贴模式**（F11 后未确认又按 F9）：OpenBlueprintPasteMode 状态叠加。
- [ ] **加载/卸载存档**：`_task` 跨存档存活（PlanetData 引用失效）——切档后任务完成的
      NRE 防护。
- [ ] **F10 材料不足**：AddPrebuildDataWithComponents 挂起后补的日志确认（当前依赖游戏行为）。
- [ ] **离开星球后 F12 诊断**：`GameMain.localPlanet` 为空时的空引用防护（当前 F12 主线程
      处理，需验证）。

## 算法/功能（V2）

- [ ] 20 盾布局五边形面中心洞的协同松弛（单点松弛无效，V1 已绕过：α=38.05 余量 0.7° 吸收）
- [ ] F10 地基选项：默认仅提示"N 个位置无地基需手动补"；可选项自动铺（明示免费，
      不消耗材料——需与用户确认是否符合"尊重游戏规则"立场）
- [ ] 矿脉禁点（veinPool）实测验证（代码已支持，未测）
- [ ] 半透明防降落档（α=52°/7 盾）在 400m+ 星球的实测定标
- [ ] 满盾 α 按星球半径动态计算（ComputeFullAlpha 已有）的跨星球验证
