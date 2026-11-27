# DSP 游戏 API 笔记（DSP ShieldPlanner 开发依据）

> 来源：`docs/decompiled/`（ilspycmd 反编译 0.10.34+ 真实程序集）+ `reference/`（两个 mod 源码）。
> 带 `[参考]` 标注的来自 reference 源码（可能旧版本），带 `[反编译]` 的来自本地游戏 0.10.34+ 确认。

## 1. 护盾系统 [反编译]

### 1.1 PlanetATField（`factory.planetATField`）

核心状态：
- `generatorMatrix: Vector4[80]` — **覆盖形状的唯一输入**：每项 = 护盾塔位置(x,y,z 球面 3D 坐标) + 场强(w)。GPU shader 逐顶点计算覆盖。
- `generatorCount: int` — 实际生效的生成点数（≤80）
- `globeFillRatio: double` — **官方覆盖%** = `physicsArgs[0] / (physicsMeshVertsOriginal.Length × 1000)`
- `globeDefenceCoveryRatio: double` — 防御覆盖% = `physicsArgs[1] / (verts × 1000)`
- `energy/energyMax/energyMaxTarget: long` — 能量池；`energyMaxTarget = 1.2TJ × 覆盖率`
- `isSpherical: bool` — 是否全球覆盖（覆盖率=100% 时 true）
- `displayMaterial: Material` — 护盾显示材质，**`_K` 参数 = 场衰减系数（覆盖半径相关）**
- 常量 `kFieldAltitude = 60.8f`（护盾高度）

关键引用（PlanetATField.decompiled.cs）：
- L70 `public Material displayMaterial;`
- L125 `globeFillRatio => physicsArgs[0] / (verts.Length * 1000.0)`
- L127 `globeDefenceCoveryRatio => physicsArgs[1] / (verts.Length * 1000.0)`
- L579-582 shader 参数：`_PlanetRadius`、`_FieldAltitude 60.8`、`_K ← displayMaterial.GetFloat("_K")`
- L608-609 `energyMaxTarget = 1200000000000 × 覆盖率`

### 1.2 FieldGeneratorComponent（每塔数据）

```
struct FieldGeneratorComponent : IPoolElement
  int id; int entityId; int pcId;
  Vector4 holder;      // xyz=塔位置(3D 球面坐标)，w=当前场强（InternalUpdate 更新）
  long energy; long energyCapacity; long energyRequire0; long energyRequire1;
```
- 池：`defense.fieldGenerators`（DataPool，buffer/cursor 遍历，`buffer[i].id == i` 有效）
- `holder.w` 场强更新：InternalUpdate（FieldGeneratorComponent.decompiled.cs L140）

### 1.3 覆盖半径（关键未知项）

- 半径**不在 C# 常量里**，藏在 `fieldGenerateShader`（ComputeShader）公式 + 材质 `_K`
- 实用方案：**运行时读 `displayMaterial.GetFloat("_K")`**（ShieldInfo.GetK 已实现）；
  更精确可用 `EstimateAlpha`（单塔实测 globeFillRatio 反推 α：(1-cosα)/2 = 单塔占比）
- 2026-10-26 反编译复核：`kFieldAltitude=60.8` 全代码一致（shader 参数、满盾碰撞半径
  `realRadius+60.8`、物理 bounds、显示缩放四处同源）；"泡半径=(R+60.8)/2"一步仍只在
  shader 内——R=200 验算 2·asin(260.8/800)=38.05° 与标定一致。
- 待确认：shader 源码（AssetStudio 提取 .compute）才能拿到 α↔_K 精确公式 → V2。
  另一线索：Thunderstore 旧 mod PlanetwidePlanetaryShieldGenerator 补丁
  `PlanetATField.UpdateGeneratorMatrix`，其源码或含范围实现细节。

## 2. 工厂建筑读取 [参考 + 反编译]

### 2.1 PlanetFactory 入口
- `GameMain.localPlanet.factory`（当前星球工厂）[反编译 GameMain.cs L316]
- 建筑实体池：`factory.entityPool`（EntityData[]）、`factory.prebuildPool`（PrebuildData[]）
- CopyPlanetFactory 模式：按 protoId/类型分组读取（Belt/Assembler/Station 等子类），核心数据：
  - `EntityData.pos`（Vector3 3D 位置）、`protoId`、`modelIndex`
  - `PrebuildData.pos`、`protoId`（未建完的建筑）
