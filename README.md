# DSP ShieldPlanner（戴森球计划 · 护盾规划器）

游戏内 mod：读取星球真实数据 → 球面覆盖求解（护盾最省数量/避开建筑）→
**一键批量放置（代拍）** 或 **生成全球蓝图粘贴** → 读 `globeFillRatio` 实测验证。

## 功能与按键

主入口是 `Ctrl+Shift+F8` 设置面板，面板上的「计划 / 代拍 / 蓝图 / 诊断」四个按钮覆盖全部功能。
快捷键**默认只绑定面板开关**，其余默认不绑定（避免与游戏/其它 mod 的 F 键冲突），
按需在 `BepInEx/config` 的 `[Hotkeys]` 段绑定（留空 = 不绑定）：

| 配置项 | 默认 | 功能 |
|---|---|---|
| `TogglePanel` | `Ctrl+Shift+F8` | 打开/关闭设置面板 |
| `Plan` | 不绑定 | 只计算计划（日志输出新增盾数与覆盖%） |
| `Place` | 不绑定 | **代拍**：计算并直接放置（绝对坐标，避让建筑/已有盾；完成后提示，充能完成后用「诊断」读最终覆盖%） |
| `Blueprint` | 不绑定 | 生成**全球粘贴蓝图**（预览确认 + 游戏原生补地基；仅全新铺设用） |
| `Diagnostic` | 不绑定 | 实测诊断（护盾数/充能阶段/填充度/防御覆盖度/反推 α） |

## 设置面板

按 `Ctrl+Shift+F8` 打开游戏内设置面板，可切换满盾/防降落模式，选择按星球半径自动计算 α
或手动设置覆盖角，并调整建筑、矿脉及禁点膨胀选项。面板还提供蓝图地基行为开关；求解期间会
显示进度状态并禁用计划、代拍与蓝图按钮。

## 使用分工（重要）

- **补洞**（星球已有护盾）：用面板 **「代拍」按钮**。蓝图（多 area）布局相对光标展开、经度相位跟随光标，**机制上无法与已有护盾精确对齐**；代拍是绝对坐标，无此问题。
- **全新铺设**：面板「蓝图」按钮。粘贴姿势：**光标放赤道附近 + 保持 0° 旋转（不按 R）**，否则游戏报"蓝图子区域被分割"（社区全球蓝图同样受此限制）。
- 地基：蓝图模式由游戏粘贴时原生补（提示后 Shift+F）；代拍暂不铺地基（TODO）。

## 核心参数

- 满盾覆盖角 `α=38.05°`（物理场高度 60.8m + 星球半径几何推导，400m 星球），20 盾 100% 覆盖；防降落半透明档 α=52°，7 盾。α 按星球 `realRadius` 动态计算（非固定 R=200）。
- 求解器：Sloane 种子（20 盾=社区校准布局纬圈 {0, ±20.9, ±58.9}）→ 种子修复 → 松弛 → 活跃候选池贪心 → 删除测试 → 独立网格复验。纯 C# 零依赖（自实现 SVec3，禁 System.Numerics），后台线程异步求解。
- 落地口径：求解采样纳入游戏物理网格判定点（2617 顶点），双方案对比——A=极限最少盾、B=加强（按薄弱顶点动态补冗余，上限 6）。⚠️「网格判定点覆盖%」是角度近似口径，官方覆盖以「诊断」（面板按钮）「防御覆盖度」为准；代拍/蓝图默认放 B，A 数字打进日志。
- 禁点：全部建筑（含传送带/电线杆，3×3 不压线）+ 已有护盾（防重复）+ 可选矿脉；候选格点用游戏真实格网（`aux.mainGrid.SnapTo`）。

## 构建与部署

```bash
dotnet build src/DSP.ShieldPlanner/DSP.ShieldPlanner.csproj -c Release
bash scripts/build-deploy.sh    # 编译 + 部署 r2modman Default profile（需先关游戏）
```

## 测试

```bash
dotnet run --project tests/SolverTest -c Release   # 12 场景：覆盖/补洞/性能（10万禁点 <1s）/映射自洽
```

## 发布（Thunderstore）

根目录已含 Thunderstore 打包件：`manifest.json`（依赖 `xiaoye97-BepInEx`）+ `icon.png`
（256×256 占位图标，可替换）。一键组装可上传包：

```bash
bash scripts/build-thunderstore.sh   # 编译 + 组装 dist/DSPShieldPlanner-<版本>.zip
```

包名 `DSPShieldPlanner`，版本号单一来源于 `manifest.json`，与 `PluginInfo.PLUGIN_VERSION`
保持一致（当前 0.5.0）。上传用 Thunderstore CLI（`tcli`）或网页端；代码以 MIT 许可开源（`LICENSE`）。

## 目录

- `src/DSP.ShieldPlanner.Solver/` — 纯算法库（netstandard2.0 零依赖）：球面覆盖求解、3D 分桶索引
- `src/DSP.ShieldPlanner/` — mod 本体：快照扫描、放置、蓝图生成、诊断
- `tests/SolverTest/` — 求解器场景回归
- `docs/decompiled/` — 游戏反编译参考（BlueprintUtils/BlueprintData/BuildTool_BlueprintPaste 等）
- `tools/prototype/` — Python 原型：球面覆盖、蓝图二进制解析（`parse_bp.py`）、校准脚本
- `docs/TODO.md` — 蓝图机制分析结论 + 后续计划

## 版本历史

- **v0.5**：口径修正 + 游戏网格复验。区分「全球填充度（充能）」与「防御覆盖度（真实覆盖）」；求解纳入游戏物理网格判定点 + 双方案（极限 A / 加强 B 动态补冗余）；α 按星球 realRadius 计算；修复滑条写入污染（候选 0 根因）、UI 复选框/字体/窗口残留。
- **v0.4**：游戏内设置面板（Ctrl+Shift+F8）+ 边界安全状态机（求解中禁用、蓝图缓存、场景一致性）。
- **v0.3.x**：端到端打通。蓝图结构破解（7-area 纬度分层 + 坐标校准）、α=38.05 定标、禁点分桶优化（10万禁点 <1s）、补洞分工决策（补洞→F10 / 全新→F11）。
