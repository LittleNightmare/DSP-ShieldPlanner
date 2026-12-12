using System.Collections.Generic;
using UnityEngine;

namespace DSP.ShieldPlanner.GameData;

/// <summary>黑雾避让模式（4 档，从松到严）。</summary>
public enum DarkFogAvoidMode
{
    /// <summary>无视黑雾（按纯地形/玩家建筑求解与代拍）。</summary>
    Ignore = 0,
    /// <summary>仅避开黑雾基地核心与未填埋基地坑（为地热发电站留位）。</summary>
    CoreOnly = 1,
    /// <summary>避开全部黑雾地面建筑与基地核心/坑（默认，防重叠且可贴近外围建盾）。</summary>
    Buildings = 2,
    /// <summary>避开基地警戒范围与炮塔射程（再加安全余量，安全不引怪）。</summary>
    AggroRange = 3,
}

/// <summary>黑雾扫描结果（用于规划禁点/变半径禁区与日志诊断）。</summary>
public sealed class DarkFogScanResult
{
    public List<Vector3> BuildingDirs = new();
    public List<(Vector3 Dir, float RadiusM)> Zones = new();
    /// <summary>黑雾地面建筑的真实物理碰撞体禁区（规划时叠加建筑额外留白）。</summary>
    public List<(Vector3 Dir, float RadiusM)> BuildingColliderZones = new();
    public int ActiveBases;
    public int Craters;
    public int Buildings;
    public int AggroZones;
    public float MaxRadiusM;
}

/// <summary>玩家建筑/预建造碰撞体扫描结果。</summary>
public sealed class BuildingScanResult
{
    /// <summary>按真实建造碰撞体（或回退点）生成的变半径禁区，半径单位米。</summary>
    public List<(Vector3 Dir, float RadiusM)> Zones = new();
    /// <summary>建筑数（不含行星护盾发生器）。</summary>
    public int BuildingCount;
    /// <summary>已有护盾发生器数（同时作为独立禁区避免叠放）。</summary>
    public int ShieldCount;
    /// <summary>无碰撞体、按圆心回退的建筑数。</summary>
    public int ColliderFallbackCount;
}

/// <summary>手动种植装饰植被扫描结果。</summary>
public sealed class VegeScanResult
{
    /// <summary>按植被碰撞体（或回退点）生成的变半径禁区，半径单位米。</summary>
    public List<(Vector3 Dir, float RadiusM)> Zones = new();
    /// <summary>无有效碰撞体的装饰植被世界坐标（供代拍近距离兜底）。</summary>
    public List<Vector3> NoColliderPositions = new();
    public int Count;
}

/// <summary>
/// 工厂扫描：读取当前星球建筑/矿脉/黑雾位置，生成求解器的禁点集合。
/// 数据源：entityPool（建筑）、veinPool（矿脉）、enemyPool/ruinPool/enemySystem（黑雾）[反编译 0.10.34+ 确认结构]
/// </summary>
public static class FactoryScanner
{
    /// <summary>基地核心/地热坑避让半径（m）：BASE_RADIUS(11.25) + 3.0f，为地热发电站留出空间。</summary>
    public const float DarkFogCoreClearanceM = DFGBaseComponent.BASE_RADIUS + 3.0f;

    /// <summary>黑雾普通建筑落地避让最小间距（m）。</summary>
    public const float DarkFogBuildingClearanceM = 3.5f;

    /// <summary>行星护盾发生器物理占地半半径（m，保证在建筑避让缓冲调至最小时仍能避开导轨与黑雾建筑本体）。</summary>
    public const float ShieldHalfRadiusM = 2.8f;

    /// <summary>将星球表面 3D 弦距（m）换算为球面角半径（度），与游戏 sqrMagnitude 距离口径一致。</summary>
    public static double MetersToAngleDeg(double meters, double planetRadius)
    {
        if (meters <= 0.0 || planetRadius <= 0.1) return 0.0;
        double sinHalf = System.Math.Min(1.0, meters / (2.0 * planetRadius));
        return 2.0 * System.Math.Asin(sinHalf) * 180.0 / System.Math.PI;
    }

