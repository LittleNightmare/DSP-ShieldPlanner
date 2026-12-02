using DSP.ShieldPlanner.GameData;
using UnityEngine;

namespace DSP.ShieldPlanner.Placement;

/// <summary>
/// 预建造放置：把护盾加入无人机建造队列。
/// 核心 API：factory.AddPrebuildDataWithComponents(PrebuildData)（CopyPlanetFactory 验证过的调用链）。
/// </summary>
public static class PrebuildPlacer
{
    /// <summary>放置前避让检查：检测地表点附近是否存在已有建筑、预建造队列建筑，或按当前档位需避让的黑雾目标。</summary>
    public static bool IsClearForShield(PlanetFactory factory, Vector3 gridPos, float minDist = 2.6f,
        DarkFogAvoidMode darkFogMode = DarkFogAvoidMode.Ignore, float darkFogAggroMarginM = 8f)
    {
        float minSq = minDist * minDist;
        var epool = factory.entityPool;
        for (int i = 1; i < factory.entityCursor; i++)
        {
            var e = epool[i];
            if (e.protoId <= 0) continue;
            if ((e.pos - gridPos).sqrMagnitude < minSq) return false;
        }
        var ppool = factory.prebuildPool;
        for (int i = 1; i < factory.prebuildCursor; i++)
        {
            var p = ppool[i];
            if (p.protoId <= 0) continue;
            var ppos = new Vector3((float)p.pos.x, (float)p.pos.y, (float)p.pos.z);
            if ((ppos - gridPos).sqrMagnitude < minSq) return false;
        }

        if (darkFogMode == DarkFogAvoidMode.Ignore) return true;

        float margin = Mathf.Clamp(darkFogAggroMarginM, 0f, 40f);
        float coreSq = FactoryScanner.DarkFogCoreClearanceM * FactoryScanner.DarkFogCoreClearanceM;
        var enemyPool = factory.enemyPool;

        // 1. 活跃黑雾基地核心 + 可选警戒范围
        var bases = factory.enemySystem?.bases;
        if (bases != null && enemyPool != null)
        {
            for (int i = 1; i < bases.cursor; i++)
            {
                var b = bases.buffer[i];
                if (b == null || b.id != i) continue;
                if (b.enemyId <= 0 || b.enemyId >= factory.enemyCursor) continue;
                ref var e = ref enemyPool[b.enemyId];
                if (e.id != b.enemyId) continue;
                Vector3 bpos = new((float)e.pos.x, (float)e.pos.y, (float)e.pos.z);
                float dSq = (bpos - gridPos).sqrMagnitude;
                if (dSq < coreSq) return false;
                if (darkFogMode == DarkFogAvoidMode.AggroRange)
                {
                    float sensorR = b.currentSensorRange > 0.1f ? b.currentSensorRange : 60f;
                    float aggroR = sensorR + margin;
                    if (dSq < aggroR * aggroR) return false;
                }
            }
        }

        // 2. 未填埋黑雾基地坑（kBaseRuinModelIndex=406，保地热站位）
        var rpool = factory.ruinPool;
        if (rpool != null)
        {
            for (int i = 1; i < factory.ruinCursor; i++)
            {
                ref var r = ref rpool[i];
                if (r.id != i || r.modelIndex != DFGBaseComponent.kBaseRuinModelIndex) continue;
                if ((r.pos - gridPos).sqrMagnitude < coreSq) return false;
            }
        }

        // 3. 黑雾地面建筑防重叠（Buildings / AggroRange）：优先使用游戏真实建造碰撞体（含长导轨），无碰撞体回退点距
        if ((darkFogMode == DarkFogAvoidMode.Buildings || darkFogMode == DarkFogAvoidMode.AggroRange) && enemyPool != null)
        {
            var physics = factory.planet?.physics;
            float dfClear = Mathf.Max(minDist, FactoryScanner.ShieldHalfRadiusM);
            float dfMin = Mathf.Max(minDist, FactoryScanner.DarkFogBuildingClearanceM);
            float dfMinSq = dfMin * dfMin;
            for (int i = 1; i < factory.enemyCursor; i++)
            {
                ref var e = ref enemyPool[i];
                if (e.id != i || !FactoryScanner.IsGroundDarkFogBuilding(in e)) continue;
                if (FactoryScanner.OverlapsEnemyBuildColliders(physics, e.colliderId, gridPos, dfClear, out bool checkedAny))
                    return false;
                if (!checkedAny)
                {
                    Vector3 dpos = new((float)e.pos.x, (float)e.pos.y, (float)e.pos.z);
                    if ((dpos - gridPos).sqrMagnitude < dfMinSq) return false;
                }
            }
        }

        // 4. 黑雾炮塔射程/警戒（仅 AggroRange）
        var turrets = factory.enemySystem?.turrets;
        if (darkFogMode == DarkFogAvoidMode.AggroRange && turrets != null)
        {
            for (int i = 1; i < turrets.cursor; i++)
            {
                ref var t = ref turrets.buffer[i];
                if (t.id != i) continue;
                Vector3 tpos = t.muzzleWPos;
                if (enemyPool != null && t.enemyId > 0 && t.enemyId < factory.enemyCursor)
                {
                    ref var e = ref enemyPool[t.enemyId];
                    if (e.id == t.enemyId)
                        tpos = new Vector3((float)e.pos.x, (float)e.pos.y, (float)e.pos.z);
                }
                float tr = Mathf.Max(t.sensorRange, t.realAttactRange);
                if (tr > 0.1f)
                {
                    float totalR = tr + margin;
                    if ((tpos - gridPos).sqrMagnitude < totalR * totalR) return false;
                }
            }
        }

        return true;
    }

    /// <summary>检测地表点是否处于水面或低洼地形（需手动或先铺地基）。</summary>
    public static bool NeedsFoundation(PlanetData planet, Vector3 gridPos)
    {
        try
        {
            if (planet.data == null) return false;
            return planet.data.QueryModifiedHeight(gridPos) < planet.realRadius - 0.15f;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>放置一个护盾（预建造）。返回 prebuild 索引；失败返回 &lt;=0。</summary>
    public static int PlaceShield(PlanetFactory factory, Vector3 gridPos)
    {
        var proto = LDB.items.Select(ShieldPlannerRunner.ShieldProtoId);
        if (proto == null || proto.prefabDesc == null)
        {
            Plugin.Log.LogWarning($"[ShieldPlanner] 未找到护盾原型 {ShieldPlannerRunner.ShieldProtoId}");
            return -1;
        }

        // rot：塔底部对齐表面法线（径向朝外）——identity 会导致模型"东倒西歪"
        var radial = gridPos.normalized;
        var pd = new PrebuildData
        {
            protoId = (short)ShieldPlannerRunner.ShieldProtoId,
            modelIndex = ShieldModels.GetModelIndex(factory, ShieldPlannerRunner.ShieldProtoId),
            pos = new VectorLF3(gridPos.x, gridPos.y, gridPos.z),
            pos2 = VectorLF3.zero,
            rot = Quaternion.FromToRotation(Vector3.up, radial),
            rot2 = Quaternion.identity,
        };
        return factory.AddPrebuildDataWithComponents(pd);
    }
}
