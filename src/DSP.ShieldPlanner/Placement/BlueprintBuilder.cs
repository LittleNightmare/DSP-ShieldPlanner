using System;
using System.Collections.Generic;
using DSP.ShieldPlanner.Solver;
using UnityEngine;

namespace DSP.ShieldPlanner.Placement;

/// <summary>
/// 护盾蓝图构造：把求解结果（球面方向点）转为游戏内存蓝图（BlueprintData），
/// 注入粘贴工具（OpenBlueprintPasteMode）→ 玩家移动光标 + 点击粘贴。
///
/// 【网格与粘贴约定】
/// 1. 标准星球按游戏的真实经度分段逐带构造；其他网格保留社区"全球20盾+信号塔"蓝图（0.10.29）7-area 纬度分层模板：
///    seg 200/160/120/100 逐层递减覆盖高纬（极区 2 格），坐标映射经真实蓝图
///    解析+最小二乘校准（g=0.38°/格，主锚点 -30.4°）。
/// 2. 布局纬圈 {0, ±20.9, ±58.9}（社区蓝图文件的拟合值，Seeds.Twenty 同源；社区主流
///    变体为十二面体/6-8-6@±50°，见 TODO.md 2026-10-26 社区核查），
///    α=38.05° 下 20 盾 100.0000% 独立复验（求解器测试场景 8）。
/// 3. 已解决的历史问题：单 area 大蓝图粘贴崩溃（多光标路径写爆 dotsSnapped[15]）、
///    建筑飞天（localOffset_z 是径向高度非纬度）、area 带错位（14 盾挤一区）、
///    自带地基触发"蓝图子区域被回归线分割"。
/// 4. 已知机制限制（游戏设计如此，非 bug，详见 TODO.md）：
///    a. 多 area 蓝图锚点=光标，布局相对光标展开 → 经度相位跟随光标，无法绝对定位。
///       补洞（星球已有护盾）场景请用面板「代拍」按钮；「蓝图」按钮仅用于全新铺设。
///    b. 旋转（R）或光标高纬 → GenerateAreaGratBoxByBPData 报"蓝图子区域被分割"。
///       正确姿势：光标放赤道（0° 纬线）附近 + 保持 0° 旋转（社区全球蓝图同样）。
///    c. 自带地基（reformData.rects）与多 area 蓝图不兼容（rect 必跨经度格数变化线
///       → BlueprintAreaCrossTropic）；地基由游戏粘贴时原生补（BuildingNeedReform + Shift+F）。
/// 5. 调试：每次 Build 导出 generated_bp_coords.txt（area/offx/offy），
///    本地 tools/prototype/parse_bp.py 可解析反推经纬度验证映射。
/// </summary>
public static class BlueprintBuilder
{
    /// <summary>
    /// 构建全球护盾蓝图。返回 null 表示没有护盾点。
    /// </summary>
    /// <param name="planet">目标星球</param>
    /// <param name="dirs">新护盾方向（求解器 Z-up 输出）</param>
    /// <param name="existingDirs">已有护盾方向（对齐参考，求解器 Z-up 坐标）：编入蓝图以提示位置，
    /// 粘贴时与星球已有护盾重合（重叠被游戏跳过，不重复放置）。
    /// ⚠️ 注意：多 area 蓝图经度相位跟随光标，已有盾无法精确对齐（机制限制，见类注释 4a）。</param>
    public static BlueprintData? Build(PlanetData planet, List<SVec3> dirs,
        List<SVec3>? existingDirs = null)
    {
        if (dirs.Count == 0) return null;

        var bp = BlueprintData.CreateNew();
        bp.shortDesc = $"护盾×{dirs.Count} (DSP ShieldPlanner)";
        bp.author = "DSP ShieldPlanner";
        bp.desc = "自动生成：全球护盾放置（DSP ShieldPlanner）";
        bp.icon0 = 3008;
        bp.layout = EIconLayout.OneIcon;
        BlueprintGrid? grid = null;
        if (planet.aux?.activeGrid?.segment == BlueprintGrid.Segments)
        {
            grid = new BlueprintGrid(row => BlueprintUtils.GetLongitudeSegmentCount(row, BlueprintGrid.Segments));
            ConfigureAreas(bp, grid);
        }
        else
        {
            ConfigureLegacyAreas(bp);
        }

        short model = ShieldModels.GetModelIndex(planet.factory, 3008);
        int nRef = existingDirs?.Count ?? 0;
        int n = dirs.Count;
        bp.buildings = new BlueprintBuilding[nRef + n];
        int bi = 0;
        void AddBuilding(SVec3 d)
        {
            int a;
            double offx, offy;
            float yaw;
            if (grid != null)
            {
                // 求解器以 Z 为极轴。经度以光标为共同参考，不能乘以模板的包围盒宽度。
                double lat = Math.Atan2(d.Z, Math.Sqrt((double)d.X * d.X + (double)d.Y * d.Y));
                int row = BlueprintUtils.GetSnappedLatitudeGridIdx((float)lat, BlueprintGrid.Segments);
                (a, offx, offy) = grid.Project(row, lat, Math.Atan2(d.Y, d.X));
                yaw = lat * Mathf.Rad2Deg >= 49.8 ? 180f : 0f;
            }
            else
            {
                (a, offx, offy) = ProjectLegacy(bp, d.LatitudeDeg(), d.LongitudeDeg());
                yaw = a >= 5 ? 180f : 0f;
            }
            bp.buildings[bi++] = new BlueprintBuilding
            {
                index = bi - 1,
                areaIndex = (sbyte)a,
                localOffset_x = (float)offx,
                localOffset_y = (float)offy,
                localOffset_z = 0f,          // 径向高度 0 = 地面（勿放纬度）
                localOffset_x2 = 0f, localOffset_y2 = 0f, localOffset_z2 = 0f,
                pitch = 0f,
                yaw = yaw,  // 北半区朝南（社区蓝图惯例）
                tilt = 0f,
                itemId = 3008,
                modelIndex = model,
            };
        }
        // 已有护盾在前（对齐参考），新护盾在后
        if (existingDirs != null)
            foreach (var d in existingDirs) AddBuilding(d);
        for (int i = 0; i < n; i++) AddBuilding(dirs[i]);
        // 地基（reformData.rects）：全球蓝图（多 area）与自带地基机制不兼容——
        // 地基 rect 必跨经度格数变化线（每 5 纬度格 1.8°），触发 BlueprintAreaCrossTropic
        // （"蓝图子区域被回归线分割"）。社区全球蓝图全都不带地基（游戏粘贴时原生补 Shift+F）。
        bp.reformData = new BPReformData { rects = new BPReformRect[0] };
#if DEBUG
        // 调试导出：蓝图坐标文件（tools/prototype/parse_bp.py 解析反推经纬度，验证映射正确性）
        try
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < bp.buildings.Length; i++)
            {
                var b = bp.buildings[i];
                sb.Append($"{b.areaIndex}\t{b.localOffset_x:F3}\t{b.localOffset_y:F3}\n");
            }
            var dir = System.IO.Path.GetDirectoryName(typeof(BlueprintBuilder).Assembly.Location);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "generated_bp_coords.txt"), sb.ToString());
        }
        catch { }
