using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Connects held and equipped vanilla boosters to machine-window clicks.</summary>
public sealed class TurboBoosterConvenienceMod : IMod
{
    private Harmony harmony;

    public void Init(ModManifest manifest)
    {
        TurboBoosterWindowInput.SetLog(new ModLog(manifest));
        TurboBoosterWindowInput.Configure(ModHelper.GetConfig(manifest.ID));
        harmony = new Harmony("turbo_booster_convenience");
        harmony.PatchAll(typeof(TurboBoosterConvenienceMod).Assembly);
        TurboBoosterWindowInput.Log("Loaded v1.4.0. Drag-to-window and equipped-click inputs are independently configurable.");
    }

    public void OnEnable() { }

    public void OnDisable()
    {
        if (harmony != null)
            harmony.UnpatchAll("turbo_booster_convenience");
    }
}

/// <summary>Handles the game's actual Unity drag-end event over a machine window.</summary>
[HarmonyPatch(typeof(TreeNodeRender), "OnEndDrag")]
internal static class TurboBoosterEndDragPatch
{
    private static void Prefix(PointerEventData eventData)
    {
        try
        {
            if (!TurboBoosterWindowInput.DragToInterfaceEnabled || eventData == null ||
                eventData.button != PointerEventData.InputButton.Left)
                return;

            ItemMouseDragHandler dragHandler = ItemMouseDragHandler.current;
            GameItem booster = dragHandler != null ? dragHandler.GetCurrentItem() : null;
            if (booster == null || !MachineTurboBoosterAdv.IsTurboBooster(booster))
                return;

            Vector2 pointer = eventData.position;
            PixelWindow window = TurboBoosterWindowInput.FindTopmostWindow(pointer);
            TurboBoosterWindowInput.TryBoost(booster, window, pointer, "dragged");
        }
        catch (Exception exception)
        {
            Debug.LogError("[Turbo Booster Convenience] Drag-release handling failed: " + exception);
        }
    }
}

/// <summary>Handles clicks delivered to the game's machine-window UI event receiver.</summary>
[HarmonyPatch(typeof(TreeNodeRender), "OnPointerClick")]
internal static class TurboBoosterWindowClickPatch
{
    private static void Postfix(TreeNodeRender __instance, PointerEventData eventData)
    {
        try
        {
            if (!TurboBoosterWindowInput.EquippedClickToInterfaceEnabled || __instance == null ||
                eventData == null || eventData.button != PointerEventData.InputButton.Left)
                return;

            GameItem booster = TurboBoosterWindowInput.GetEquippedBooster();
            if (booster == null)
                return;

            Component receiver = __instance as Component;
            if (receiver == null)
                return;

            PixelWindow window = TurboBoosterWindowInput.FindWindowFromHierarchy(receiver.transform);
            TurboBoosterWindowInput.TryBoost(booster, window, eventData.position, "equipped");
        }
        catch (Exception exception)
        {
            Debug.LogError("[Turbo Booster Convenience] Window-click handling failed: " + exception);
        }
    }
}

/// <summary>
/// Extends the game's existing held-item tooltip update so a machine window
/// behaves like the matching machine target in the original world view.
/// </summary>
[HarmonyPatch(typeof(ItemTooltipHandler), "OnEventUpdate")]
internal static class TurboBoosterTargetTooltipPatch
{
    private static bool errorLogged;
    private static int cachedFrame = -1;
    private static bool cachedFrameHandled;
    private static RichText cachedTooltip;
    private static OverlayHandler cachedOverlay;
    private static Vector2 cachedPointer;
    private static Vector2 cachedTranslation;
    private static int cachedDuration;

    private static void Postfix(ItemTooltipHandler __instance)
    {
        TryShowTooltip(__instance);
    }

