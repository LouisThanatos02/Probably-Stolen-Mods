// .NET 基礎型別：例外處理與空陣列。
using System;
// IEnumerator 用於只等待一個畫面呈現週期的 Coroutine。
using System.Collections;
// Harmony 用來掛接遊戲介面的開啟及關閉方法。
using HarmonyLib;
// Unity UI 位置快照所需型別。
using UnityEngine;

/// <summary>模組進入點：安裝介面事件掛接，卸載時恢復暫存的機器視窗。</summary>
public sealed class WildeUiPinMod : IMod
{
    // 本模組的 Harmony 管理器。
    private Harmony harmony;

    // 載入模組並安裝所有 Harmony Patch。
    public void Init(ModManifest manifest)
    {
        // 建立此模組專用的 Harmony ID。
        harmony = new Harmony("wilde_ui_pin");
        // 掃描並套用本 DLL 中的所有 Patch。
        harmony.PatchAll(typeof(WildeUiPinMod).Assembly);
    }

    // 遊戲啟用模組時不需要額外工作。
    public void OnEnable() { }

    // 卸載時顯示還留在快照中的機器視窗，避免留下隱藏狀態。
    public void OnDisable()
    {
        // 取消尚未執行的延後工作，並在模組卸載時恢復已隱藏的視窗。
        InterfaceCycle.Shutdown();
        // 移除本模組安裝的 Harmony Patch。
        if (harmony != null)
            harmony.UnpatchAll("wilde_ui_pin");
    }
}

/// <summary>共用且單純的記錄、關閉、重開、清除流程。</summary>
internal static class InterfaceCycle
{
    // 只保存機器／容器視窗，不把電話混入機器視窗紀錄。
    private static WindowSnapshot[] machineRecords = Array.Empty<WindowSnapshot>();
    // 防止同一介面連續收到多次 Open 呼叫時重複記錄或隱藏。
    private static bool cycleActive;
    // 電話不進入機器快照，只記錄目標介面開啟前電話是否真的顯示。
    private static bool phoneWasOpen;
    // 升級介面開啟後等待畫面呈現的單次排程旗標。
    private static bool deferredBeginPending;
    // 只在升級介面需要延後一幀時建立的輕量 Coroutine 宿主。
    private static InterfaceCycleRunner runner;

    // 目標介面開啟前先記錄，再隱藏機器並關閉電話。
    internal static void Begin()
    {
        // 兩種目標介面不會同時開啟；此旗標只避免重複執行同一輪流程。
        if (cycleActive)
            return;

        // 先標記進入流程，避免下方視窗操作引發回呼時重入。
        cycleActive = true;
        try
        {
            // 電話是獨立 UI；只記錄原本開啟狀態，不把電話放進機器清單。
            PhoneUIManager phone = PhoneUIManager.Instance;
            phoneWasOpen = phone != null && phone.phonePanel != null && phone.phonePanel.activeInHierarchy;
            // 先保存機器視窗及座標，供關閉目標介面後重開。
            RecordMachineInterfaces();
            // 隱藏已記錄的機器視窗，並一律呼叫電話關閉方法。
            CloseAllMachineInterfacesAndPhone();
        }
        catch (Exception exception)
        {
            // 失敗時清除狀態，避免下次介面開啟被卡在「已執行」狀態。
            ClearMachineInterfaceRecord();
            // 同步丟棄本輪電話快照。
            phoneWasOpen = false;
            // 記錄到遊戲內 Console，方便檢視本次錯誤。
            Debug.LogError("[王爾德與意見箱介面專注] 開啟前關閉流程失敗：" + exception);
        }
    }

    // 升級介面原生 Open 完成後呼叫，等目前畫面呈現完再執行關窗流程。
    internal static void ScheduleBeginAfterFrame()
    {
        // 同一輪只排程一次，避免重複 Open 呼叫建立多個等待工作。
        if (cycleActive || deferredBeginPending)
            return;

        // 確保有一個只在等待期間工作的 Coroutine 宿主。
        if (runner == null)
        {
            // 建立專用物件，不依附可能在介面切換時被銷毀的場景物件。
            GameObject host = new GameObject("WildeUiPinDeferredCycle");
            UnityEngine.Object.DontDestroyOnLoad(host);
            runner = host.AddComponent<InterfaceCycleRunner>();
        }

        // 標記並啟動單次等待；不建立逐幀 Update 輪詢。
        deferredBeginPending = true;
        runner.StartDeferredBegin();
    }

