using System.Collections.Generic;
using UnityEngine;

namespace DSP.ShieldPlanner.GameData;

/// <summary>
/// 护盾系统信息读取（游戏 0.10.34+，反编译确认）：
/// - 覆盖形状 = PlanetATField.generatorMatrix（Vector4[80]，xyz=塔位置 w=场强），GPU shader 逐顶点计算
/// - 两个官方口径必须分开读：全球填充度 globeFillRatio = physicsArgs[0] / (verts×1000)（场覆盖，充能相关），
///   防御覆盖度 globeDefenceCoveryRatio = physicsArgs[1] / (verts×1000)（真实防御覆盖，反推 α 用后者）
/// - 护盾半径相关参数 = displayMaterial["_K"]（场衰减系数，半径藏在 shader 公式里）
/// </summary>
public static class ShieldInfo
{
    /// <summary>获取玩家当前所在星球的护盾系统。</summary>
    public static PlanetATField? GetATField()
    {
        var planet = GameMain.localPlanet;
        if (planet == null) return null;
        return planet.factory?.planetATField;
    }

    /// <summary>
    /// 护盾场衰减参数 _K（游戏数据，非猜测）：优先读运行时护盾材质，
    /// 无护盾塔时回退读默认材质 planet-atfield-proto（resources.assets 内嵌，0.10.34+ 确认存在）。
    /// </summary>
    public static float GetK(PlanetATField? field)
    {
        var mat = field?.displayMaterial;
        if (mat != null)
        {
            float k = mat.GetFloat("_K");
            if (k != 0f) return k;
        }
        try
        {
            var proto = Resources.Load<Material>("planet-atfield-proto");
            if (proto != null)
            {
                float k = proto.GetFloat("_K");
                if (k != 0f) return k;
            }
        }
        catch (System.Exception)
        {
            // 资源加载失败就返回 0，调用方自行处理
        }
        return 0f;
    }

    /// <summary>全球填充度（0..1，场覆盖口径，充能相关——不是真实防御覆盖，勿当覆盖% 读）。无护盾塔时 physicsArgs 为 null，返回 0。</summary>
    public static double GetGlobeFillRatio(PlanetATField? field)
    {
        if (field == null || field.physicsArgs == null) return 0.0;
        return field.globeFillRatio;
    }

    /// <summary>官方防御覆盖度（0..1，真实防御覆盖口径，反推 α 用此值）。无护盾塔时 physicsArgs 为 null，返回 0。</summary>
    public static double GetGlobeDefenceCoverageRatio(PlanetATField? field)
    {
        if (field == null || field.physicsArgs == null) return 0.0;
        return field.globeDefenceCoveryRatio;
    }

    /// <summary>当前星球所有护盾塔的位置（3D 球面坐标）+ 场强。</summary>
    public static List<Vector4> GetGenerators(PlanetATField? field)
    {
        var result = new List<Vector4>();
        if (field == null || field.defense == null) return result;
        var pool = field.defense.fieldGenerators;
        var buffer = pool.buffer;
        for (int i = 1; i < pool.cursor; i++)
        {
            if (buffer[i].id == i)
                result.Add(buffer[i].holder);
        }
        return result;
    }

    /// <summary>估算单塔覆盖角半径 α（度）。无护盾塔/数据不足返回 null。
    /// ⚠️ 2026-08-09 口径修正：必须用【防御覆盖度】反推（此前误用填充度=充能进度，
    /// 2 盾充能 9.98% 时反推出 25.82° 的假 α——用户实测困惑的根源之一）。
    /// 注意：覆盖度接近 100% 时反推饱和失真（冗余塔重叠），仅少数塔时可信。</summary>
    public static double? EstimateAlpha(PlanetATField? field)
    {
        if (field == null || field.physicsArgs == null) return null;
        int n = field.generatorCount;
        if (n <= 0) return null;
        double ratio = GetGlobeDefenceCoverageRatio(field) / n;   // 近似单塔占比（重叠会低估）
        if (ratio <= 0.0 || ratio >= 1.0) return null;
        double cosA = 1.0 - 2.0 * ratio;
        if (cosA < -1.0 || cosA > 1.0) return null;
        return System.Math.Acos(cosA) * 180.0 / System.Math.PI;
    }
}