    internal static void TryShowTooltip(ItemTooltipHandler tooltipHandler)
    {
        // ItemTooltipHandler and ItemSelectHandler can both update in one
        // frame. Reuse the same target and tooltip so their vanilla hide/show
        // calls do not erase the hint or trigger duplicate raycasts.
        if (cachedFrame == Time.frameCount)
        {
            ShowCachedTooltip();
            return;
        }

        cachedFrame = Time.frameCount;
        cachedFrameHandled = false;
        cachedTooltip = null;
        cachedOverlay = null;

        try
        {
            string source;
            GameItem booster = TurboBoosterWindowInput.GetActiveBooster(out source);
            if (booster == null)
                return;

            cachedPointer = Input.mousePosition;
            PixelWindow window = TurboBoosterWindowInput.FindTopmostWindow(cachedPointer);
            if (window == null)
                return;

            // Let the game's normal inventory-item tooltip win when an item is
            // under the pointer. Equipped use stays on blank window space, but
            // a dragged booster intentionally targets the machine UI itself;
            // its scroll and pointer handlers must not hide the drag tooltip.
            if (RenderHandler.RaycastElement<GameItem>(cachedPointer, null) != null ||
                (source != "dragged" &&
                 TurboBoosterWindowInput.PointerHitsWindowControl(window, cachedPointer)))
                return;

            GameItem machine = TurboBoosterWindowInput.FindMachineWindowOwner(window);
            if (machine == null)
                return;

            cachedTooltip = BuildVanillaTargetTooltip(booster, machine, source);
            cachedOverlay = OverlayHandler.current;
            if (cachedTooltip == null || cachedOverlay == null)
            {
                cachedTooltip = null;
                cachedOverlay = null;
                return;
            }

            ItemSelectHandler selection = ItemSelectHandler.current;
            // The game positions these two native modes differently. Use the
            // drag tooltip handler for a dragged item and the equip cursor's
            // offset for the equipped target-selection tooltip.
            cachedTranslation = source == "dragged"
                ? tooltipHandler != null
                    ? tooltipHandler.tooltipTranslation
                    : selection != null ? selection.tooltipTranslation : Vector2.zero
                : selection != null
                    ? selection.tooltipTranslation
                    : tooltipHandler != null ? tooltipHandler.tooltipTranslation : Vector2.zero;
            cachedDuration = source == "dragged"
                ? 60
                : machine.IsGameItemType("MACHINE") ? 72 : 60;
            cachedFrameHandled = true;
            ShowCachedTooltip();
        }
        catch (Exception exception)
        {
            // This update hook runs as part of the game's regular tooltip
            // refresh. Report an unexpected failure only once, not every frame.
            if (!errorLogged)
            {
                errorLogged = true;
                Debug.LogError("[Turbo Booster Convenience] Tooltip handling failed: " + exception);
            }
            cachedFrameHandled = false;
            cachedTooltip = null;
            cachedOverlay = null;
        }
    }

    private static void ShowCachedTooltip()
    {
        if (cachedFrameHandled && cachedTooltip != null && cachedOverlay != null)
            cachedOverlay.ShowTooltip(cachedPointer, cachedTranslation, cachedTooltip, cachedDuration);
    }

