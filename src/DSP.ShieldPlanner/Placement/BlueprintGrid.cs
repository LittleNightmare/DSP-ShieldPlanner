using System;
using System.Collections.Generic;

namespace DSP.ShieldPlanner.Placement;

/// <summary>
/// 标准星球的一周有 200 × 5 个格子。每个 area 从本纬带最南的一行算起，
/// 高纬的经线比赤道少。用游戏查得的行边界，避免把极点夹进旧模板的最后两格。
/// </summary>
internal sealed class BlueprintGrid
{
    public const int Segments = 200;
    public const int Width = Segments * 5;
    public const int Pole = Width / 4;
    public readonly List<int> FirstRow = new();
    public readonly List<int> Longitudes = new();
    public int Equator { get; }

    public BlueprintGrid(Func<int, int> longitudeSegments)
    {
        for (int row = -Pole; row <= Pole; row++)
        {
            int n = longitudeSegments(row);
            if (Longitudes.Count == 0 || n != Longitudes[Longitudes.Count - 1])
            {
                FirstRow.Add(row);
                Longitudes.Add(n);
            }
            if (row == 0) Equator = Longitudes.Count - 1;
        }
        FirstRow.Add(Pole + 1);  // 哨兵。南北极两行都属于蓝图。
    }

    public int Parent(int i) => i == Equator ? -1 : (i < Equator ? i + 1 : i - 1);

    // 按吸附后的行号选带，但保留原始方向的格内小数，避免二次取整。
    public (int area, double x, double y) Project(int snappedRow, double lat, double lon)
    {
        int i = 0;
        while (i + 1 < Longitudes.Count && snappedRow >= FirstRow[i + 1]) i++;
        double turns = lon / (2 * Math.PI);
        return (i, (turns - Math.Floor(turns)) * Longitudes[i] * 5,
            lat * (Width / (2 * Math.PI)) - FirstRow[i]);
    }
}