    // Coroutine 等待完成後呼叫；清旗標再執行一般的共用開啟流程。
    internal static void RunDeferredBegin()
    {
        // 若目標介面已先關閉或模組已卸載，丟棄這次排程。
        if (!deferredBeginPending)
            return;

        // 先清除排程狀態，再開始記錄和關閉視窗。
        deferredBeginPending = false;
        Begin();
    }

    // 記錄當下可見、可移動且由物品 contentWindow 擁有的機器／容器視窗。
    private static void RecordMachineInterfaces()
    {
        // 取得遊戲視窗管理器。
        WindowsHandler handler = WindowsHandler.current;
        // 管理器或清單不存在時，保留空快照。
        if (handler == null || handler.visibleWindows == null)
        {
            machineRecords = Array.Empty<WindowSnapshot>();
            return;
        }

        // 複製原清單，避免後續隱藏視窗時影響正在列舉的集合。
        PixelWindow[] visible = handler.visibleWindows.ToArray();
        // 預先配置清單容量，減少此事件中的配置次數。
        var records = new System.Collections.Generic.List<WindowSnapshot>(visible.Length);
        // 僅記錄機器／容器視窗；電話由 PhoneUIManager 獨立處理。
        foreach (PixelWindow window in visible)
        {
            // 符合機器視窗條件時，保存視窗參考和目前位置。
            if (IsMachineInterface(window))
                records.Add(WindowSnapshot.Capture(window));
        }

        // 固定本輪快照，後續只處理這些原本開啟的視窗。
        machineRecords = records.ToArray();
    }

    // 判斷視窗是否屬於遊戲視窗系統中的可移動浮窗。
    private static bool IsMachineInterface(PixelWindow window)
    {
        // 不再要求 parentItems/contentWindow 必須相符，避免漏掉特殊機器浮窗。
        // 電話由 PhoneUIManager 單獨處理，不會因這個條件混入機器清單。
        return window != null && window.canMove;
    }

    // 關閉已記錄的所有機器視窗，並且每次都呼叫電話原生關閉方法。
    private static void CloseAllMachineInterfacesAndPhone()
    {
        // 對每個記錄的機器視窗各呼叫一次 Hide。
        foreach (WindowSnapshot record in machineRecords)
        {
            // 避免處理已被遊戲銷毀的 Unity 物件。
            if (record.Window == null)
                continue;

            try
            {
                // 以遊戲原生視窗方法隱藏機器介面。
                record.Window.Hide();
            }
            catch (Exception exception)
            {
                // 單一視窗失敗不阻止其他視窗及電話關閉。
                Debug.LogError("[王爾德與意見箱介面專注] 機器視窗關閉失敗：" + exception);
            }
        }

        // 電話不在機器快照中；每次目標介面開啟都獨立呼叫電話 CloseUI。
        PhoneUIManager phone = PhoneUIManager.Instance;
        if (phone != null)
        {
            try
            {
                // 呼叫遊戲原生電話介面關閉方法。
                phone.CloseUI();
            }
            catch (Exception exception)
            {
                // 電話關閉失敗時記錄錯誤，但不阻止目標介面繼續開啟。
                Debug.LogError("[王爾德與意見箱介面專注] 電話關閉失敗：" + exception);
            }
        }
    }

    // 重開本輪記錄的機器視窗並恢復其原位置；不處理電話。
    private static void ReopenMachineInterfaces()
    {
        // 依快照順序逐一顯示原本開啟的機器視窗。
        foreach (WindowSnapshot record in machineRecords)
        {
            // 略過已被遊戲銷毀的視窗。
            if (record.Window == null)
                continue;

            try
            {
                // 呼叫原生顯示方法，再還原保存的位置。
                record.Window.Show();
                ApplyPosition(record);
            }
            catch (Exception exception)
            {
                // 單一視窗重開失敗時繼續處理其餘快照。
                Debug.LogError("[王爾德與意見箱介面專注] 機器視窗重開失敗：" + exception);
            }
        }
    }

