using DSP.ShieldPlanner.GameData;
using UnityEngine;

namespace DSP.ShieldPlanner.Placement;

/// <summary>
/// 预建造放置：把护盾加入无人机建造队列。
/// 核心 API：factory.AddPrebuildDataWithComponents(PrebuildData)（CopyPlanetFactory 验证过的调用链）。
/// </summary>
public static class PrebuildPlacer
{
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
