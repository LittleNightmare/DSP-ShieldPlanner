# DSP ShieldPlanner（戴森球计划 · 行星护盾规划器）

[![Thunderstore](https://img.shields.io/badge/Thunderstore-DSPShieldPlanner-2b2b2b)](https://thunderstore.io/c/dyson-sphere-program/p/LittleNightmare/DSPShieldPlanner/)　[![GitHub](https://img.shields.io/badge/GitHub-源码%20·%20Release%20·%20反馈-181717?logo=github)](https://github.com/LittleNightmare/DSP-ShieldPlanner)

- **Thunderstore（r2modman / Gale 安装与自动更新）**：https://thunderstore.io/c/dyson-sphere-program/p/LittleNightmare/DSPShieldPlanner/
- **GitHub（源码 / Release 下载 / 问题反馈）**：https://github.com/LittleNightmare/DSP-ShieldPlanner

自动为你的星球规划**最省数量的行星护盾布局**：自动避开已有工厂建筑、矿脉与黑雾，自动计入你已经拍好的护盾，支持**一键批量放置（代拍）**或**生成全球蓝图粘贴**，并可一键读取游戏真实覆盖率进行核验。

---

## 快速上手

### 1. 前置依赖与安装
- 依赖：**BepInEx 5** + **CommonAPI**
- 推荐使用 **r2modman** 安装；手动安装将 `DSP.ShieldPlanner.dll` 与 `DSP.ShieldPlanner.Solver.dll` 放入 `BepInEx/plugins/DSP.ShieldPlanner/` 即可。

### 2. 三步用起来
1. 降落到任意非气态星球上，按 **`Ctrl + Shift + F8`** 打开设置面板（可在游戏「设置 → 按键」里自由改键）。
2. 选择目标模式（**满盾 100%** 或 **防降落 7 盾**）以及避让设置（矿脉、黑雾等）。
3. 点击 **「代拍」** 或 **「蓝图」**，后台计算不卡顿（通常几秒内完成）；护盾建成充能后，点 **「诊断」** 查看游戏真实覆盖率。

### 3. 「代拍」还是「蓝图」？

| 场景 | 推荐按钮 | 说明 |
|---|---|---|
| **已有护盾，想补洞**（最常用） | **代拍** | 按绝对坐标直接加入无人机预建造队列，精准对齐已有护盾，不重复拍；默认自动为水面/低地护盾铺地基。 |
| **空星全新铺设** | **蓝图** | 生成全球粘贴蓝图，可先预览，水面/低地可直接按游戏提示 **`Shift + F`** 自动补地基。 |
| **只想先看看要几个盾** | **计划** | 仅计算推荐数量与预测覆盖率，不在星球上放置任何建筑。 |

> **蓝图粘贴提示**：游戏的多区域全球蓝图锚点跟随光标，粘贴时请将光标放在**赤道（0° 纬线）附近**并**保持 0° 旋转（不要按 R）**，否则游戏会提示「蓝图子区域被分割」（所有社区全球蓝图都有此限制）。  
> **地基提示**：「蓝图」模式可按 `Shift + F` 原生补地基；「代拍」模式**默认开启自动铺地基**——直接调用游戏原生蓝图逻辑，只铺水面/低洼格，按游戏规则消耗**背包**地基与沙土（跟随当前地基笔刷样式，平地与已铺区域 0 消耗）。材料不足时弹一次确认框；正处蓝图粘贴模式时会自动跳过以免打断你的操作。

---

## 面板设置说明

### 覆盖模式
- **满盾模式（默认开启）**：目标 100% 全球护盾覆盖（标准 400m 星球约 20 盾）；取消勾选则切换为**防降落模式**（仅阻止黑雾中继站着陆，标准星球 7 盾）。
- **自动计算覆盖角 α（默认开启）**：自动按当前星球大小适配覆盖半径，一般保持开启即可；关闭后可手动微调覆盖角。

### 避让设置
- **建筑避让缓冲（默认 `0.5°`，可调 `0.0°~4.0°`）**：新护盾与已有工厂建筑（含预建造）之间的**额外**安全留白。避让判定本身基于游戏真实物理碰撞体（`ColliderData` 精确包围盒），因此 `0.0°` 也能保证贴边不重叠，缓冲只用于按喜好留出额外空地。
- **避开矿脉 + 矿脉避让缓冲（默认开启）**：防止护盾压在矿簇上影响后期采矿。
- **避开装饰植被（默认开启）**：只避开你**手动种植/移植**的造景植被（含基地花盆），天然野生植被不避让，护盾仍可正常铺设。
- **黑雾避让模式（4 档）**：
  - **无视**：不避开黑雾，适合准备先推平黑雾再建造的场景。
  - **仅地热坑**：只避开黑雾基地核心与未填埋的基地坑，为后期拍**地热发电站**留位，外围黑雾建筑不挡路。
  - **黑雾建筑（默认）**：精确避开所有黑雾地面建筑、长导轨与基地坑，防止重叠，同时允许贴近外围建盾。
  - **引怪范围**：按游戏当前难度与基地/炮塔等级，自动避开黑雾基地警戒圈与炮塔射程，安全铺盾不引怪；开启后可用下方 **「引怪安全余量（0~40m，默认 8m）」** 滑块按需调松或调紧。

### 代拍自动铺地基（默认开启）
- 代拍时，落在**水面 / 低洼地**的护盾会自动补平地形并铺上地基，落在**平地或已铺区域**的护盾**零消耗**。
- 判定与消耗完全交给游戏原生蓝图逻辑：只扣**背包**里的地基（物品 1131）与沙土，含增产剂折算；沙盒模式遵循游戏自身的「地基不限 / 无限沙土」开关，不再另行判断。
- 铺出的地基**跟随你当前地基工具的笔刷样式与颜色**（先在游戏里选好样式再按代拍即可）。
- 材料不足时游戏原生流程会拒绝铺设（一块不铺、一点不扣），此时弹一次确认框并显示当前背包地基与沙土数：
  - **继续代拍**：不铺地基，直接放置全部护盾预建造（水面点留待手动补）。
  - **取消 / `Esc`**：本次不放置任何护盾，零修改。
- 若你正处在**蓝图粘贴模式**，会自动跳过铺地基（护盾照常放置），以免打断你手上的蓝图操作；之前复制的蓝图不会受影响。

### 快捷键
- **开关面板**：默认 `Ctrl + Shift + F8`，已接入游戏内置 **「设置 → 按键」**（名称：`[ShieldPlanner] 打开/关闭护盾规划面板`）。
- **计划 / 代拍 / 蓝图 / 诊断** 热键默认不绑定（防止和其它 mod 冲突），如需单独绑键可在 `BepInEx/config/dsp.shieldplanner.cfg` 的 `[Hotkeys]` 段配置。

### 遇到问题如何反馈
在面板底部勾选 **「调试记录」** 后重新计算一次，再点击：
- **「复制摘要 ~2KB」**：直接生成紧凑排查文本到剪贴板，可 `Ctrl + V` 贴进 GitHub Issue；
- **「导出完整包 ~20KB」**：生成单个 `.zip` 复现包（含报告与脱敏禁点快照），不改动剪贴板，可直接拖进 Issue。

---

## 开发者说明

### 架构与核心算法
- **主线程 / 后台线程隔离**：`ShieldPlannerRunner.Snapshot`（主线程采集快照）→ `Task.Run(Compute)`（后台纯 C# 求解，支持 `CancellationToken` 协作取消）→ `Finalize`（主线程格点吸附与落地）。
- **零依赖求解器（`DSP.ShieldPlanner.Solver`）**：`netstandard2.0` 纯 BCL 实现（自实现 `SVec3` 与 3D 分桶 `SphereBucketIndex`）。流程：种子布局（20 盾 `{0, ±20.9°, ±58.9°}` / 7 盾五边形双锥）→ 种子修复 → 松弛 → 位打包贪心补漏 → 删除测试 → 独立网格复验；随后由 `ATFieldSim` 复现游戏 `fieldGenerateShader`（`smax` 融合 + 实时 `_K` + 切向 5 点采样）做精确补洞与冗余剪枝。
- **真实碰撞体避让**：`FactoryScanner.ScanBuildingColliders` 读 `entityPool` / `prebuildPool` 的 `ColliderData`（`planet.physics.colChunks`，600 块）生成变半径禁区；`PrebuildPlacer.IsClearForShield` 复现 `NearColliderLogic` 的 17 点切平面采样做 O(1) 分桶查询，Box/Capsule/Sphere 均按真实包围盒判定。
- **装饰植被避让**：`FactoryScanner.ScanPlantedVeges` 按 `VegeData` 口径（`id>0 && protoId>0 && protoId<9999 && !original`）识别玩家造景植被，植被碰撞体在 `colChunks` 中为 `EObjectType.Vegetable` 且 `isForBuild == false`。
- **黑雾与变半径禁区**：`FactoryScanner.ScanDarkFog` 读取 `enemySystem`（`bases` / `turrets`）、`ruinPool`（`kBaseRuinModelIndex = 406`）与 `planet.physics` 真实建造碰撞体（`ColliderData`，含长导轨旋转包围盒采样），输出 `BlockedZone` 给求解器，并在 `PrebuildPlacer.IsClearForShield` 落地前做精确 OBB/胶囊/球体碰撞检查。
- **官方口径与参数**：满盾覆盖角由 `α = 2·asin((R + 60.8) / (4R))` 按星球 `realRadius` 推导（R=200m 时 `38.05°`）；官方覆盖率读取 `PlanetATField.globeFillRatio`（球壳完整度）与 `globeDefenceCoveryRatio`（防降落覆盖）。
- **原生自动铺地基（`FoundationPaver.TryPaveNative`）**：借用玩家的 `actionBuild.blueprintPasteTool`，用原生 `ComputeReform` 把护盾底座 `landPoints` 转成地形格，设 `result = BuildingNeedReform` 后调用一次原生 `DetermineReforms()`——水面/洼地判定、沙土折算、沙盒免地基与无限沙土（feature key `1100001`）、增产剂、笔刷样式、高度图、网格/陆地占比刷新、植被清理、熔岩星地热、矿脉埋藏全部由游戏自己执行，并在 `finally` 中完整还原工具现场（`ClearReformData` + 恢复 `planet`/`factory`/`result`/`latitudeCount`/`hasPastedReform`/`tmpPackage`）。私有成员直接访问依赖 `AssemblySecurity.cs` 的 `[assembly: SecurityPermission(SkipVerification = true)]` + `[module: UnverifiableCode]` 与 publicized `GameLibs`（DSP 社区标准写法）。

### 构建、测试与部署

```bash
# 编译 mod（游戏/框架程序集由 NuGet 自动还原，见根目录 nuget.config）
dotnet build src/DSP.ShieldPlanner/DSP.ShieldPlanner.csproj -c Release

# 运行求解器回归测试（19 场景：覆盖/补洞/10万禁点性能/映射自洽/Shader仿真/协作取消/黑雾与碰撞体变半径禁区）
dotnet run --project tests/SolverTest -c Release

# 编译并部署到 r2modman Default profile（需先关闭游戏）
bash scripts/build-deploy.sh

# 组装 Thunderstore 上传包 dist/DSPShieldPlanner-<版本>.zip（版本单一来源于 manifest.json）
bash scripts/build-thunderstore.sh
```

> 编译依赖（`DysonSphereProgram.GameLibs`、`BepInEx.Core`、`UnityEngine.Modules`、`DysonSphereProgram.Modding.CommonAPI`）全部通过根目录 `nuget.config` 的 NuGet 源自动还原，**首次克隆无需再手动拷贝 `assemblies/` 与 `lib/`**，本地与 GitHub Actions 行为一致。（注：社区 `GameLibs` 是精简 + 已公开化的程序集，仅用于编译；反编译取证仍需读本机游戏目录里的原版 DLL。）

### 目录结构

- `src/DSP.ShieldPlanner.Solver/` — 纯算法库（`netstandard2.0` 零依赖）：球面覆盖求解、3D 分桶、`ATFieldSim`
- `src/DSP.ShieldPlanner/` — mod 本体：快照扫描、真实碰撞体与黑雾避让、代拍与七区蓝图生成、原生 UI、三档诊断导出
- `tests/SolverTest/` — 19 场景控制台回归测试
- `docs/TODO.md` — 蓝图机制反编译结论、边界安全定案与后续计划
- `docs/game-api-notes.md` — 反编译确认的游戏 API 笔记
- `tools/prototype/` — Python 研究原型、蓝图解析与校准脚本

### 版本历史

- **v0.9.0**：「代拍」新增**自动铺地基**（默认开启）：委托游戏原生 `DetermineReforms()` 只铺水面/低洼格，按游戏原生规则消耗背包地基与沙土，跟随当前地基笔刷样式，平地零消耗；材料不足时弹一次确认框；新增本地游戏兼容性反编译巡检脚本 `scripts/check-game-compat.ps1`。
- **v0.8.0**：玩家建筑与预建造统一接入 `planet.physics` 真实物理碰撞体（`colChunks` 600 块 O(1) 查询），「建筑避让缓冲」升级为纯额外留白（下限 `0.0°`）；新增 `0.10.35` 手动种植装饰植被避让开关；求解器变半径禁区改为空间分桶提前退出。
- **v0.7.0**：新增 4 档黑雾避让模式（无视 / 仅地热坑 / 黑雾建筑 / 引怪范围 + 余量滑块）与基于游戏 `planet.physics` 真实 `ColliderData` 的精确碰撞检测（修复导轨与黑雾建筑叠拍）；接入 CommonAPI 按键绑定、游戏生命周期取消保护与三档排障导出。
- **v0.6**：重构游戏内面板排版与生命周期驱动；清理无效死选项；修复 Y-up/Z-up 坐标系对齐与 `ATFieldSim` 精确 Shader 补洞剪枝；补齐放置前重叠检测与水面地基提示。
- **v0.5**：区分「球壳完整度」与「防降落覆盖」口径；纳入 2617 游戏物理网格顶点；覆盖角 α 按星球半径动态计算。
- **v0.4**：新增游戏内设置面板（`Ctrl+Shift+F8`）与求解状态机。
- **v0.3.x**：打通 7-area 全球蓝图生成与坐标校准、禁点分桶优化（10 万禁点 <1s）与「补洞代拍 / 新星蓝图」分工。

代码以 MIT 许可开源（见 `LICENSE`）。