    /// <summary>判断是否为地面黑雾建筑（排除移动单位与轨道中继站）。</summary>
    internal static bool IsGroundDarkFogBuilding(in EnemyData e)
    {
        if (e.isSpace || e.dynamic || e.unitId > 0 || e.dfRelayId > 0) return false;
        return e.dfGBaseId > 0
            || e.dfGConnectorId > 0
            || e.dfGReplicatorId > 0
            || e.dfGTurretId > 0
            || e.dfGShieldId > 0
            || e.builderId > 0;
    }

    /// <summary>判断地面格点与游戏 ColliderData 是否重叠（含安全余量）。</summary>
    public static bool OverlapsCollider(in ColliderData cd, Vector3 point, float clearanceM)
    {
        switch (cd.shape)
        {
            case EColliderShape.Sphere:
            {
                float r = cd.radius + clearanceM;
                return (point - cd.pos).sqrMagnitude < r * r;
            }
            case EColliderShape.Capsule:
            {
                Vector3 a = cd.pos - cd.ext;
                Vector3 b = cd.pos + cd.ext;
                Vector3 ab = b - a;
                float abSq = ab.sqrMagnitude;
                float t = abSq > 1e-6f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / abSq) : 0f;
                Vector3 closest = a + ab * t;
                float r = cd.radius + clearanceM;
                return (point - closest).sqrMagnitude < r * r;
            }
            case EColliderShape.Box:
            {
                Vector3 local = Quaternion.Inverse(cd.q) * (point - cd.pos);
                Vector3 clamped = new(
                    Mathf.Clamp(local.x, -cd.ext.x, cd.ext.x),
                    Mathf.Clamp(local.y, -cd.ext.y, cd.ext.y),
                    Mathf.Clamp(local.z, -cd.ext.z, cd.ext.z));
                return (local - clamped).sqrMagnitude < clearanceM * clearanceM;
            }
            default:
                return (point - cd.pos).sqrMagnitude < clearanceM * clearanceM;
        }
    }

    /// <summary>遍历敌方建筑的建造碰撞体链表，检测与地面格点是否发生物理重叠。</summary>
    public static bool OverlapsEnemyBuildColliders(PlanetPhysics? physics, int colliderId,
        Vector3 point, float clearanceM, out bool checkedAny)
    {
        checkedAny = false;
        if (physics == null || colliderId <= 0) return false;

        int colId = colliderId;
        int guard = 0;
        while (colId > 0 && guard++ < 32)
        {
            ColliderData cd = physics.GetColliderData(colId);
            colId = cd.link;
            if (cd.idType == 0 || !cd.isForBuild) continue;
            checkedAny = true;
            if (OverlapsCollider(in cd, point, clearanceM)) return true;
        }
        return false;
    }

    /// <summary>含高度修正的重叠判定：建筑中心可能高于地表（如物流塔/高空传送带），
    /// 地面格点按径向投影到碰撞体中心高度再判定，避免漏检。</summary>
    public static bool OverlapsColliderHorizontal(in ColliderData cd, Vector3 point, float clearanceM)
    {
        Vector3 p = point;
        if (cd.pos.sqrMagnitude > 0.01f && point.sqrMagnitude > 0.01f)
        {
            float dh = Mathf.Abs(cd.pos.magnitude - point.magnitude);
            if (dh < 30f) p = point.normalized * cd.pos.magnitude;
        }
        return OverlapsCollider(in cd, p, clearanceM);
    }

    private static void AddZoneClamped(DarkFogScanResult res, Vector3 dir, float radiusM, bool isAggro)
    {
        if (dir.sqrMagnitude <= 0.01f) return;
        res.Zones.Add((dir.normalized, radiusM));
        if (isAggro) res.AggroZones++;
        if (radiusM > res.MaxRadiusM) res.MaxRadiusM = radiusM;
    }

    /// <summary>
    /// 把对象链表上的真实物理碰撞体采样为精确禁区（覆盖长导轨、建造节点与大型建筑轮廓）。
    /// requireForBuild=true 取建造碰撞体（建筑/黑雾），false 取非建造碰撞体（装饰植被）。
    /// </summary>
    /// <returns>是否至少生成了一个禁区。</returns>
    private static bool AddColliderZones(PlanetPhysics physics, int colliderId, bool requireForBuild,
        float clearanceM, List<(Vector3 Dir, float RadiusM)> zones)
    {
        int before = zones.Count;
        int colId = colliderId;
        int guard = 0;
        while (colId > 0 && guard++ < 32)
        {
            ColliderData cd = physics.GetColliderData(colId);
            colId = cd.link;
            if (cd.idType == 0 || cd.pos.sqrMagnitude <= 0.01f) continue;
            if (requireForBuild ? !cd.isForBuild : cd.isForBuild) continue;

            switch (cd.shape)
            {
                case EColliderShape.Sphere:
                    zones.Add((cd.pos.normalized, cd.radius + clearanceM));
                    break;
                case EColliderShape.Capsule:
                {
                    // 只取切平面分量：竖直胶囊（物流塔等）投影后长度≈0 → 单点，避免沿径向重复叠加。
                    Vector3 n = cd.pos.normalized;
                    Vector3 horizExt = cd.ext - n * Vector3.Dot(cd.ext, n);
                    float halfLen = horizExt.magnitude;
                    if (halfLen <= 2.5f)
                    {
                        zones.Add((cd.pos.normalized, halfLen + cd.radius + clearanceM));
                    }
                    else
                    {
                        int steps = Mathf.Max(2, Mathf.CeilToInt(2f * halfLen / 2.5f));
                        Vector3 dir = horizExt / halfLen;
                        float r = cd.radius + clearanceM;
                        for (int s = 0; s <= steps; s++)
                        {
                            float t = -halfLen + (2f * halfLen) * s / steps;
                            Vector3 p = cd.pos + dir * t;
                            if (p.sqrMagnitude > 0.01f) zones.Add((p.normalized, r));
                        }
                    }
                    break;
                }
                case EColliderShape.Box:
                {
                    Vector3 n = cd.pos.normalized;
                    Vector3 upAxis = cd.q * Vector3.up;
                    bool upright = Mathf.Abs(Vector3.Dot(upAxis, n)) > 0.7f;

                    if (upright)
                    {
                        // 直立建筑：只用箱体自身水平轴，避免任意切向投影丢失 45° 斜向细长箱体的主轴。
                        float ax = Mathf.Abs(cd.ext.x);
                        float az = Mathf.Abs(cd.ext.z);
                        float longH = Mathf.Max(ax, az);
                        float shortH = Mathf.Min(ax, az);
                        if (longH > 3.0f && longH > shortH * 1.5f)
                        {
                            Vector3 axis = ax >= az ? (cd.q * Vector3.right) : (cd.q * Vector3.forward);
                            axis.Normalize();
                            int steps = Mathf.Max(2, Mathf.CeilToInt(2f * longH / 2.5f));
                            float r = shortH + clearanceM;
                            for (int s = 0; s <= steps; s++)
                            {
                                float t = -longH + (2f * longH) * s / steps;
                                Vector3 p = cd.pos + axis * t;
                                if (p.sqrMagnitude > 0.01f) zones.Add((p.normalized, r));
                            }
                        }
                        else
                        {
                            zones.Add((n, Mathf.Sqrt(ax * ax + az * az) + clearanceM));
                        }
                    }
                    else
                    {
                        // 倾斜/贴壁箱体：保留 3 轴最长轴采样。
                        float ax = Mathf.Abs(cd.ext.x);
                        float ay = Mathf.Abs(cd.ext.y);
                        float az = Mathf.Abs(cd.ext.z);
                        float longExt;
                        Vector3 axis;
                        float otherA, otherB;
                        if (ax >= ay && ax >= az)
                        {
                            longExt = ax;
                            axis = Vector3.right;
                            otherA = ay;
                            otherB = az;
                        }
                        else if (ay >= ax && ay >= az)
                        {
                            longExt = ay;
                            axis = Vector3.up;
                            otherA = ax;
                            otherB = az;
                        }
                        else
                        {
                            longExt = az;
                            axis = Vector3.forward;
                            otherA = ax;
                            otherB = ay;
                        }

                        if (longExt <= 3.0f)
                        {
                            zones.Add((n, Mathf.Sqrt(ax * ax + az * az) + clearanceM));
                        }
                        else
                        {
                            float crossR = Mathf.Max(otherA, otherB) + clearanceM;
                            int steps = Mathf.Max(2, Mathf.CeilToInt(2f * longExt / 2.5f));
                            for (int s = 0; s <= steps; s++)
                            {
                                float t = -longExt + (2f * longExt) * s / steps;
                                Vector3 p = cd.pos + cd.q * (axis * t);
                                if (p.sqrMagnitude > 0.01f) zones.Add((p.normalized, crossR));
                            }
                        }
                    }
                    break;
                }
            }
        }
        return zones.Count > before;
    }

    /// <summary>手动种植的装饰植被：排除天然野生（original）与占位 9999。</summary>
    internal static bool IsPlantedDecorativeVege(in VegeData v)
        => v.id > 0 && v.protoId > 0 && v.protoId < 9999 && !v.original;

    /// <summary>
    /// 扫描玩家建筑（entityPool）与预建造（prebuildPool）的真实建造碰撞体 → 变半径禁区。
    /// 护盾发生器单独计数（仅作小半径禁区防叠放），不计入建筑数。
    /// </summary>
    public static BuildingScanResult ScanBuildingColliders(PlanetFactory factory, int shieldProtoId)
    {
        var res = new BuildingScanResult();
        var physics = factory.planet?.physics;

        var pool = factory.entityPool;
        for (int i = 1; i < factory.entityCursor; i++)
        {
            var e = pool[i];
            if (e.protoId <= 0 || e.pos.sqrMagnitude <= 0.01f) continue;
            bool isShield = e.protoId == shieldProtoId;
            if (isShield) res.ShieldCount++;
            else res.BuildingCount++;
            AddOrFallback(physics, e.colliderId, e.pos, res, allowCollider: true);
        }

        var ppool = factory.prebuildPool;
        for (int i = 1; i < factory.prebuildCursor; i++)
        {
            var p = ppool[i];
            if (p.protoId <= 0 || p.pos.sqrMagnitude <= 0.01f) continue;
            bool isShield = p.protoId == shieldProtoId;
            if (isShield) res.ShieldCount++;
            else res.BuildingCount++;
            AddOrFallback(physics, p.colliderId, new Vector3((float)p.pos.x, (float)p.pos.y, (float)p.pos.z),
                res, allowCollider: true);
        }

        return res;
    }

    private static void AddOrFallback(PlanetPhysics? physics, int colliderId, Vector3 pos,
        BuildingScanResult res, bool allowCollider)
    {
        if (allowCollider && physics != null && colliderId > 0 &&
            AddColliderZones(physics, colliderId, requireForBuild: true, ShieldHalfRadiusM, res.Zones))
            return;
        res.Zones.Add((pos.normalized, ShieldHalfRadiusM + 1.0f));
        if (allowCollider) res.ColliderFallbackCount++;
    }

    /// <summary>
    /// 扫描手动种植的装饰植被（0.10.35 植被移植/造景）。
    /// 判定口径：vegePool 中 id==索引、protoId 有效且非 9999、original==false（stateFlags 0x80 为天然野生）。
    /// 植被碰撞体在 colChunks 中为 EObjectType.Vegetable 且 isForBuild==false。
    /// </summary>
    public static VegeScanResult ScanPlantedVeges(PlanetFactory factory)
    {
        var res = new VegeScanResult();
        var physics = factory.planet?.physics;
        var pool = factory.vegePool;
        if (pool == null) return res;
        for (int i = 1; i < factory.vegeCursor; i++)
        {
            ref var v = ref pool[i];
            if (v.id != i || !IsPlantedDecorativeVege(in v) || v.pos.sqrMagnitude <= 0.01f) continue;
            res.Count++;
            if (physics != null && v.colliderId > 0 &&
                AddColliderZones(physics, v.colliderId, requireForBuild: false, ShieldHalfRadiusM, res.Zones))
                continue;
            res.Zones.Add((v.pos.normalized, ShieldHalfRadiusM + 0.8f));
            res.NoColliderPositions.Add(v.pos);
        }
        return res;
    }

    /// <summary>按指定避让模式扫描当前星球的黑雾基地、地热坑、地面建筑与警戒/炮塔射程。</summary>
    public static DarkFogScanResult ScanDarkFog(PlanetFactory factory, DarkFogAvoidMode mode, float aggroMarginM = 8f)
    {
        var res = new DarkFogScanResult();
        if (mode == DarkFogAvoidMode.Ignore) return res;

        float margin = Mathf.Clamp(aggroMarginM, 0f, 40f);
        var epool = factory.enemyPool;

        // 1. 活跃黑雾基地（核心避让 + 可选警戒圈）
        var bases = factory.enemySystem?.bases;
        if (bases != null && epool != null)
        {
            for (int i = 1; i < bases.cursor; i++)
            {
                var b = bases.buffer[i];
                if (b == null || b.id != i) continue;
                if (b.enemyId <= 0 || b.enemyId >= factory.enemyCursor) continue;
                ref var e = ref epool[b.enemyId];
                if (e.id != b.enemyId) continue;
                Vector3 pos = new((float)e.pos.x, (float)e.pos.y, (float)e.pos.z);
                if (pos.sqrMagnitude <= 0.01f) continue;

                Vector3 dir = pos.normalized;
                res.ActiveBases++;
                AddZoneClamped(res, dir, DarkFogCoreClearanceM, isAggro: false);
                if (mode == DarkFogAvoidMode.AggroRange)
                {
                    float sensorR = b.currentSensorRange > 0.1f ? b.currentSensorRange : 60f;
                    AddZoneClamped(res, dir, sensorR + margin, isAggro: true);
                }
            }
        }

        // 2. 未填埋黑雾基地坑（kBaseRuinModelIndex=406，保留地热发电站建造位）
        var rpool = factory.ruinPool;
        if (rpool != null)
        {
            for (int i = 1; i < factory.ruinCursor; i++)
            {
                ref var r = ref rpool[i];
                if (r.id != i || r.modelIndex != DFGBaseComponent.kBaseRuinModelIndex) continue;
                if (r.pos.sqrMagnitude <= 0.01f) continue;

                res.Craters++;
                AddZoneClamped(res, r.pos.normalized, DarkFogCoreClearanceM, isAggro: false);
            }
        }

        // 3. 黑雾地面建筑（建筑/引怪模式：点纳入 BlockInflateDeg 膨胀 + 游戏碰撞体采样保底物理轮廓）
        if ((mode == DarkFogAvoidMode.Buildings || mode == DarkFogAvoidMode.AggroRange) && epool != null)
        {
            var physics = factory.planet?.physics;
            for (int i = 1; i < factory.enemyCursor; i++)
            {
                ref var e = ref epool[i];
                if (e.id != i || !IsGroundDarkFogBuilding(in e)) continue;
                Vector3 pos = new((float)e.pos.x, (float)e.pos.y, (float)e.pos.z);
                if (pos.sqrMagnitude <= 0.01f) continue;

                res.BuildingDirs.Add(pos.normalized);
                res.Buildings++;
                if (physics != null && e.colliderId > 0)
                    AddColliderZones(physics, e.colliderId, requireForBuild: true, ShieldHalfRadiusM, res.BuildingColliderZones);
            }
        }

        // 4. 黑雾炮塔警戒与攻击射程（仅引怪模式）
        var turrets = factory.enemySystem?.turrets;
        if (mode == DarkFogAvoidMode.AggroRange && turrets != null)
        {
            for (int i = 1; i < turrets.cursor; i++)
            {
                ref var t = ref turrets.buffer[i];
                if (t.id != i) continue;
                Vector3 pos = t.muzzleWPos;
                if (epool != null && t.enemyId > 0 && t.enemyId < factory.enemyCursor)
                {
                    ref var e = ref epool[t.enemyId];
                    if (e.id == t.enemyId)
                        pos = new Vector3((float)e.pos.x, (float)e.pos.y, (float)e.pos.z);
                }
                if (pos.sqrMagnitude <= 0.01f) continue;

                float tr = Mathf.Max(t.sensorRange, t.realAttactRange);
                if (tr > 0.1f)
                    AddZoneClamped(res, pos.normalized, tr + margin, isAggro: true);
            }
        }

        return res;
    }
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
