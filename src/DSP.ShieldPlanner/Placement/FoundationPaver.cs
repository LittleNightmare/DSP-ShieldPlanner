using System;
using System.Collections.Generic;
using DSP.ShieldPlanner.GameData;
using UnityEngine;

namespace DSP.ShieldPlanner.Placement;

/// <summary>单个护盾点位的地基铺设方案（复现游戏蓝图 <c>BuildingNeedReform</c> 判定口径）。</summary>
public sealed class SiteFoundationPlan
{
    /// <summary>护盾底座格点表面坐标（长度 = realRadius）。</summary>
    public Vector3 GridPos;
    /// <summary>需要铺设/改造的地形格 id（<c>(gridX &lt;&lt; 16) | gridY</c>）。</summary>
    public List<int> GridIds = new();
    /// <summary>填平累计的沙土点数（正值消耗，游戏按 /3 折算沙土）。</summary>
    public int CostSandPoint;
    /// <summary>削平累计的沙土点数（负值，可返还沙土）。</summary>
    public int RemSandPoint;
    /// <summary>该点位涉及的地形顶点 → 目标平整等级。</summary>
    public Dictionary<int, int> ModLevels = new();
    /// <summary>需要铺设的地基块数。</summary>
    public int FoundationCount => GridIds.Count;
}

/// <summary>一次代拍的全部点位地基预估。</summary>
public sealed class FoundationEstimate
{
    public int TotalSitesNeedingFoundation;
    public int TotalFoundationsNeeded;
    /// <summary>净沙土需求（&lt;= 0 表示不需要沙土）。</summary>
    public long TotalSandNeeded;
    public int AvailableFoundations;
    public long AvailableSand;
    public bool IsSandboxFree;
    public List<SiteFoundationPlan> SitePlans = new();

    /// <summary>地基与沙土是否足够（沙盒模式视为无限）。</summary>
    public bool IsEnough => IsSandboxFree ||
        (AvailableFoundations >= TotalFoundationsNeeded && AvailableSand >= TotalSandNeeded);
}

/// <summary>地基铺设执行结果。</summary>
public struct FoundationApplyResult
{
    public int PavedSites;
    public int UnpavedWaterSites;
    public int FoundationsUsed;
    public long NetSandDelta;
    public bool InsufficientFoundation;
    public bool InsufficientSand;
}

/// <summary>
/// 代拍自动铺地基：完全复现游戏 <c>BuildTool_BlueprintPaste</c> 的 <c>BuildingNeedReform</c> 逻辑
/// （<c>ComputeReform</c> / <c>AddReformGridId</c> / <c>TryComputeFlattenTerrainReform</c> /
/// <c>CalculateReformData</c> 的地形写入部分，见 docs/decompiled/BuildTool_BlueprintPaste.decompiled.cs）。
/// 严格遵守游戏规则：只铺水面/低洼格，真实扣除手部/背包地基（物品 1131）与沙土，跟随当前地基笔刷样式。
/// </summary>
public static class FoundationPaver
{
    /// <summary>地基物品 ID（反编译 <c>BuildTool_BlueprintPaste.kFoundationItemId</c>）。</summary>
    public const int FoundationItemId = 1131;

    /// <summary>地形顶点低于地平面的判定阈值（游戏 0.45m 口径：heightData 差值 &gt; 45 即 0.45m）。</summary>
    private const int DepressionHeightThreshold = 45;

    private static readonly Dictionary<int, int> _scratchLevels = new();
    private static Vector3[]? _reformPositions;
    private static bool _warnedNoLandPoints;