    private static RichText BuildVanillaTargetTooltip(GameItem booster, GameItem machine, string source)
    {
        RichTextBuilder builder = new RichTextBuilder(ItemTooltipHandler.BASE_TOOLTIP_CHAR_WIDTH);
        if (!MachineHelper.CanPower(machine))
        {
            string insufficientPower = LocHelper.GetLocalizedMechanicOrDefault(
                "mech_machinery_power_insufficient",
                "INSUFFICIENT ENERGY",
                new object[0]);
            builder.AddLine(
                machine.GetDisplayName(true) + " " + insufficientPower,
                true,
                RenderHandler.ColorPalette.Red,
                false,
                false,
                false,
                false,
                RenderHandler.ColorPalette.None,
                RenderHandler.ColorPalette.None,
                RenderHandler.ColorPalette.None);
            return builder.Build(-1);
        }

        ItemBehaviourManager behaviours = ItemBehaviourManager.current;
        if (behaviours == null)
            return null;

        RichTextBuilder targetTooltip = behaviours.TargetTooltip(booster, machine);
        if (targetTooltip != null)
            builder.Add(targetTooltip);

        if (booster == machine)
            return builder.Build(-1);

        string boosterName = booster.GetDisplayName(true);
        string machineName = machine.GetDisplayName(true);
        bool canTarget = booster.MayTarget(machine) && booster.CanTarget(machine);
        if (canTarget)
        {
            if (TooltipUseHelper.HasUseTooltip(booster, machine))
            {
                TooltipUseHelper.HandleUseTooltip(booster, machine, builder);
            }
            else
            {
                string prompt = LocHelper.GetLocalizedMechanic(
                    "mech_drag_use_on",
                    new object[]
                    {
                        "<b>" + boosterName + "</b>",
                        "<b><u>" + machineName + "</u></b>"
                    });
                RenderHandler.ColorPalette promptColor = source == "dragged"
                    ? RenderHandler.ColorPalette.Green
                    : RenderHandler.ColorPalette.None;
                builder.Add(
                    prompt,
                    promptColor,
                    "",
                    false,
                    false,
                    false,
                    false,
                    (RenderHandler.ColorPalette)(-1),
                    (RenderHandler.ColorPalette)(-1),
                    (RenderHandler.ColorPalette)(-1));
                AbilityItemHelper.CreateHoverTargetTooltip(builder, booster, machine);
            }
        }
        else
        {
            string prompt = LocHelper.GetLocalizedMechanic(
                "mech_drag_cant_use_on",
                new object[] { boosterName, machineName });
            builder.Add(
                prompt,
                (RenderHandler.ColorPalette)12472652,
                "",
                false,
                false,
                false,
                false,
                (RenderHandler.ColorPalette)(-1),
                (RenderHandler.ColorPalette)(-1),
                (RenderHandler.ColorPalette)(-1));
        }

        return builder.Build(-1);
    }
}

[HarmonyPatch(typeof(ItemSelectHandler), "OnEventUpdate")]
internal static class TurboBoosterSelectTooltipPatch
{
    private static void Postfix(ItemSelectHandler __instance)
    {
        TurboBoosterTargetTooltipPatch.TryShowTooltip(ItemTooltipHandler.current);
    }
}

/// <summary>Shares target lookup and the original booster action for both input paths.</summary>
internal static class TurboBoosterWindowInput
{
    private static ModLog log;
    private static ConfigEntry<bool> dragToInterface;
    private static ConfigEntry<bool> equippedClickToInterface;
    private static int lastAttemptFrame = -1;
    private static int lastAttemptWindowId;
    private static string lastAttemptSource;

    internal static bool DragToInterfaceEnabled
    {
        get { return dragToInterface == null || dragToInterface.Value; }
    }

    internal static bool EquippedClickToInterfaceEnabled
    {
        get { return equippedClickToInterface == null || equippedClickToInterface.Value; }
    }

    internal static void SetLog(ModLog value)
    {
        log = value;
    }

    internal static void Log(string message)
    {
        if (log != null)
            log.Log(message);
    }

    internal static void Configure(ModConfig config)
    {
        if (config == null)
            return;

        dragToInterface = config.Define(
            "drag_to_interface",
            true,
            "加速器使用方式 | Booster input methods",
            () => "拖曳加速器到機器介面 | Drag booster onto machine window",
            tooltip: () => "允許將背包中的渦輪加速器拖曳到機器介面加速。 | Allow dragging a turbo booster onto a machine window to boost it.");

        equippedClickToInterface = config.Define(
            "equipped_click_to_interface",
            true,
            "加速器使用方式 | Booster input methods",
            () => "裝備後點擊機器介面 | Click machine window while equipped",
            tooltip: () => "裝備渦輪加速器後，左鍵點擊機器介面空白處加速。 | While a turbo booster is equipped, left-click a blank area of a machine window to boost it.");
    }

