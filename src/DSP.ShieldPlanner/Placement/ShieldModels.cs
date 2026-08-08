namespace DSP.ShieldPlanner.Placement;

/// <summary>
/// 建筑 modelIndex 获取：优先从星球已有同类实体拷贝（与游戏内真实建筑一致），
/// 没有则用 ItemProto.ModelIndex 兜底。
/// </summary>
public static class ShieldModels
{
    public static short GetModelIndex(PlanetFactory factory, int protoId)
    {
        var pool = factory.entityPool;
        for (int i = 1; i < factory.entityCursor; i++)
        {
            var e = pool[i];
            if (e.protoId == protoId && e.modelIndex > 0)
                return e.modelIndex;
        }
        var proto = LDB.items.Select(protoId);
        return proto != null ? (short)proto.ModelIndex : (short)0;
    }
}
