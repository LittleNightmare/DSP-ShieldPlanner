using System;
using DSP.ShieldPlanner.UI;
using HarmonyLib;

namespace DSP.ShieldPlanner;

/// <summary>
/// 游戏生命周期 Harmony 钩子：监听切档、退回主菜单、进出星球、退出蓝图粘贴、全屏界面与机甲死亡，
/// 及时终止后台求解、清理待处理蓝图与残留横幅提示。
/// </summary>
internal static class GameLifecycleHooks
{
    private static void SafeRun(string hookName, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[ShieldPlanner] 生命周期钩子 {hookName} 异常: {ex}");
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameMain), nameof(GameMain.End))]
    private static void GameMain_End_Postfix()
        => SafeRun("GameMain.End", () => Plugin.OnGameSessionEnded("对局结束"));

    [HarmonyPrefix, HarmonyPatch(typeof(GameMain), "OnDestroy")]
    private static void GameMain_OnDestroy_Prefix()
        => SafeRun("GameMain.OnDestroy", () => Plugin.OnGameSessionEnded("GameMain 销毁"));

    [HarmonyPostfix, HarmonyPatch(typeof(UIRoot), nameof(UIRoot.OnGameLoadStart))]
    private static void UIRoot_OnGameLoadStart_Postfix()
        => SafeRun("UIRoot.OnGameLoadStart", () => Plugin.OnGameSessionEnded("开始加载存档"));

    [HarmonyPostfix, HarmonyPatch(typeof(UIRoot), nameof(UIRoot.OnGameLoadFailed))]
    private static void UIRoot_OnGameLoadFailed_Postfix()
        => SafeRun("UIRoot.OnGameLoadFailed", () => Plugin.OnGameSessionEnded("存档加载失败"));

    [HarmonyPostfix, HarmonyPatch(typeof(GameMain), nameof(GameMain.Begin))]
    private static void GameMain_Begin_Postfix()
    {
        if (DSPGame.IsMenuDemo || GameMain.instance == null || GameMain.instance.isMenuDemo)
            return;
        SafeRun("GameMain.Begin", Plugin.OnGameSessionBegan);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(global::GameData), nameof(global::GameData.LeavePlanet))]
    private static void GameData_LeavePlanet_Postfix()
    {
        if (DSPGame.IsMenuDemo || !Plugin.IsInPlayableGame())
            return;
        SafeRun("GameData.LeavePlanet", Plugin.OnLeavePlanet);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(global::GameData), nameof(global::GameData.ArrivePlanet), new[] { typeof(PlanetData) })]
    private static void GameData_ArrivePlanet_Postfix(PlanetData planet)
    {
        if (DSPGame.IsMenuDemo || !Plugin.IsInPlayableGame())
            return;
        SafeRun("GameData.ArrivePlanet", () => Plugin.OnArrivePlanet(planet));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(BuildTool_BlueprintPaste), "_OnClose")]
    private static void BuildTool_BlueprintPaste_OnClose_Postfix()
        => SafeRun("BuildTool_BlueprintPaste._OnClose", Plugin.OnBlueprintPasteClosed);

    [HarmonyPostfix, HarmonyPatch(typeof(UIGame), nameof(UIGame.ShutAllFunctionWindow))]
    private static void UIGame_ShutAllFunctionWindow_Postfix()
        => SafeRun("UIGame.ShutAllFunctionWindow", ShieldPlannerUI.Close);

    [HarmonyPostfix, HarmonyPatch(typeof(UIGame), nameof(UIGame.BeforeEnterFullScreenUI))]
    private static void UIGame_BeforeEnterFullScreenUI_Postfix()
        => SafeRun("UIGame.BeforeEnterFullScreenUI", Plugin.OnEnterFullScreenUI);

    [HarmonyPostfix, HarmonyPatch(typeof(UIGame), nameof(UIGame.OnEnterToMilkyWay))]
    private static void UIGame_OnEnterToMilkyWay_Postfix()
        => SafeRun("UIGame.OnEnterToMilkyWay", Plugin.OnEnterMilkyWay);

    [HarmonyPostfix, HarmonyPatch(typeof(UIEscMenu), "_OnOpen")]
    private static void UIEscMenu_OnOpen_Postfix()
        => SafeRun("UIEscMenu._OnOpen", ShieldPlannerUI.Close);

    [HarmonyPostfix, HarmonyPatch(typeof(Player), nameof(Player.Kill))]
    private static void Player_Kill_Postfix(Player __instance)
    {
        if (DSPGame.IsMenuDemo || GameMain.mainPlayer == null || __instance != GameMain.mainPlayer)
            return;
        SafeRun("Player.Kill", Plugin.OnPlayerKilled);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(UIRoot), "_OnDestroy")]
    private static void UIRoot_OnDestroy_Postfix()
        => SafeRun("UIRoot._OnDestroy", ShieldPlannerUI.OnUIRootDestroy);
}