    // 清空本輪機器視窗紀錄並解除重複呼叫保護，供下一次介面開啟使用。
    private static void ClearMachineInterfaceRecord()
    {
        // 清除所有視窗參考。
        machineRecords = Array.Empty<WindowSnapshot>();
        // 解除本輪狀態，避免後續意見箱／升級介面無法再次執行。
        cycleActive = false;
    }

    // 意見箱或升級介面關閉後共用此流程；電話是否重開由呼叫端決定。
    internal static void Finish(bool openPhone)
    {
        // 若使用者在延後工作執行前便關閉介面，取消待執行項目。
        CancelDeferredBegin();
        // 沒有進行中的流程時不重複操作視窗。
        if (!cycleActive)
            return;

        // 電話只有原本開著且意見箱關閉時才重開；升級介面永遠不重開電話。
        bool shouldReopenPhone = openPhone && phoneWasOpen;
        try
        {
            // 先恢復原本開啟的機器介面。
            ReopenMachineInterfaces();
        }
        finally
        {
            // 無論重開是否遇到錯誤，都清除快照和活動旗標。
            ClearMachineInterfaceRecord();
            // 清除獨立電話狀態，防止下一輪沿用舊狀態。
            phoneWasOpen = false;
        }

        // 只有意見箱關閉且電話原先開啟時，才獨立重開電話。
        if (shouldReopenPhone)
            OpenPhone();
    }

    // 停止等待中的 Coroutine；目標在工作執行前關閉時不應延遲關機器視窗。
    private static void CancelDeferredBegin()
    {
        // 清除旗標，讓即使已排進 Unity queue 的回呼也會安全略過。
        deferredBeginPending = false;
        // 停止宿主上目前的單次等待 Coroutine。
        if (runner != null)
            runner.StopAllCoroutines();
    }

    // 模組卸載時取消排程、還原視窗並銷毀等待宿主。
    internal static void Shutdown()
    {
        // 先停止所有延後工作。
        CancelDeferredBegin();
        // 還原已隱藏的機器視窗，不要求重開電話。
        Finish(openPhone: false);
        // 清除 Coroutine 宿主，避免留下常駐遊戲物件。
        if (runner != null)
        {
            UnityEngine.Object.Destroy(runner.gameObject);
            runner = null;
        }
    }

    // 獨立開啟電話；不把電話寫入或混入機器視窗快照。
    private static void OpenPhone()
    {
        // 取得遊戲的電話介面管理器。
        PhoneUIManager phone = PhoneUIManager.Instance;
        // 管理器不存在時沒有可呼叫的電話介面。
        if (phone == null)
            return;

        try
        {
            // 呼叫遊戲原生電話開啟方法。
            phone.OpenUI();
        }
        catch (Exception exception)
        {
            // 記錄電話開啟錯誤，不影響機器介面恢復結果。
            Debug.LogError("[王爾德與意見箱介面專注] 電話開啟失敗：" + exception);
        }
    }

    // 保存單一視窗參考、錨點座標與相對 Canvas 的正規化螢幕座標。
    private sealed class WindowSnapshot
    {
        // 原本開啟的機器視窗。
        internal readonly PixelWindow Window;
        // Canvas 錨點位置，作為還原備援值。
        internal readonly Vector2 AnchoredPosition;
        // 是否成功保存正規化螢幕位置。
        internal readonly bool HasNormalizedPosition;
        // 視窗中心點相對 Canvas 的比例座標。
        internal readonly Vector2 NormalizedPosition;

        // 建立不可變的位置快照。
        private WindowSnapshot(PixelWindow window, Vector2 anchored, bool hasNormalized, Vector2 normalized)
        {
            Window = window;
            AnchoredPosition = anchored;
            HasNormalizedPosition = hasNormalized;
            NormalizedPosition = normalized;
        }