    /// <summary>
    /// 预估：给定最终落点，算出需要铺地基的点位、地基块数、沙土需求与玩家现有库存。
    /// 陆地平面与已铺区域返回 0 需求（不消耗任何材料）。
    /// </summary>
    public static FoundationEstimate Estimate(PlanetData planet, PlanetFactory factory, Player player,
        IReadOnlyList<Vector3> shieldPositions)
    {
        var est = new FoundationEstimate();
        if (planet?.data == null || factory == null || player == null || shieldPositions == null ||
            shieldPositions.Count == 0)
            return est;

        var platformSystem = factory.platformSystem;
        if (platformSystem == null) return est;

        try
        {
            platformSystem.EnsureReformData();
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[ShieldPlanner] 地基预估：初始化地形改造数据失败（{e.Message}）");
            return est;
        }

        int segment = ResolveSegment(planet, platformSystem);
        int latitudeCount = ResolveLatitudeCount(platformSystem, segment);
        if (segment <= 0 || latitudeCount <= 0)
        {
            Plugin.Log.LogWarning($"[ShieldPlanner] 地基预估：星球网格参数异常（segment={segment}, latitude={latitudeCount}），已跳过");
            return est;
        }

        est.IsSandboxFree = GameMain.sandboxToolsEnabled;
        est.AvailableSand = player.sandCount;
        PeekFoundationSupply(player, int.MaxValue, out int availTotal, out _, out _);
        est.AvailableFoundations = availTotal;

        var usedGridIds = new HashSet<int>();
        var committedLevels = new Dictionary<int, int>();
        var towerGridIds = new List<int>();

        for (int i = 0; i < shieldPositions.Count; i++)
        {
            var pos = shieldPositions[i];
            if (pos.sqrMagnitude < 0.01f) continue;

            towerGridIds.Clear();
            var rot = Quaternion.FromToRotation(Vector3.up, pos.normalized);
            CollectShieldReformGridIds(planet, segment, latitudeCount, pos, rot, towerGridIds);

            var plan = new SiteFoundationPlan { GridPos = pos };
            int costSandPoint = 0;
            int remSandPoint = 0;

            for (int g = 0; g < towerGridIds.Count; g++)
            {
                int gridId = towerGridIds[g];
                int gx = gridId >> 16;
                int gy = gridId & 0xFFFF;
                int reformIndex = platformSystem.GetReformIndex(gx, gy);
                if (reformIndex < 0 || reformIndex >= platformSystem.maxReformCount) continue;
                if (platformSystem.IsReformBanned(reformIndex)) continue;
                if (platformSystem.IsTerrainReformed(platformSystem.GetReformType(reformIndex))) continue;
                if (usedGridIds.Contains(gridId)) continue;

                _scratchLevels.Clear();
                TryComputeFlattenTerrainReform(planet, segment, latitudeCount, gridId,
                    committedLevels, _scratchLevels, ref costSandPoint, ref remSandPoint, out bool hasDepression);

                if (!hasDepression) continue;   // 平面 / 已平整 → 不消耗

                usedGridIds.Add(gridId);
                plan.GridIds.Add(gridId);
                foreach (var kv in _scratchLevels)
                {
                    plan.ModLevels[kv.Key] = kv.Value;
                    committedLevels[kv.Key] = committedLevels.TryGetValue(kv.Key, out int prev)
                        ? Math.Max(prev, kv.Value) : kv.Value;
                }
            }

            if (plan.GridIds.Count == 0) continue;

            plan.CostSandPoint = costSandPoint;
            plan.RemSandPoint = remSandPoint;
            est.SitePlans.Add(plan);
            est.TotalFoundationsNeeded += plan.FoundationCount;
        }

        est.TotalSitesNeedingFoundation = est.SitePlans.Count;
        if (est.IsSandboxFree)
        {
            est.TotalSandNeeded = 0;
            return est;
        }

        // 沙土需求：按背包/手部地基实际平均增产等级折算（与游戏 CalculateReformData 同口径）
        long totalSand = 0;
        for (int i = 0; i < est.SitePlans.Count; i++)
        {
            var plan = est.SitePlans[i];
            PeekFoundationSupply(player, plan.FoundationCount, out _, out _, out int peekInc);
            long need = ComputeSandCostWithInc(plan.CostSandPoint, plan.RemSandPoint, plan.FoundationCount, peekInc);
            if (need > 0) totalSand += need;
        }
        est.TotalSandNeeded = totalSand;
        return est;
    }

