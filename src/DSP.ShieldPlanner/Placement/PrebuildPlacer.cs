using DSP.ShieldPlanner.GameData;
using UnityEngine;

namespace DSP.ShieldPlanner.Placement;

/// <summary>
/// 预建造放置：把护盾加入无人机建造队列。
/// 核心 API：factory.AddPrebuildDataWithComponents(PrebuildData)（CopyPlanetFactory 验证过的调用链）。
/// </summary>
public static class PrebuildPlacer
{
    /// <summary>放置前避让检查：检测地表点附近是否存在已有建筑或预建造队列建筑，防止 AddPrebuildDataWithComponents 盲放重叠。</summary>
    public static bool IsClearForShield(PlanetFactory factory, Vector3 gridPos, float minDist = 2.6f)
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