        // 從視窗目前的 RectTransform 擷取位置。
        internal static WindowSnapshot Capture(PixelWindow window)
        {
            // 取得視窗的 Unity UI RectTransform。
            RectTransform rect = window.rectTransform;
            // 預設使用錨點座標作為備援。
            Vector2 normalized = Vector2.zero;
            bool hasNormalized = false;
            // 取得視窗所屬 Canvas。
            Canvas canvas = rect != null ? rect.GetComponentInParent<Canvas>() : null;
            if (canvas != null)
            {
                // 只在 Canvas 尺寸有效時換算比例座標。
                Rect canvasRect = canvas.pixelRect;
                if (canvasRect.width > 0f && canvasRect.height > 0f)
                {
                    // Overlay Canvas 不使用 Camera，其餘模式使用 Canvas 指定的 Camera。
                    Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    // 將視窗世界座標轉成螢幕座標。
                    Vector2 screen = RectTransformUtility.WorldToScreenPoint(camera, rect.position);
                    // 保存相對 Canvas 左下角的比例位置。
                    normalized = new Vector2(
                        (screen.x - canvasRect.xMin) / canvasRect.width,
                        (screen.y - canvasRect.yMin) / canvasRect.height);
                    hasNormalized = true;
                }
            }

            // 回傳位置快照；若 RectTransform 不存在，錨點備援設為零。
            return new WindowSnapshot(window, rect != null ? rect.anchoredPosition : Vector2.zero, hasNormalized, normalized);
        }
    }

    // 將已保存的位置套用至剛顯示的視窗。
    private static void ApplyPosition(WindowSnapshot record)
    {
        // 取得視窗與 RectTransform；物件銷毀時直接結束。
        PixelWindow window = record.Window;
        RectTransform rect = window != null ? window.rectTransform : null;
        if (rect == null)
            return;

        // 重新取得目前 Canvas，因為視窗可能被遊戲重掛到 UI 階層。
        Canvas canvas = rect.GetComponentInParent<Canvas>();
        // 缺少比例座標或 Canvas 時，使用原本的錨點位置。
        if (!record.HasNormalizedPosition || canvas == null)
        {
            rect.anchoredPosition = record.AnchoredPosition;
            return;
        }

        // Canvas 尺寸無效時也使用錨點備援值。
        Rect canvasRect = canvas.pixelRect;
        if (canvasRect.width <= 0f || canvasRect.height <= 0f)
        {
            rect.anchoredPosition = record.AnchoredPosition;
            return;
        }

        // 將保存的比例座標換算回目前 Canvas 的螢幕座標。
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 screen = new Vector2(
            canvasRect.xMin + record.NormalizedPosition.x * canvasRect.width,
            canvasRect.yMin + record.NormalizedPosition.y * canvasRect.height);
        // 把螢幕座標轉回 Canvas 世界座標並設定位置。
        RectTransform canvasRectTransform = canvas.transform as RectTransform;
        Vector3 world;
        if (canvasRectTransform != null && RectTransformUtility.ScreenPointToWorldPointInRectangle(
            canvasRectTransform, screen, camera, out world))
            rect.position = world;
        else
            // 座標轉換失敗時使用錨點位置。
            rect.anchoredPosition = record.AnchoredPosition;
    }
}

// 只為升級介面提供一次 WaitForEndOfFrame，不含 Update 或重複輪詢。
internal sealed class InterfaceCycleRunner : MonoBehaviour
{
    // 開始唯一的延後流程 Coroutine。
    internal void StartDeferredBegin()
    {
        // 確保不會重複啟動多個等待流程。
        StopAllCoroutines();
        StartCoroutine(BeginAfterPresentedFrame());
    }

    // 讓遊戲先完成目前畫面的 UI 建立與呈現，再處理視窗。
    private IEnumerator BeginAfterPresentedFrame()
    {
        // 等待目前影格完成渲染；沒有定時器或逐幀 Update。
        yield return new WaitForEndOfFrame();
        // 下一個階段只執行一次記錄、隱藏及電話關閉。
        InterfaceCycle.RunDeferredBegin();
    }
}

// 攔截意見箱開啟；只做一次共用關閉流程，接著放行原生方法。
[HarmonyPatch(typeof(ReputationUIManager), "OpenUI")]
internal static class FeedbackOpenPatch
{
    // Prefix 回傳 true，讓遊戲原本的意見箱 OpenUI 正常執行。
    private static bool Prefix()
    {
        // 記錄並隱藏機器視窗、關閉電話。
        InterfaceCycle.Begin();
        return true;
    }
}