#endif
        return bp;
    }

    private static void ConfigureAreas(BlueprintData bp, BlueprintGrid grid)
    {
        bp.cursorOffset_x = BlueprintGrid.Width / 2;
        bp.cursorOffset_y = -grid.FirstRow[grid.Equator];
        bp.dragBoxSize_x = BlueprintGrid.Width;
        bp.dragBoxSize_y = 2 * BlueprintGrid.Pole + 1;
        bp.cursorTargetArea = grid.Equator;
        bp.primaryAreaIdx = grid.Equator;
        bp.areas = new BlueprintArea[grid.Longitudes.Count];
        for (int i = 0; i < bp.areas.Length; i++)
        {
            int parent = grid.Parent(i);
            bp.areas[i] = new BlueprintArea
            {
                index = i, parentIndex = parent, areaSegments = grid.Longitudes[i],
                anchorLocalOffsetY = parent < 0 ? 0 : grid.FirstRow[i] - grid.FirstRow[parent],
                width = grid.Longitudes[i] * 5, height = grid.FirstRow[i + 1] - grid.FirstRow[i]
            };
        }
    }

    private static void ConfigureLegacyAreas(BlueprintData bp)
    {
        // 结构照抄社区"全球20盾+信号塔"（0.10.29 校准）：7 area 纬度分层 + 单光标粘贴
        // （多 area 强制 dotsCursor=1，避免单 area 大蓝图的多光标 IndexOutOfRange）
        bp.cursorOffset_x = 478;
        bp.cursorOffset_y = 80;
        bp.dragBoxSize_x = 956;
        bp.dragBoxSize_y = 315;
        bp.cursorTargetArea = 3;
        bp.primaryAreaIdx = 3;
        bp.areas = new[]
        {
            new BlueprintArea { index = 0, parentIndex = 1, tropicAnchor = 3, areaSegments = 100, anchorLocalOffsetX = 3, anchorLocalOffsetY = -2, width = 479, height = 2 },
            new BlueprintArea { index = 1, parentIndex = 2, tropicAnchor = 0, areaSegments = 120, anchorLocalOffsetX = 0, anchorLocalOffsetY = -25, width = 574, height = 25 },
            new BlueprintArea { index = 2, parentIndex = 3, tropicAnchor = 0, areaSegments = 160, anchorLocalOffsetX = 0, anchorLocalOffsetY = -50, width = 765, height = 50 },
            new BlueprintArea { index = 3, parentIndex = -1, tropicAnchor = 0, areaSegments = 200, anchorLocalOffsetX = 0, anchorLocalOffsetY = 0, width = 956, height = 161 },
            new BlueprintArea { index = 4, parentIndex = 3, tropicAnchor = 0, areaSegments = 160, anchorLocalOffsetX = 0, anchorLocalOffsetY = 161, width = 765, height = 50 },
            new BlueprintArea { index = 5, parentIndex = 4, tropicAnchor = 0, areaSegments = 120, anchorLocalOffsetX = 0, anchorLocalOffsetY = 50, width = 574, height = 25 },
            new BlueprintArea { index = 6, parentIndex = 5, tropicAnchor = 3, areaSegments = 100, anchorLocalOffsetX = 3, anchorLocalOffsetY = 25, width = 479, height = 2 },
        };
    }

    private static (int area, double x, double y) ProjectLegacy(BlueprintData bp, double lat, double lon)
    {
        // 经纬度 → (area, offx, offy)：g=0.38°/格（社区蓝图拟合），各 area 锚点纬度：
        //   a0=-59.7  a1=-58.9  a2=-49.4  a3=-30.4  a4=+30.8  a5=+49.8  a6=+59.3
        // 纬度带（由锚点+h×g 推导，勿用锚点当边界）：
        //   a0: [-90,-58.9)  a1: [-58.9,-49.4)  a2: [-49.4,-30.4)  a3: [-30.4,+30.8)
        //   a4: [+30.8,+49.8)  a5: [+49.8,+59.3)  a6: [+59.3,+90]
        // offx = lon/360 × area.w（经度同参考）；offy = (lat-锚点)/0.38（钳制到 [0, h]）
        double[] anchorLat = { -59.7, -58.9, -49.4, -30.4, 30.8, 49.8, 59.3 };
        int[] areaH = { 2, 25, 50, 161, 50, 25, 2 };
        const double g = 0.38;
        if (lon < 0) lon += 360.0;
        int a;
        if (lat < -58.9) a = 0;
        else if (lat < -49.4) a = 1;
        else if (lat < -30.4) a = 2;
        else if (lat < 30.8) a = 3;
        else if (lat < 49.8) a = 4;
        else if (lat < 59.3) a = 5;
        else a = 6;
        double offy = (lat - anchorLat[a]) / g;
        offy = Math.Max(0, Math.Min(areaH[a] - 0.5, offy));   // 钳制带内
        double offx = lon / 360.0 * bp.areas[a].width;
        return (a, offx, offy);
    }
}

internal static class SvDirExt
{
    /// <summary>SVec3 方向 → 纬度(度)。
    /// ⚠️ 坐标约定：SphereMath.LatLon 的极点在【Z 轴】（z=sin(lat)），求解器输出全部
    /// 来自该坐标系。此处必须读 Z——曾误用游戏约定的 asin(Y)（游戏塔坐标是 Y 极轴），
    /// 导致 F11 蓝图 area 分带与 offy 全错（±58.9° 纬圈被读成 ±31° 内乱值），
    /// 而 F10 代拍路径因 SnapTo 旋转不变未暴露（2026-08-16 代码审查定案修复）。</summary>
    public static double LatitudeDeg(this SVec3 v)
        => Math.Asin(Mathf.Clamp(v.Z / v.Length(), -1f, 1f)) * Mathf.Rad2Deg;

    /// <summary>SVec3 方向 → 经度(度，0..360)。LatLon 的经度在 XY 平面（atan2(y,x)）。</summary>
    public static double LongitudeDeg(this SVec3 v)
    {
        double lon = Math.Atan2(v.Y, v.X) * Mathf.Rad2Deg;
        if (lon < 0) lon += 360.0;
        return lon;
    }
}