    internal static GameItem GetActiveBooster(out string source)
    {
        source = "none";

        GameItem dragged = GetDraggedBooster();
        if (DragToInterfaceEnabled && dragged != null)
        {
            source = "dragged";
            return dragged;
        }

        GameItem equipped = GetEquippedBooster();
        if (EquippedClickToInterfaceEnabled && equipped != null)
        {
            source = "equipped";
            return equipped;
        }

        return null;
    }

    internal static GameItem GetDraggedBooster()
    {
        ItemMouseDragHandler dragHandler = ItemMouseDragHandler.current;
        GameItem dragged = dragHandler != null ? dragHandler.GetCurrentItem() : null;
        return dragged != null && MachineTurboBoosterAdv.IsTurboBooster(dragged) ? dragged : null;
    }

    internal static GameItem GetEquippedBooster()
    {
        ItemSelectHandler selectHandler = ItemSelectHandler.current;
        GameItem equipped = selectHandler != null ? selectHandler.GetEquippedItem() : null;
        return equipped != null && MachineTurboBoosterAdv.IsTurboBooster(equipped) ? equipped : null;
    }

    internal static void TryBoost(GameItem booster, PixelWindow window, Vector2 pointer, string source)
    {
        if (booster == null || !MachineTurboBoosterAdv.IsTurboBooster(booster))
            return;

        if ((source == "dragged" && !DragToInterfaceEnabled) ||
            (source == "equipped" && !EquippedClickToInterfaceEnabled))
            return;

        int windowId = window != null && window.rectTransform != null
            ? window.rectTransform.GetInstanceID()
            : 0;
        if (lastAttemptFrame == Time.frameCount && lastAttemptWindowId == windowId &&
            lastAttemptSource == source)
            return;

        lastAttemptFrame = Time.frameCount;
        lastAttemptWindowId = windowId;
        lastAttemptSource = source;

        if (window == null)
        {
            Log("Input detected; source=" + source + "; no visible machine window at pointer.");
            return;
        }

        GameItem itemAtPointer = RenderHandler.RaycastElement<GameItem>(pointer, null);
        if (itemAtPointer != null)
        {
            Log("Input detected; source=" + source + "; window=" + GetWindowName(window) +
                "; skipped because the pointer is over an item.");
            return;
        }

        // A deliberate item drop can land on a scrollable or otherwise
        // interactive area inside the machine window. Do not reject that
        // drag just because the UI node also handles pointer events.
        if (source != "dragged" && ClickHitsWindowControl(window, pointer))
        {
            Log("Input detected; source=" + source + "; window=" + GetWindowName(window) +
                "; skipped to preserve a window control.");
            return;
        }

        GameItem machine = FindWindowMachine(window);
        if (machine == null)
        {
            Log("Input detected; source=" + source + "; window=" + GetWindowName(window) +
                "; could not resolve one eligible machine from the window owner.");
            return;
        }

        // A direct BoostMachine call only runs the machine-side cycle callbacks.
        // Check the vanilla machine and item-target gates first so an invalid
        // target never enters the booster-use callbacks.
        if (!MachineTurboBoosterAdv.CanBoostNow(machine))
        {
            Log("Input detected; source=" + source + "; target=" + GetItemName(machine) +
                "; rejected by vanilla CanBoostNow; booster action was not run.");
            return;
        }

        // CanBoostNow checks Current Converter and Hypertech power rules, but
        // it does not cover an ordinary machine battery. Reuse the game's
        // standard power predicate before entering the consuming target route.
        if (!MachineHelper.CanPower(machine))
        {
            Log("Input detected; source=" + source + "; target=" + GetItemName(machine) +
                "; rejected by vanilla MachineHelper.CanPower; machine power is unavailable or insufficient; " +
                "booster action was not run.");
            return;
        }

        // CanBoostNow does not check whether a progress-based machine currently
        // has a cycle to advance.
        // The vanilla target callbacks can still play the use sound and consume
        // the booster when the machine is idle, so reject completed progress
        // before entering that route.
        bool tracksProgress = machine.IsTag(MachineProgressHelper.PROGRESS_TYPE_MACHINE_TAG);
        ValueTuple<int, int> progressBefore = default(ValueTuple<int, int>);
        if (tracksProgress)
        {
            progressBefore = MachineProgressHelper.GetProgress(machine);
            string machineState = machine.GetTagReadonly(MachineProgressHelper.MACHINE_STATE_TAG).GetString();
            if (machineState != MachineProgressHelper.STATE_WORKING ||
                MachineProgressHelper.IsProgressTypeMachineFinished(machine))
            {
                Log("Input detected; source=" + source + "; target=" + GetItemName(machine) +
                    "; rejected because the machine is not actively processing (state=" + machineState +
                    ", current=" +
                    progressBefore.Item1 + ", target=" + progressBefore.Item2 +
                    "); booster action was not run.");
                return;
            }
        }

        if (!booster.MayTarget(machine))
        {
            Log("Input detected; source=" + source + "; target=" + GetItemName(machine) +
                "; rejected by vanilla MayTarget; booster action was not run.");
            return;
        }

        if (!booster.CanTarget(machine))
        {
            Log("Input detected; source=" + source + "; target=" + GetItemName(machine) +
                "; rejected by vanilla CanTarget; booster action was not run.");
            return;
        }

        ItemBehaviourManager targetBehaviours = ItemBehaviourManager.current;
        if (targetBehaviours == null)
        {
            Log("Input detected; source=" + source + "; target=" + GetItemName(machine) +
                "; ItemBehaviourManager is unavailable, so the vanilla target action was not run.");
            return;
        }

        // Mirror the native ItemSelectHandler target route. GameItem.Target runs
        // the booster callbacks, vanilla use sound and inventory-state refresh.
        targetBehaviours.Target(booster, machine);
        booster.Target(machine);
        if (tracksProgress)
        {
            ValueTuple<int, int> progressAfter = MachineProgressHelper.GetProgress(machine);
            Log("Vanilla booster target action invoked for " + GetItemName(machine) +
                "; progress=" + progressBefore.Item1 + "/" + progressBefore.Item2 +
                " -> " + progressAfter.Item1 + "/" + progressAfter.Item2 +
                "; source=" + source + ".");
        }
        else
        {
            Log("Vanilla booster target action invoked for " + GetItemName(machine) +
                "; CanBoostNow, MayTarget and CanTarget passed; source=" + source + ".");
        }
    }