// 攔截意見箱關閉；恢復機器視窗與位置，然後獨立開啟電話。
[HarmonyPatch(typeof(ReputationUIManager), "CloseUI")]
internal static class FeedbackClosePatch
{
    // Postfix 在遊戲原生意見箱關閉完成後執行。
    private static void Postfix()
    {
        // true 表示此介面關閉時也要重開電話。
        InterfaceCycle.Finish(openPhone: true);
    }
}

// 意見箱右上角 X 會經由 ToggleUI；此補充掛接涵蓋未走 CloseUI 的關閉分支。
[HarmonyPatch(typeof(ReputationUIManager), "ToggleUI")]
internal static class FeedbackToggleClosePatch
{
    // ToggleUI 完成後，只有面板已關閉才執行恢復；開啟分支不動本輪狀態。
    private static void Postfix(ReputationUIManager __instance)
    {
        // uiPanel inactive 表示這次 ToggleUI 是關閉操作。
        if (__instance == null || __instance.uiPanel == null || !__instance.uiPanel.activeInHierarchy)
            InterfaceCycle.Finish(openPhone: true);
    }
}

// 攔截王爾德升級介面開啟；流程與意見箱相同。
[HarmonyPatch(typeof(WildUIManager), "OpenUI")]
internal static class WildeOpenPatch
{
    // Prefix 先放行原生方法，不在升級介面建立前同步隱藏機器視窗。
    private static bool Prefix(bool debug) { return true; }

    // 原生 OpenUI 完成建立介面後，排程到目前影格呈現完再關閉其他視窗。
    private static void Postfix()
    {
        // 延後工作只在升級介面使用；意見箱維持即時流程。
        InterfaceCycle.ScheduleBeginAfterFrame();
    }
}

// 攔截王爾德升級介面關閉；恢復機器視窗，但不重開電話。
[HarmonyPatch(typeof(WildUIManager), "CloseUI")]
internal static class WildeClosePatch
{
    // Postfix 在遊戲原生升級介面關閉完成後執行。
    private static void Postfix()
    {
        // false 表示升級介面關閉後電話保持關閉。
        InterfaceCycle.Finish(openPhone: false);
    }
}

// 王爾德升級介面的右上角 X 直接隱藏 panel，會繞過 CloseUI。
[HarmonyPatch(typeof(WildUIManager), "OnCloseButtonClicked")]
internal static class WildeCloseButtonPatch
{
    // 按鈕處理完成後，以共用流程恢復機器視窗；不開電話。
    private static void Postfix()
    {
        InterfaceCycle.Finish(openPhone: false);
    }
}

// 攔截網路版王爾德升級介面開啟；共用相同的開啟流程。
[HarmonyPatch(typeof(WildNetworkUI), "Open")]
internal static class WildeNetworkOpenPatch
{
    // Prefix 放行原生網路版升級介面開啟。
    private static bool Prefix(bool debug) { return true; }

    // 原生建置完成後再排程機器視窗處理。
    private static void Postfix()
    {
        // 網路版王爾德介面與傳統升級介面採相同時序。
        InterfaceCycle.ScheduleBeginAfterFrame();
    }
}

// 攔截網路版王爾德升級介面關閉；不重開電話。
[HarmonyPatch(typeof(WildNetworkUI), "Close")]
internal static class WildeNetworkClosePatch
{
    // Postfix 在遊戲原生網路版升級介面關閉完成後執行。
    private static void Postfix()
    {
        // false 表示升級介面關閉後電話保持關閉。
        InterfaceCycle.Finish(openPhone: false);
    }
}

// 網路版王爾德視窗可由 CustomUIWindow 的 X 關閉，該路徑呼叫 OnWindowClosed。
[HarmonyPatch(typeof(WildNetworkUI), "OnWindowClosed")]
internal static class WildeNetworkWindowClosePatch
{
    // 關閉回呼完成後恢復機器視窗；電話保持關閉。
    private static void Postfix()
    {
        InterfaceCycle.Finish(openPhone: false);
    }
}
