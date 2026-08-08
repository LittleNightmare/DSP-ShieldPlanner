using System;
using System.IO;

// 用游戏自己的解析器检查社区全球蓝图结构（对照 BlueprintBuilder 生成结果）
class Program
{
    static void Main(string[] args)
    {
        string code = File.ReadAllText(args.Length > 0 ? args[0] : "bp1_code.txt");
        var bp = BlueprintData.CreateNew(code);
        if (bp == null)
        {
            Console.WriteLine("解析失败");
            return;
        }
        Console.WriteLine($"== 社区全球蓝图 ==");
        Console.WriteLine($"areas={bp.areas.Length} primaryAreaIdx={bp.primaryAreaIdx} cursorTargetArea={bp.cursorTargetArea}");
        Console.WriteLine($"cursorOffset=({bp.cursorOffset_x},{bp.cursorOffset_y}) dragBoxSize=({bp.dragBoxSize_x},{bp.dragBoxSize_y})");
        foreach (var a in bp.areas)
            Console.WriteLine($"  area[{a.index}] parent={a.parentIndex} seg={a.areaSegments} size={a.width}x{a.height} tropic={a.tropicAnchor} off=({a.anchorLocalOffsetX},{a.anchorLocalOffsetY})");
        Console.WriteLine($"buildings={bp.buildings.Length} reformRects={(bp.reformData?.rects?.Length ?? 0)}");
        for (int i = 0; i < Math.Min(5, bp.buildings.Length); i++)
        {
            var b = bp.buildings[i];
            Console.WriteLine($"  b[{i}] area={b.areaIndex} item={b.itemId} off=({b.localOffset_x:F2},{b.localOffset_y:F2},{b.localOffset_z:F2}) off2=({b.localOffset_x2:F2},{b.localOffset_y2:F2},{b.localOffset_z2:F2}) yaw={b.yaw} tilt={b.tilt}");
        }
        if (bp.reformData?.rects != null && bp.reformData.rects.Length > 0)
        {
            var r = bp.reformData.rects[0];
            Console.WriteLine($"  reform[0] x={r.x} y={r.y} w={r.w} h={r.h} data={r.data} area={r.areaIndex}");
        }
    }
}
