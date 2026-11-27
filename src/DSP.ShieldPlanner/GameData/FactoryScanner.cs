using System.Collections.Generic;
using UnityEngine;

namespace DSP.ShieldPlanner.GameData;

/// <summary>
/// 工厂扫描：读取当前星球建筑/矿脉位置，生成求解器的禁点集合。
/// 数据源：entityPool（建筑）、veinPool（矿脉）[反编译 0.10.34+ 确认结构]
/// </summary>
public static class FactoryScanner
{
    /// <summary>
    /// 扫描全部建筑 → 禁点（单位向量）。
    /// 遍历边界与有效性判断参考 CopyPlanetFactory（entityCursor + protoId &gt; 0）。
    /// </summary>
    /// <param name="factory">星球工厂</param>
    /// <param name="minBuildSize">只把占地 ≥ 此值的建筑当禁点（1=全部含电线杆/带/爪，2=只算中型以上）</param>
    /// <param name="excludeProtoIds">排除的建筑 protoId（如护盾 3008 本身）</param>
    public static List<Vector3> ScanBuildings(PlanetFactory factory, int minBuildSize = 2,
        HashSet<int>? excludeProtoIds = null)
    {
        var result = new List<Vector3>();
        var pool = factory.entityPool;
        for (int i = 1; i < factory.entityCursor; i++)
        {
            var e = pool[i];
            if (e.protoId <= 0) continue;
            if (excludeProtoIds != null && excludeProtoIds.Contains(e.protoId)) continue;
            if (minBuildSize > 1)
            {
                int size = GetBuildSize(e.protoId);
                if (size < minBuildSize) continue;
            }
            if (e.pos.sqrMagnitude > 0.01f)   // 防御：跳过异常/零位置实体
                result.Add(e.pos.normalized);
        }
        // 预建造（未完成建筑）也算占位
        var ppool = factory.prebuildPool;
        for (int i = 1; i < factory.prebuildCursor; i++)
        {
            var p = ppool[i];
            if (p.protoId <= 0) continue;
            if (excludeProtoIds != null && excludeProtoIds.Contains(p.protoId)) continue;
            if (minBuildSize > 1)
            {
                int size = GetBuildSize(p.protoId);
                if (size < minBuildSize) continue;
            }
            if (p.pos.sqrMagnitude > 0.01f)
                result.Add(p.pos.normalized);
        }
        return result;
    }

    /// <summary>读取全部矿脉 → 禁点（单位向量）。</summary>
    public static List<Vector3> ScanVeins(PlanetFactory factory)
    {
        var result = new List<Vector3>();
        var pool = factory.veinPool;
        for (int i = 1; i < factory.veinCursor; i++)
        {
            var v = pool[i];
            if (v.id != i) continue;
            if (v.productId <= 0) continue;   // 空矿脉/无产品跳过
            if (v.pos.sqrMagnitude > 0.01f)
                result.Add(v.pos.normalized);
        }
        return result;
    }

    /// <summary>
    /// 读取已有护盾位置 → 初始覆盖源（单位向量）。同时扫 entityPool 和 prebuildPool
    /// （预建造中/挂起的护盾也算已有，避免求解器在旁重复放置）。
    /// </summary>
    public static List<Vector3> ScanExistingShields(PlanetFactory factory, int shieldProtoId)
    {
        var result = new List<Vector3>();
        var pool = factory.entityPool;
        for (int i = 1; i < factory.entityCursor; i++)
        {
            var e = pool[i];
            if (e.protoId == shieldProtoId && e.pos.sqrMagnitude > 0.01f)
                result.Add(e.pos.normalized);
        }
        var ppool = factory.prebuildPool;
        for (int i = 1; i < factory.prebuildCursor; i++)
        {
            var p = ppool[i];
            if (p.protoId == shieldProtoId && p.pos.sqrMagnitude > 0.01f)
                result.Add(p.pos.normalized);
        }
        return result;
    }

    /// <summary>建筑占地格数（protoId → prefabDesc.blueprintBoxSize），查不到返回 1。</summary>
    public static int GetBuildSize(int protoId)
    {
        try
        {
            var proto = LDB.items.Select(protoId);
            if (proto?.prefabDesc != null)
            {
                var bs = proto.prefabDesc.blueprintBoxSize;
                return bs.x > bs.y ? Mathf.RoundToInt(bs.x) : Mathf.RoundToInt(bs.y);
            }
        }
        catch { /* 旧版或异常数据，按 1 处理 */ }
        return 1;
    }
}