- 读取示例（CopyPlanetFactory.cs 各类）：遍历 `factory.entityPool`，`entity.id != 0 && entity.protoId 匹配` 即有效实体
  - 2026-10-26 反编译复核：官方遍历为 `id == i`（PlanetFactory L7924-7935），回收时 SetNull
    同步清零 id/protoId/pos——mod 的 `protoId<=0` 判据与官方等价

### 2.2 矿脉（禁点数据源）[反编译]
```
struct VeinData
  int amount; int productId; Vector3 pos;   // pos = 矿脉地表位置
```
- 池：`factory.veinPool`（VeinData[]，遍历 `vein.id != 0`）
- 矿脉禁点 = 每个 vein.pos（3D 坐标可直接转经纬度），可选膨胀缓冲

## 3. 批量放置（预建造）[参考]

调用链（FactoryTask.AddPrebuildData，FactoryTask.cs L513-594）：
```
1. Common.FindItem(protoId, planetFactory, player)   // 找材料来源（背包/箱子）
2. d.SetNewRot(...)                                  // 应用旋转（如有）
3. pId = player.factory.AddPrebuildDataWithComponents(PrebuildData)  // ★核心：加入预建造队列（无人机建造）
4. Common.TakeItem(protoId, planetFactory, player, id)  // 扣材料
```
- 重叠检测：CopyPlanetFactory 自维护 posSet（GetPosLong(pd.pos) 哈希），游戏侧无内置全量检测
- 撤销：addBuildData 记录每个 PrebuildData，可循环删除
- 放置后立即生效：预建造会自动进入无人机建造队列，从箱子取料

## 4. PlanetGrid 格点吸附 [反编译]

- `planet.grid.SnapTo(Vector3 pos)` — 3D 坐标吸附到最近格点
- `planet.grid.SnapTo(float longitude_rad, float latitude_rad)` — ★经纬度直接吸附（弧度）
- `planet.grid.SnapTo(Vector3 pos, int gridSize)` — 指定网格尺寸吸附
- EGridType：星球网格类型；kAltGrid = 1.3333（高地网格系数）
- 坐标约定（2026-10-26 反编译复核）：`SnapTo(Vector3)` 原式 `Asin(pos.y)`、
  `Atan2(pos.x, -pos.z)`（PlanetGrid.decompiled.cs L82-99，输出单位向量）；
  `BlueprintUtils.GetLongitudeLatitudeRad` 同口径带极点特判（L87-102）——游戏侧 Y 轴朝上。
  求解器内部为 Z 轴极轴（`SphereMath.LatLon`/`ToLatLon`/`SvDirExt`），两套约定并存，
  各自场景（GridSnapper/诊断读塔位 vs BlueprintBuilder 分带/DebugHoles 定位）按约定读取。

## 5. UI 模式 [参考]

CopyPlanetFactory 的做法：
- 自制 AssetBundle（copyplanetallui），`AssetBundle.LoadFromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream(...))`
- 挂载：`ui.LoadUI(UIRoot.instance.overlayCanvas.transform)`（游戏内 UI 画布）
- 交互：`ui.buttonCopy.SetOnclik(...)` 等 UGUI 事件绑定
- 更轻量替代：`OnGUI()`/IMGUI（unieagle 未用 UI；多数 QoL mod 用 IMGUI）

## 6. 需要后续确认的（dnSpyEx / 反编译）

- [x] `factory.veinPool` 遍历条件——官方模式 `veinPool[n].id != n → continue`（PlanetFactory L6870-6875，2026-10-26 反编译复核）
- [ ] shader 公式（_K → 覆盖半径）→ AssetStudio 提取 .compute
- [ ] `AddPrebuildDataWithComponents` 的参数校验细节（会拒绝哪些非法位置）
- [ ] UI 上显示"护盾覆盖范围"的渲染方式（可借用 displayMaterial/生成点注入做预览）