    internal static PixelWindow FindTopmostWindow(Vector2 pointer)
    {
        WindowsHandler handler = WindowsHandler.current;
        if (handler == null || handler.visibleWindows == null)
            return null;

        EventSystem eventSystem = EventSystem.current;
        if (eventSystem != null)
        {
            PointerEventData eventData = new PointerEventData(eventSystem);
            eventData.position = pointer;
            List<RaycastResult> hits = new List<RaycastResult>(16);
            eventSystem.RaycastAll(eventData, hits);

            foreach (RaycastResult hit in hits)
            {
                if (hit.gameObject == null)
                    continue;

                PixelWindow match = FindWindowFromHierarchy(hit.gameObject.transform);
                if (match != null)
                    return match;
            }
        }

        PixelWindow best = null;
        int bestCanvasOrder = int.MinValue;
        int bestSibling = int.MinValue;
        foreach (PixelWindow window in handler.visibleWindows)
        {
            if (window == null || window.rectTransform == null)
                continue;

            RectTransform rect = window.rectTransform;
            Canvas canvas = rect.GetComponentInParent<Canvas>();
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
            if (!RectTransformUtility.RectangleContainsScreenPoint(rect, pointer, camera))
                continue;

            int canvasOrder = canvas != null ? canvas.sortingOrder : 0;
            int sibling = rect.GetSiblingIndex();
            if (best == null || canvasOrder > bestCanvasOrder ||
                (canvasOrder == bestCanvasOrder && sibling > bestSibling))
            {
                best = window;
                bestCanvasOrder = canvasOrder;
                bestSibling = sibling;
            }
        }

        return best;
    }