    /// <summary>
    /// 执行铺设：逐塔原子扣除（够铺几座铺几座），全部处理完后统一刷新一次地形与高度图。
    /// </summary>
    public static FoundationApplyResult Apply(PlanetData planet, PlanetFactory factory, Player player,
        FoundationEstimate estimate, bool avoidPlantedVege)
    {
        var result = new FoundationApplyResult();
        if (planet?.data == null || factory == null || player == null || estimate == null ||
            estimate.SitePlans.Count == 0)
            return result;

        var platformSystem = factory.platformSystem;
        if (platformSystem == null) return result;

        try
        {
            platformSystem.EnsureReformData();
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[ShieldPlanner] 铺地基：初始化地形改造数据失败（{e.Message}）");
            return result;
        }

        // 跟随玩家当前地基工具样式（与游戏蓝图自动补地基一致）
        int brushType = 0;
        int brushColor = 0;
        try
        {
            var reformTool = player.controller?.actionBuild?.reformTool;
            if (reformTool != null)
            {
                brushType = reformTool.brushType;
                brushColor = reformTool.brushColor;
            }
        }
        catch { /* 未解锁地基工具时保持默认 */ }

        bool sandbox = GameMain.sandboxToolsEnabled;
        var appliedLevels = new Dictionary<int, int>();
        long sandDelta = 0;

        for (int i = 0; i < estimate.SitePlans.Count; i++)
        {
            var plan = estimate.SitePlans[i];
            if (plan.FoundationCount <= 0) continue;

            int peekCount = 0;
            int peekInc = 0;
            if (!sandbox)
            {
                PeekFoundationSupply(player, plan.FoundationCount, out _, out peekCount, out peekInc);
                if (peekCount < plan.FoundationCount)
                {
                    result.InsufficientFoundation = true;
                    result.UnpavedWaterSites++;
                    continue;
                }
            }

            long needSand = sandbox ? 0
                : ComputeSandCostWithInc(plan.CostSandPoint, plan.RemSandPoint, plan.FoundationCount, peekInc);
            if (needSand > 0 && player.sandCount < needSand)
            {
                result.InsufficientSand = true;
                result.UnpavedWaterSites++;
                continue;
            }

            // —— 真实扣料：先手部，再背包 ——
            int used = 0;
            int usedInc = 0;
            if (!sandbox)
            {
                int takeHand = 0;
                if (player.inhandItemId == FoundationItemId && player.inhandItemCount > 0)
                {
                    takeHand = Math.Min(player.inhandItemCount, plan.FoundationCount);
                    usedInc += player.UseHandItems(takeHand, out int handInc) > 0 ? handInc : 0;
                    used += takeHand;
                }
                int remain = plan.FoundationCount - used;
                if (remain > 0)
                {
                    int itemId = FoundationItemId;
                    int takePkg = remain;
                    player.package.TakeTailItems(ref itemId, ref takePkg, out int pkgInc);
                    used += takePkg;
                    usedInc += pkgInc;
                }
                if (used < plan.FoundationCount)
                {
                    // 理论上不会发生（上面已 peek 校验），保守回退：跳过该塔
                    result.InsufficientFoundation = true;
                    result.UnpavedWaterSites++;
                    continue;
                }
                long actualNeedSand = ComputeSandCostWithInc(plan.CostSandPoint, plan.RemSandPoint,
                    plan.FoundationCount, usedInc);
                if (actualNeedSand != 0)
                {
                    long newSand = Math.Max(0L, player.sandCount - actualNeedSand);
                    sandDelta += newSand - player.sandCount;
                    player.SetSandCount(newSand, ESandSource.Reform);
                }
                result.FoundationsUsed += used;
            }

            // —— 写入地形改造类型/颜色 ——
            for (int g = 0; g < plan.GridIds.Count; g++)
            {
                int gridId = plan.GridIds[g];
                int reformIndex = platformSystem.GetReformIndex(gridId >> 16, gridId & 0xFFFF);
                if (reformIndex < 0 || reformIndex >= platformSystem.maxReformCount) continue;
                platformSystem.SetReformType(reformIndex, brushType);
                platformSystem.SetReformColor(reformIndex, brushColor);
            }
            foreach (var kv in plan.ModLevels)
            {
                appliedLevels[kv.Key] = appliedLevels.TryGetValue(kv.Key, out int prev)
                    ? Math.Max(prev, kv.Value) : kv.Value;
            }
            result.PavedSites++;
        }

        result.NetSandDelta = sandDelta;

        if (appliedLevels.Count > 0)
            ApplyHeightLevels(planet, factory, appliedLevels, avoidPlantedVege);

        if (result.PavedSites > 0)
        {
            try { VFAudio.Create("wipeout-dfbase", null, Vector3.zero, play: true, 0, -1, -1L); }
            catch { /* 音频失败不影响功能 */ }
        }

        return result;
    }

