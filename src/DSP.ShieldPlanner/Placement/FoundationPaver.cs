using System;
using System.Collections.Generic;
using UnityEngine;

namespace DSP.ShieldPlanner.Placement;

/// <summary>一次自动铺地基的原生调用结果。</summary>
public struct FoundationPaveResult
{
    /// <summary>是否真正调用了游戏原生铺地基流程。</summary>
    public bool Attempted;
    /// <summary>游戏原生流程是否返回成功（<c>DetermineReforms() == true</c>）。</summary>
    public bool Succeeded;
    /// <summary>游戏判定地基或沙土不足（原生已弹出「物品不足」/「沙土不足」，本次未铺任何地基）。</summary>
    public bool InsufficientMaterials;
    /// <summary>前置条件不满足而跳过（未解锁地基工具、正在原生蓝图粘贴等）。</summary>
    public bool Skipped;
    /// <summary>背包实际扣除的地基块数。</summary>
    public int FoundationsUsed;
    /// <summary>沙土净变化（负值 = 消耗）。</summary>
    public long SandDelta;

    public bool Paved => Succeeded && (FoundationsUsed > 0 || SandDelta != 0);
}

/// <summary>
/// 代拍自动铺地基：直接委托游戏原生的
/// <c>BuildTool_BlueprintPaste.ComputeReform</c> + <c>DetermineReforms()</c>（<c>BuildingNeedReform</c> 分支）。
/// <para>
/// 之所以这样做：这段原生代码已完整实现「哪些格需要地基 / 沙土折算 / 沙盒免地基 / 无限沙土 /
/// 增产剂 / 笔刷样式 / 高度图 / 网格刷新 / 陆地占比 / 植被清理 / 熔岩星地热 / 矿脉埋藏」等全部规则，
/// 我们只负责把护盾底座的落点喂进去，其余判断与消耗一律由游戏自己决定，
/// 从而永远不会因为游戏更新而漏掉某条判断。
/// </para>
/// <para>
/// 这里直接访问 <c>BuildTool_BlueprintPaste</c> 的私有成员，依赖
/// <c>AssemblySecurity.cs</c> 中的 <c>SkipVerification</c> + <c>UnverifiableCode</c>
/// 配合 publicized <c>DysonSphereProgram.GameLibs</c>（DSP 社区标准写法）。
/// 游戏若大改这些成员，会在 JIT/调用处直接报错（fail-fast），便于第一时间发现而不是静默失效。
/// </para>
/// </summary>
public static class FoundationPaver
{
    /// <summary>地基物品 ID（反编译 <c>BuildTool_BlueprintPaste.kFoundationItemId</c>）。</summary>
    public const int FoundationItemId = 1131;

    private static bool _warnedNoLandPoints;

