using UnityEngine;

namespace DSP.ShieldPlanner.GameData;

/// <summary>
/// 求解器输出（单位方向向量）→ 游戏格点表面坐标（PlanetGrid.SnapTo，0.10.34+ 反编译确认）。
/// 注意：SnapTo(Vector3) 内部 Normalize 只取方向，输出是【单位向量】——
/// 必须再乘 realRadius 才是可放置的表面坐标（这是之前"塔建在星球内部看不见"的根因）。
/// </summary>
public static class GridSnapper
{
    /// <summary>方向向量（求解器输出）→ 吸附后的格点表面坐标（本地，长度=realRadius）。</summary>
    public static Vector3 SnapFromDir(PlanetData planet, Vector3 dir)
        => planet.aux.mainGrid.SnapTo(dir) * planet.realRadius;

    /// <summary>本地坐标（如玩家位置，行星场景内以星球中心为原点）→ 格点表面坐标。</summary>
    public static Vector3 SnapAt(PlanetData planet, Vector3 localPos)
        => planet.aux.mainGrid.SnapTo(localPos) * planet.realRadius;

    /// <summary>3D 表面坐标 → 经纬度(度)（与游戏 SnapTo 的 atan2(x, -z) 一致，仅用于日志/人读）。</summary>
    public static (double lat, double lon) ToLatLon(Vector3 pos)
    {
        double lat = Mathf.Asin(Mathf.Clamp(pos.y / pos.magnitude, -1f, 1f)) * Mathf.Rad2Deg;
        double lon = Mathf.Atan2(pos.x, -pos.z) * Mathf.Rad2Deg;
        if (lon < 0) lon += 360.0;
        return (lat, lon);
    }
}