    /// <summary>统一写高度图 + 刷新网格/陆地占比 + 清理野生植被 + 刷新地热强度（一次批量完成）。</summary>
    private static void ApplyHeightLevels(PlanetData planet, PlanetFactory factory,
        Dictionary<int, int> levels, bool avoidPlantedVege)
    {
        var data = planet.data;
        if (data == null) return;

        bool levelized = planet.levelized;
        int planeIndex = (int)(planet.realRadius * 100f + 20f) - 60;

        foreach (var kv in levels)
        {
            if (kv.Value <= 0) continue;
            if (levelized)
            {
                if (data.heightData[kv.Key] < planeIndex) continue;
                if (data.GetModLevel(kv.Key) < 3)
                    data.SetModPlane(kv.Key, 0);
            }
            planet.AddHeightMapModLevel(kv.Key, kv.Value - data.GetModLevel(kv.Key));
        }

        bool dirty;
        try { dirty = planet.UpdateDirtyMeshes(); }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[ShieldPlanner] 铺地基：刷新地形网格失败（{e.Message}）");
            dirty = false;
        }
        if (dirty)
        {
            try
            {
                if (GameMain.isRunning) factory.RenderLocalPlanetHeightmap();
                PlanetAlgorithm.CalcLandPercent(planet);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[ShieldPlanner] 铺地基：刷新高度图/陆地占比失败（{e.Message}）");
            }
        }

        // 清理被填平区域内的植被（尊重「避开装饰植被」：不删手动种植的造景）
        try
        {
            var vegePool = factory.vegePool;
            int cursor = factory.vegeCursor;
            if (vegePool != null)
            {
                for (int i = 1; i < cursor; i++)
                {
                    if (vegePool[i].id != i || vegePool[i].protoId >= 9999) continue;
                    if (avoidPlantedVege && FactoryScanner.IsPlantedDecorativeVege(in vegePool[i])) continue;
                    int key = data.QueryIndex(vegePool[i].pos);
                    if (levels.TryGetValue(key, out int lv) && lv >= 3)
                        factory.RemoveVegeWithComponents(i);
                }
            }
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[ShieldPlanner] 铺地基：清理植被失败（{e.Message}）");
        }