    internal static PixelWindow FindWindowFromHierarchy(Transform hitTransform)
    {
        WindowsHandler handler = WindowsHandler.current;
        if (handler == null || handler.visibleWindows == null || hitTransform == null)
            return null;

        PixelWindow best = null;
        int bestDepth = -1;
        foreach (PixelWindow window in handler.visibleWindows)
        {
            if (window == null || window.rectTransform == null)
                continue;

            Transform windowTransform = window.rectTransform;
            if (hitTransform != windowTransform && !hitTransform.IsChildOf(windowTransform))
                continue;

            int depth = 0;
            for (Transform current = windowTransform; current != null; current = current.parent)
                depth++;
            if (depth > bestDepth)
            {
                best = window;
                bestDepth = depth;
            }
        }

        return best;
    }

    private static bool ClickHitsWindowControl(PixelWindow window, Vector2 pointer)
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            return true;

        RectTransform root = window.rectTransform;
        PointerEventData eventData = new PointerEventData(eventSystem);
        eventData.position = pointer;
        List<RaycastResult> hits = new List<RaycastResult>(8);
        eventSystem.RaycastAll(eventData, hits);

        if (hits.Count == 0)
            return false;

        GameObject hitObject = hits[0].gameObject;
        if (hitObject == null)
            return true;

        Transform hitTransform = hitObject.transform;
        if (hitTransform != root && !hitTransform.IsChildOf(root))
            return true;

        for (Transform current = hitTransform; current != null; current = current.parent)
        {
            MonoBehaviour[] behaviours = current.GetComponents<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
            {
                MonoBehaviour behaviour = behaviours[i];
                if (behaviour is Selectable)
                    return true;

                // TreeNodeRender implements generic pointer/drag interfaces for all UI nodes.
                // Treating those interfaces as controls blocks clicks on ordinary window space.
                bool genericTreeNode = behaviour is TreeNodeRender;
                if (!genericTreeNode && (behaviour is IBeginDragHandler || behaviour is IDragHandler ||
                    behaviour is IEndDragHandler || behaviour is IDropHandler || behaviour is IScrollHandler ||
                    behaviour is IPointerClickHandler || behaviour is IPointerDownHandler || behaviour is IPointerUpHandler))
                    return true;
            }

            if (current == root)
                break;
        }

        return false;
    }

    internal static bool PointerHitsWindowControl(PixelWindow window, Vector2 pointer)
    {
        return ClickHitsWindowControl(window, pointer);
    }

    internal static GameItem FindMachineWindowOwner(PixelWindow window)
    {
        if (window == null || window.parentItems == null)
            return null;

        GameItem uniqueMachine = null;
        int machineCount = 0;
        foreach (GameItem item in window.parentItems)
        {
            if (item == null || !item.IsGameItemType("MACHINE"))
                continue;

            if (item.contentWindow == window)
                return item;

            uniqueMachine = item;
            machineCount++;
        }

        return machineCount == 1 ? uniqueMachine : null;
    }

    private static GameItem FindWindowMachine(PixelWindow window)
    {
        if (window == null || window.parentItems == null)
            return null;

        GameItem uniqueEligible = null;
        int eligibleCount = 0;
        foreach (GameItem item in window.parentItems)
        {
            if (item == null || !MachineTurboBoosterAdv.IsTurboBoostEligible(item))
                continue;

            if (item.contentWindow == window)
                return item;

            uniqueEligible = item;
            eligibleCount++;
        }

        return eligibleCount == 1 ? uniqueEligible : null;
    }

    private static string GetWindowName(PixelWindow window)
    {
        GameItem machine = FindWindowMachine(window);
        return machine != null ? GetItemName(machine) : "unresolved window";
    }

    private static string GetItemName(GameItem item)
    {
        return item != null ? item.GetDisplayName(true) : "unknown machine";
    }
}