    /// <summary>
    /// 用游戏原生流程为给定护盾落点自动铺地基。
    /// 必须在主线程调用；内部会临时借用玩家的蓝图粘贴工具并在结束后完整还原其状态。
    /// </summary>
    public static FoundationPaveResult TryPaveNative(PlanetData planet, PlanetFactory factory, Player player,
        IReadOnlyList<Vector3> shieldPositions)
    {
        var result = new FoundationPaveResult();
        if (planet?.data == null || factory == null || player?.package == null ||
            shieldPositions == null || shieldPositions.Count == 0)
            return result;

        var actionBuild = player.controller?.actionBuild;
        var bpTool = actionBuild?.blueprintPasteTool;
        if (actionBuild == null || bpTool == null || actionBuild.reformTool == null)
        {
            result.Skipped = true;
            Plugin.Log.LogInfo("[ShieldPlanner] 自动铺地基：当前无法取得游戏地基工具，已跳过（护盾照常放置）");
            return result;
        }

        // 正在使用游戏原生蓝图粘贴时不要借用该工具，避免打断玩家操作
        if (actionBuild.blueprintMode == EBlueprintMode.Paste)
        {
            result.Skipped = true;
            Plugin.Log.LogInfo("[ShieldPlanner] 自动铺地基：玩家正在使用蓝图粘贴，已跳过（护盾照常放置）");
            return result;
        }

        var shieldItem = LDB.items.Select(ShieldPlannerRunner.ShieldProtoId);
        var desc = shieldItem?.prefabDesc;

        // —— 借用前备份现场 ——
        PlanetData? origPlanet = bpTool.planet;
        PlanetFactory? origFactory = bpTool.factory;
        EBlueprintPasteResult origResult = bpTool.result;
        int origLatCount = bpTool.latitudeCount;
        bool origHasPasted = bpTool.hasPastedReform;
        var origTmpPackage = bpTool.tmpPackage;

        result.Attempted = true;
        try
        {
            bpTool.planet = planet;
            bpTool.factory = factory;
            // segment 是只读属性（planet.aux.activeGrid.segment），只需同步 latitudeCount
            int segment = bpTool.segment;
            bpTool.latitudeCount = PlanetGrid.DetermineLongitudeSegmentCount(0, segment) * 5 / 2;

            bpTool.reformGridIds ??= new HashSet<int>();
            bpTool.reformGridIds.Clear();
            bpTool.tmpModLevel ??= new Dictionary<int, int>();
            bpTool.tmpModLevel.Clear();

            // 原生 TakeTailItemsWithIncTable 会自行分配该表，这里保持清空以复用
            if (bpTool.tmpReformIncTable != null)
                Array.Clear(bpTool.tmpReformIncTable, 0, bpTool.tmpReformIncTable.Length);

            var package = player.package;
            if (bpTool.tmpPackage == null)
                bpTool.tmpPackage = new StorageComponent(package.size);
            else if (bpTool.tmpPackage.size != package.size)
                bpTool.tmpPackage.SetSize(package.size);
            Array.Copy(package.grids, bpTool.tmpPackage.grids, bpTool.tmpPackage.size);

            bpTool.result = EBlueprintPasteResult.BuildingNeedReform;

            // —— 采集每个护盾底座需要平整的地形格（原生 ComputeReform / AddReformGridId） ——
            var preview = new BuildPreview();
            bool hasLandPoints = desc != null && desc.landPoints != null && desc.landPoints.Length > 0;
            if (!hasLandPoints && !_warnedNoLandPoints)
            {
                _warnedNoLandPoints = true;
                Plugin.Log.LogInfo("[ShieldPlanner] 护盾原型无 landPoints，地基采样回退为底座中心 2m 五点");
            }

            for (int i = 0; i < shieldPositions.Count; i++)
            {
                var pos = shieldPositions[i];
                if (pos.sqrMagnitude < 0.01f) continue;

                var rot = Quaternion.FromToRotation(Vector3.up, pos.normalized);
                if (hasLandPoints)
                {
                    preview.item = shieldItem;
                    preview.desc = desc;
                    preview.lpos = pos;
                    preview.lrot = rot;
                    bpTool.ComputeReform(preview);
                }
                else
                {
                    const float r = 2f;
                    bpTool.AddReformGridId(pos.normalized);
                    bpTool.AddReformGridId((pos + rot * new Vector3(r, 0f, 0f)).normalized);
                    bpTool.AddReformGridId((pos + rot * new Vector3(-r, 0f, 0f)).normalized);
                    bpTool.AddReformGridId((pos + rot * new Vector3(0f, 0f, r)).normalized);
                    bpTool.AddReformGridId((pos + rot * new Vector3(0f, 0f, -r)).normalized);
                }
            }

            if (bpTool.reformGridIds.Count == 0)
            {
                // 全部落在已平整/已铺区域：零消耗
                result.Succeeded = true;
                return result;
            }

            long sandBefore = player.sandCount;
            int foundBefore = package.GetItemCount(FoundationItemId);

            // —— 交给游戏原生判定与执行 ——
            result.Succeeded = bpTool.DetermineReforms();
            result.InsufficientMaterials = !result.Succeeded;

            result.FoundationsUsed = Math.Max(0, foundBefore - package.GetItemCount(FoundationItemId));
            result.SandDelta = player.sandCount - sandBefore;
            return result;
        }
        finally
        {
            try { bpTool.ClearReformData(); } catch { /* 清理失败不影响还原 */ }
            bpTool.planet = origPlanet;
            bpTool.factory = origFactory;
            bpTool.result = origResult;
            bpTool.latitudeCount = origLatCount;
            bpTool.hasPastedReform = origHasPasted;
            bpTool.tmpPackage = origTmpPackage;
        }
    }
}