        // 熔岩星：地形改变会影响地热发电强度
        if (planet.waterItemId == -1)
        {
            try
            {
                var powerSystem = factory.powerSystem;
                var genPool = powerSystem?.genPool;
                var entityPool = factory.entityPool;
                int genCursor = powerSystem?.genCursor ?? 0;
                if (genPool != null && entityPool != null)
                {
                    for (int i = 1; i < genCursor; i++)
                    {
                        ref var gen = ref genPool[i];
                        if (gen.id != i || !gen.geothermal || gen.entityId <= 0) continue;
                        ref var ent = ref entityPool[gen.entityId];
                        gen.gthStrength = powerSystem!.CalculateGeothermalStrength(ent.pos, ent.rot, gen.baseRuinId);
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[ShieldPlanner] 铺地基：刷新地热强度失败（{e.Message}）");
            }
        }
    }

    /// <summary>
    /// 只读统计：模拟从手部/背包尾部取 <paramref name="takeCount"/> 块地基时，能取到多少块与对应增产总量。
    /// 不修改任何库存。
    /// </summary>
    public static void PeekFoundationSupply(Player player, int takeCount, out int availableTotal,
        out int peekCount, out int peekInc)
    {
        availableTotal = 0;
        peekCount = 0;
        peekInc = 0;
        if (player == null) return;

        int handCount = player.inhandItemId == FoundationItemId ? player.inhandItemCount : 0;
        int handInc = handCount > 0 ? player.inhandItemInc : 0;
        int pkgCount = 0;
        int pkgInc = 0;
        try
        {
            var package = player.package;
            if (package?.grids != null)
                pkgCount = package.GetItemCount(FoundationItemId, out pkgInc);
        }
        catch { /* 背包未初始化 */ }

        availableTotal = handCount + pkgCount;

        int remaining = takeCount;
        int takeHand = Math.Min(handCount, remaining);
        if (takeHand > 0)
        {
            peekCount += takeHand;
            peekInc += handCount > 0 ? (int)((long)handInc * takeHand / handCount) : 0;
            remaining -= takeHand;
        }
        if (remaining > 0 && pkgCount > 0)
        {
            int takePkg = Math.Min(pkgCount, remaining);
            peekCount += takePkg;
            peekInc += pkgCount > 0 ? (int)((long)pkgInc * takePkg / pkgCount) : 0;
        }
    }

    /// <summary>按游戏 <c>CalculateReformData</c> 口径折算净沙土消耗（&gt;0 消耗，&lt;0 返还）。</summary>
    public static long ComputeSandCostWithInc(int costSandPoint, int remSandPoint, int foundationCount, int totalInc)
    {
        if (costSandPoint == 0 && remSandPoint == 0) return 0;
        double incFactor = 1.0;
        if (foundationCount > 0 && totalInc > 0)
        {
            int level = totalInc / foundationCount;
            float frac = (float)(totalInc - level * foundationCount) / foundationCount;
            if (level > 10) level = 10;
            int next = level + 1;
            if (next > 10) next = 10;
            var table = Cargo.incTableMilli;
            if (table != null && next < table.Length && level < table.Length)
                incFactor = 1.0 + (1f - frac) * table[level] + (double)frac * table[next];
        }
        return (long)(((double)costSandPoint / incFactor - (double)remSandPoint * incFactor) / 3.0);
    }

    /// <summary>复现 <c>ComputeReform</c>：把护盾底座 landPoints 包围盒采样成地形格 id。</summary>
    private static void CollectShieldReformGridIds(PlanetData planet, int segment, int latitudeCount,
        Vector3 gridPos, Quaternion rot, List<int> outGridIds)
    {
        var desc = LDB.items.Select(ShieldPlannerRunner.ShieldProtoId)?.prefabDesc;
        var landPoints = desc?.landPoints;

        if (landPoints == null || landPoints.Length == 0)
        {
            if (!_warnedNoLandPoints)
            {
                _warnedNoLandPoints = true;
                Plugin.Log.LogInfo("[ShieldPlanner] 护盾原型无 landPoints，地基采样回退为底座中心 2m 五点");
            }
            const float r = 2f;
            AddReformGridId(segment, latitudeCount, gridPos.normalized, outGridIds);
            AddReformGridId(segment, latitudeCount, (gridPos + rot * new Vector3(r, 0f, 0f)).normalized, outGridIds);
            AddReformGridId(segment, latitudeCount, (gridPos + rot * new Vector3(-r, 0f, 0f)).normalized, outGridIds);
            AddReformGridId(segment, latitudeCount, (gridPos + rot * new Vector3(0f, 0f, r)).normalized, outGridIds);
            AddReformGridId(segment, latitudeCount, (gridPos + rot * new Vector3(0f, 0f, -r)).normalized, outGridIds);
            return;
        }

        float minX = float.MaxValue, minZ = float.MaxValue;
        float maxX = float.MinValue, maxZ = float.MinValue;
        for (int i = 0; i < landPoints.Length; i++)
        {
            float x = landPoints[i].x;
            float z = landPoints[i].z;
            if (x < minX) minX = x;
            if (z < minZ) minZ = z;
            if (x > maxX) maxX = x;
            if (z > maxZ) maxZ = z;
        }
        float stepX = (maxX - minX) / (float)(int)((maxX - minX) / 4f + 1f);
        if (stepX < 0.1f) stepX = 0.1f;
        float stepZ = (maxZ - minZ) / (float)(int)((maxZ - minZ) / 4f + 1f);
        if (stepZ < 0.1f) stepZ = 0.1f;

        for (float x = minX; x < maxX + 0.0001f; x += stepX)
        {
            for (float z = minZ; z < maxZ + 0.0001f; z += stepZ)
                AddReformGridId(segment, latitudeCount, (gridPos + rot * new Vector3(x, 0f, z)).normalized, outGridIds);
        }
    }

    /// <summary>复现 <c>AddReformGridId</c>：方向 → 地形格 id（含奇偶棋盘格补偿）。</summary>
    private static void AddReformGridId(int segment, int latitudeCount, Vector3 posNormal, List<int> outGridIds)
    {
        if (posNormal.sqrMagnitude < 0.5f) return;
        float lat = Mathf.Asin(Mathf.Clamp(posNormal.y, -0.99999f, 0.99999f));
        float lon = Mathf.Atan2(posNormal.x, 0f - posNormal.z);
        float latScaled = lat / (Mathf.PI * 2f) * segment * 5f;
        int halfLat = latitudeCount / 2;
        int lonSegments = PlanetGrid.DetermineLongitudeSegmentCount((int)Mathf.Abs(latScaled / 5f), segment);
        if (lonSegments <= 0) return;
        float lonScaled = lon / (Mathf.PI * 2f) * lonSegments * 5f;
        int halfLon = lonSegments * 5 / 2;
        int y = (int)(latScaled >= 0f ? latScaled : halfLat - latScaled);
        if (lonScaled > halfLon)
            lonScaled = lonScaled - lonSegments * 5 - 1f;
        else if (lonScaled < -halfLon)
            lonScaled = lonSegments * 5 + lonScaled + 1f;
        int x = (int)(lonScaled >= 0f ? lonScaled : halfLon - lonScaled);

        if ((x + y + (((halfLon - 1 - x) * (halfLat - 1 - y) < 0) ? 1 : 0)) % 2 == 0)
        {
            float frac = lonScaled - (lonScaled > 0f ? (int)lonScaled : Mathf.Ceil(lonScaled) - 1f);
            if (frac < 0.8f)
            {
                int nx = x < halfLon
                    ? (x == 0 ? halfLon : x - 1)
                    : (x == 2 * halfLon - 1 ? halfLon - 1 : x + 1);
                AddUnique(outGridIds, (nx << 16) | y);
            }
            if (frac > 0.2f)
            {
                int nx = x >= halfLon
                    ? (x != halfLon ? x - 1 : 0)
                    : (x == halfLon - 1 ? 2 * halfLon - 1 : x + 1);
                AddUnique(outGridIds, (nx << 16) | y);
            }
        }
        else
        {
            AddUnique(outGridIds, (x << 16) | y);
        }
    }

    private static void AddUnique(List<int> list, int gridId)
    {
        if (!list.Contains(gridId)) list.Add(gridId);
    }

    /// <summary>复现 <c>GetLatAndLngRadByGridId</c>。</summary>
    private static void GetLatAndLngRadByGridId(int gridId, int segment, int latitudeCount,
        out float lngRad, out float latRad)
    {
        float latIndex = gridId & 0xFFFF;
        int halfLat = latitudeCount / 2;
        latIndex = latIndex >= halfLat ? halfLat - latIndex - 0.5f : latIndex + 0.5f;
        latRad = latIndex * (Mathf.PI * 2f) / segment / 5f;
        int lonSegments = PlanetGrid.DetermineLongitudeSegmentCount(Mathf.Abs((int)latIndex / 5), segment);
        int lonIndex = gridId >> 16;
        float lonIndexF = lonIndex >= lonSegments * 5 / 2
            ? lonSegments * 5 / 2 - lonIndex - 0.5f
            : lonIndex + 0.5f;
        lngRad = lonIndexF * (Mathf.PI * 2f) / lonSegments / 5f;
    }

    /// <summary>
    /// 复现 <c>TryComputeFlattenTerrainReform</c>：算出该地形格的平整等级变化、沙土消耗，并判定是否真的存在洼地。
    /// </summary>
    private static void TryComputeFlattenTerrainReform(PlanetData planet, int segment, int latitudeCount,
        int gridId, Dictionary<int, int> committedLevels, Dictionary<int, int> outModLevels,
        ref int costSandPoint, ref int remSandPoint, out bool hasDepression, float radiusCoef = 1f)
    {
        hasDepression = false;
        var data = planet.data;
        if (data == null) return;

        float realRadius = planet.realRadius;
        if (realRadius <= 1f) return;

        GetLatAndLngRadByGridId(gridId, segment, latitudeCount, out float lngRad, out float latRad);

        float y = Mathf.Sin(latRad) * realRadius;
        int planeHeight = Mathf.RoundToInt((realRadius + 0.2f) * 100f);
        float cosLat = Mathf.Cos(latRad);
        float px = cosLat * Mathf.Sin(lngRad) * realRadius;
        float pz = -cosLat * Mathf.Cos(lngRad) * realRadius;

        _reformPositions ??= new Vector3[4];
        var positions = _reformPositions;
        positions[0] = new Vector3(px, y, pz);
        int posCursor = 1;

        var vertices = data.vertices;
        var heightData = data.heightData;
        if (vertices == null || heightData == null) return;

        int centerIndex = data.QueryIndex(positions[0]);
        if ((uint)centerIndex >= (uint)heightData.Length) return;

        float dip = ((float)heightData[centerIndex] - realRadius * 100f + 20f) * 0.02f;
        dip = Mathf.Min(9f, Mathf.Abs(dip));
        float innerRadius = 3f + dip;
        float innerRadiusSq = innerRadius * innerRadius;
        float outerRatio = 0.4444444f * radiusCoef;
        float midRatio = 0.1111111f * radiusCoef;
        float outerSq = 8f + innerRadiusSq * outerRatio * outerRatio;
        int span = Mathf.CeilToInt(Mathf.Sqrt(outerSq) / 1.4f + 0.01f);

        int stride = data.stride;
        int dataLength = data.dataLength;

        if (px * px < outerSq)
        {
            float ex = px > 0f ? -0.0001f : 0.0001f;
            positions[posCursor++] = new Vector3(ex, y, pz).normalized * realRadius;
            if (pz * pz < outerSq)
            {
                float ez = pz > 0f ? -0.0001f : 0.0001f;
                positions[posCursor++] = new Vector3(px, y, ez).normalized * realRadius;
                positions[posCursor++] = new Vector3(ex, y, ez).normalized * realRadius;
            }
        }
        else if (pz * pz < outerSq)
        {
            float ez = pz > 0f ? -0.0001f : 0.0001f;
            positions[posCursor++] = new Vector3(px, y, ez).normalized * realRadius;
        }

        float nx = px / realRadius;
        float ny = y / realRadius;
        float nz = pz / realRadius;
        float outerSqNorm = outerSq / (realRadius * realRadius);
        float innerSqNorm = innerRadiusSq / (realRadius * realRadius);

        for (int i = 0; i < posCursor; i++)
        {
            int idx = data.QueryIndex(positions[i]);
            for (int j = -span; j <= span; j++)
            {
                int rowBase = idx + j * stride;
                if (rowBase < 0 || rowBase >= dataLength) continue;
                for (int k = -span; k <= span; k++)
                {
                    int vi = rowBase + k;
                    if ((uint)vi >= (uint)dataLength) continue;
                    if (outModLevels.TryGetValue(vi, out int existing) && existing >= 3) continue;

                    float dx = vertices[vi].x - nx;
                    float dy = vertices[vi].y - ny;
                    float dz = vertices[vi].z - nz;
                    float distSq = dx * dx + dy * dy + dz * dz;
                    if (distSq >= outerSqNorm) continue;

                    int target;
                    if (distSq <= 0.0002f)
                    {
                        target = 3;
                    }
                    else
                    {
                        distSq -= 0.0002f;
                        if (distSq > innerSqNorm) continue;
                        float ratio = distSq / innerSqNorm;
                        if (ratio <= midRatio) target = 2;
                        else if (ratio <= outerRatio) target = 1;
                        else continue;
                    }

                    int current = existing > 0
                        ? existing
                        : (committedLevels.TryGetValue(vi, out int committed) ? committed : data.GetModLevel(vi));
                    if (target < 3 && (target <= existing || target <= current)) continue;

                    outModLevels[vi] = target;
                    int levelDelta = target - current;
                    if (levelDelta <= 0) continue;

                    int heightDelta = planeHeight - heightData[vi];
                    if (heightDelta < 0)
                    {
                        remSandPoint -= levelDelta * heightDelta * 2;
                        continue;
                    }
                    costSandPoint += levelDelta * heightDelta;
                    if (heightDelta > DepressionHeightThreshold && target == 3)
                        hasDepression = true;
                }
            }
        }
    }

    private static int ResolveSegment(PlanetData planet, PlatformSystem platformSystem)
    {
        int segment = platformSystem.segment;
        if (segment > 0) return segment;
        try
        {
            segment = planet.aux?.mainGrid?.segment ?? 0;
        }
        catch { segment = 0; }
        return segment;
    }

    private static int ResolveLatitudeCount(PlatformSystem platformSystem, int segment)
    {
        if (platformSystem.latitudeCount > 0) return platformSystem.latitudeCount;
        if (segment <= 0) return 0;
        return PlanetGrid.DetermineLongitudeSegmentCount(0, segment) * 5 / 2;
    }
}
