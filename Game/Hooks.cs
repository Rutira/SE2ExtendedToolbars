using System.Collections.Immutable;
using System.Reflection;
using HarmonyLib;
using Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers;
using Keen.Game2.Client.UI.Menu.Options.Controls;
using Keen.Game2.Client.UI.HUD.Toolbar;
using Keen.Game2.Client.UI.HUD.Toolbar.ToolbarState;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Player;
using Keen.Game2.Simulation.GameSystems.Toolbars;
using Keen.Game2.Simulation.WorldObjects.Shared.Toolbar;
using Keen.VRage.Core;
using Keen.VRage.Core.Input;
using Keen.VRage.Input;
using Keen.VRage.Input.EngineComponents;
using Keen.VRage.Input.Definitions;
using Keen.VRage.Library.Collections.Readers;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2ExtendedToolbars.Game;

[FeatureDeclarations]
internal static class Hooks
{
    private static readonly List<WeakReference<ToolbarInputHandlerComponent>> ToolbarHandlers = new();
    private static readonly List<WeakReference<ControlCustomizationViewModel>> PendingControlMappings = new();
    private static readonly HashSet<ToolbarPerPlayerData> ServerToolbarData = new();
    private static readonly HashSet<StringId> WheelToolbarActions = new();
    private static readonly HashSet<StringId> AdjacentPageActions = new();
    private static readonly HashSet<StringId> AdjacentTileActions = new();
    private static readonly HashSet<StringId> AdjacentVariantActions = new();
    private static readonly Dictionary<StringId, int> ToolbarSelectionActions = new();
    private static readonly PropertyInfo? DefaultInputControlsProperty = typeof(InputActionDefinition).GetProperty("DefaultInputControls", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly FieldInfo? ToolbarPlayerDataField = typeof(PlayerToolbarStateSessionComponent).GetField("_data", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? ToolbarScreenStateHandlerField = typeof(ToolbarScreenViewModel).GetField("_toolbarStateHandler", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? ServerIdentitiesField = typeof(PlayerToolbarServerSessionComponent).GetField("_identities", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? ServerPlayerDataField = typeof(PlayerToolbarServerSessionComponent).GetField("_perPlayerData", BindingFlags.Instance | BindingFlags.NonPublic);
    private static FieldInfo? ToolbarStateField;
    private static FieldInfo? HandlerDefinitionField;
    private static InputDeviceManager? _inputDevices;
    private static bool _inputHookInstalled;
    private static bool _toolbarBindingsConfigured;
    private static bool _suppressAdjacentAction;
    private static bool _suppressAdjacentTileAction;
    private static bool _shiftVariantInvoked;
    private static bool _controlHeld;
    private static bool _shiftHeld;
    private static float _shiftWheelValue;
    private static bool _loggedMissingToolbar;
    private static bool _loggedWaitingForInput;

    public static Feature Main = null!;
    public static Feature SettingsView = null!;

    public static void Declare()
    {
        Main = Feature.Define("ExtendedToolbars", f =>
        {
            ToolbarStateField = f.NeedField(
                "Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers.ToolbarInputHandlerComponent",
                "_toolbar");
            HandlerDefinitionField = f.NeedField(
                "Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers.ToolbarInputHandlerComponent",
                "_definition");
            f.NeedField("Keen.Game2.Client.UI.HUD.Toolbar.ToolbarState.PlayerToolbarStateSessionComponent", "_data");
            f.NeedField("Keen.Game2.Simulation.GameSystems.Toolbars.PlayerToolbarServerSessionComponent", "_identities");
            f.NeedField("Keen.Game2.Simulation.GameSystems.Toolbars.PlayerToolbarServerSessionComponent", "_perPlayerData");
            f.NeedProperty("Keen.VRage.Input.InputActionDefinition", "DefaultInputControls");
            f.Postfix(
                "Keen.Game2.Client.GameSystems.PlayerControl.PlayerInput.InputHandlers.ToolbarInputHandlerComponent",
                "Init",
                typeof(Hooks),
                nameof(ToolbarInitPostfix));
            f.Postfix(
                "Keen.Game2.Simulation.GameSystems.Toolbars.PlayerToolbarServerSessionComponent",
                "Init",
                typeof(Hooks),
                nameof(ToolbarServerInitPostfix));
            f.Postfix(
                "Keen.Game2.Simulation.GameSystems.Toolbars.DefaultToolbarDefinition",
                "ResetToolbar",
                typeof(Hooks),
                nameof(ToolbarResetPostfix));
            f.Postfix(
                "Keen.Game2.Client.UI.HUD.Toolbar.ToolbarState.PlayerToolbarStateSessionComponent",
                "SyncTiles",
                typeof(Hooks),
                nameof(SyncTilesPostfix));
            f.Prefix(
                "Keen.Game2.Client.UI.HUD.Toolbar.ToolbarScreenViewModel",
                "OnToolbarSelectionChanged",
                typeof(Hooks),
                nameof(ToolbarSelectionChangedPrefix));
            f.Postfix(
                "Keen.VRage.Input.EngineComponents.ControlCustomizationViewModel",
                "SetMapping",
                typeof(Hooks),
                nameof(ControlMappingPostfix));
            f.Prefix("Keen.VRage.Input.InputContext", "Dispatch", typeof(Hooks), nameof(DispatchPrefix));
        });
        SettingsView = Feature.Define("Toolbar page settings", f =>
        {
            f.Postfix(
                "Keen.Game2.Client.UI.Menu.Options.GUIView",
                "InitializeComponent",
                typeof(ToolbarSettingsView),
                nameof(ToolbarSettingsView.AddTo),
                new[] { typeof(bool) });
            f.Postfix(
                "Keen.Game2.Client.UI.Menu.Options.GUIView",
                ".ctor",
                typeof(ToolbarSettingsView),
                nameof(ToolbarSettingsView.AddTo));
            f.Postfix(
                "Keen.Game2.Client.UI.Menu.Options.OptionsScreen",
                "PART_TabControl_OnSelectionChanged",
                typeof(ToolbarSettingsView),
                nameof(ToolbarSettingsView.AddToSelectedOptionsView));
            f.Prefix(
                "Keen.Game2.Client.UI.Menu.Options.Controls.InputCategoryViewModel",
                ".ctor",
                typeof(Hooks),
                nameof(InputCategoryEntriesPrefix));
        });
    }

    private static void ToolbarInitPostfix(object __instance)
    {
        if (__instance is not ToolbarInputHandlerComponent handler)
            return;

        if (!ToolbarHandlers.Any(entry => entry.TryGetTarget(out var existing) && ReferenceEquals(existing, handler)))
            ToolbarHandlers.Add(new WeakReference<ToolbarInputHandlerComponent>(handler));

        if (HandlerDefinitionField?.GetValue(__instance) is ToolbarInputHandlerDefinition definition)
        {
            foreach (var toolbar in definition.Toolbars)
                ConfigureToolbarBindings(toolbar.Toolbar);
        }

        if (ToolbarStateField?.GetValue(__instance) is PlayerToolbarStateSessionComponent state)
            ApplyPageLimit(state);

        Log.Write("Toolbar input handler discovered.");
    }

    private static void ToolbarServerInitPostfix(object __instance)
    {
        if (ServerIdentitiesField?.GetValue(__instance) is not IdentitiesSessionComponent identities
            || ServerPlayerDataField?.GetValue(__instance) is not IPerPlayerData playerData)
        {
            Log.Write("Toolbar pages could not be extended: server player data is unavailable.");
            return;
        }

        ServerToolbarData.Clear();
        foreach (var identity in identities.GetPlayerIdentityIds())
        {
            ToolbarPerPlayerData data = playerData.GetPerPlayerData<ToolbarPerPlayerData>(identity);
            ServerToolbarData.Add(data);
            EnsureMaximumPageRows(data);
        }

        Log.Write($"Toolbar storage prepared for up to {ToolbarSettings.MaximumPageCount} pages.");
    }

    private static void ToolbarResetPostfix(ToolbarPerPlayerData toolbarData)
    {
        if (ServerToolbarData.Contains(toolbarData))
            EnsureMaximumPageRows(toolbarData);
    }

    private static void EnsureMaximumPageRows(ToolbarPerPlayerData toolbarData)
    {
        while (toolbarData.ToolbarTiles.Count < ToolbarSettings.MaximumPageCount)
        {
            var row = new System.Collections.ObjectModel.ObservableCollection<ToolbarTile?>();
            for (int tile = 0; tile < 10; tile++)
                row.Add(null);
            toolbarData.ToolbarTiles.Add(row);
        }

        foreach (var row in toolbarData.ToolbarTiles)
            while (row.Count < 10)
                row.Add(null);
    }

    private static void SyncTilesPostfix(object __instance)
    {
        if (__instance is PlayerToolbarStateSessionComponent state)
            ApplyPageLimit(state);
    }

    private static void ToolbarSelectionChangedPrefix(object __instance, object? __0)
    {
        if (__0 is not null
            || __instance is not ToolbarScreenViewModel toolbarScreen
            || ToolbarScreenStateHandlerField?.GetValue(__instance) is not IToolbarStateHandler toolbarState)
            return;

        ToolbarSelection selection = toolbarState.Selection;
        if (toolbarScreen.GetCurrentSelection() != selection)
            toolbarScreen.SetSelection(selection);
    }

    private static void ApplyPageLimit(PlayerToolbarStateSessionComponent state)
    {
        if (ToolbarPlayerDataField?.GetValue(state) is not ToolbarPerPlayerData data)
            return;

        int visiblePages = Math.Min(ToolbarSettings.PageCount, data.ToolbarTiles.Count);
        if (visiblePages == 0)
            return;

        ToolbarSelection selection = state.Selection;
        if (selection.ToolbarIndexIndex < 0 || selection.ToolbarIndexIndex >= visiblePages)
        {
            int page = Math.Clamp(selection.ToolbarIndexIndex, 0, visiblePages - 1);
            int tileCount = data.ToolbarTiles[page].Count;
            int tile = tileCount == 0 ? 0 : Math.Clamp(selection.TileIndex, 0, tileCount - 1);
            state.Selection = new ToolbarSelection(page, tile);
        }

        state.Tiles.Clear();
        for (int page = 0; page < visiblePages; page++)
            state.Tiles.Add(data.ToolbarTiles[page]);
    }

    public static void RefreshVisibleToolbarPages()
    {
        var core = Singleton<VRageCore>.Instance;
        if (core is null)
        {
            Log.Write("Toolbar page count changed before the game engine was available.");
            return;
        }

        core.UpdateQueue.Enqueue(() => Main.Run(() =>
        {
            for (int i = ToolbarHandlers.Count - 1; i >= 0; i--)
            {
                if (!ToolbarHandlers[i].TryGetTarget(out var handler))
                {
                    ToolbarHandlers.RemoveAt(i);
                    continue;
                }

                if (ToolbarStateField?.GetValue(handler) is PlayerToolbarStateSessionComponent state)
                    ApplyPageLimit(state);
            }
        }));
    }

    private static void AddWheelAction(InputActionDefinition? action)
    {
        if (action is not null)
            WheelToolbarActions.Add(action.Name);
    }

    private static void ProcessInput(InputDeviceManager devices)
    {
        if (!Main.On)
        {
            Shutdown();
            return;
        }

        _suppressAdjacentAction = false;
        _suppressAdjacentTileAction = false;
        _shiftVariantInvoked = false;
        _controlHeld = false;
        _shiftHeld = false;
        _shiftWheelValue = 0f;
        Main.Run(() =>
        {
            var mouse = devices.Mouse;
            if (mouse is null)
                return;

            _shiftWheelValue = mouse.GetAnalogState(MouseInputs.VerticalWheel);
            var keyboard = devices.Keyboard;
            _controlHeld = keyboard?.GetDigitalState(KeyboardInputs.Control) == true;
            _shiftHeld = keyboard?.GetDigitalState(KeyboardInputs.Shift) == true;

            if (_shiftWheelValue != 0f && _controlHeld && _shiftHeld)
            {
                _suppressAdjacentAction = true;
                _suppressAdjacentTileAction = true;
                _shiftVariantInvoked = true;
                SelectAdjacentPage(_shiftWheelValue);
            }
        });
    }

    private static void ConfigureToolbarBindings(ToolbarDefinition toolbar)
    {
        for (int i = 0; i < toolbar.SelectToolbar.Length; i++)
            ToolbarSelectionActions[toolbar.SelectToolbar[i].Name] = i;

        if (toolbar.SelectAdjacentTile is { } adjacentTile)
        {
            AdjacentTileActions.Add(adjacentTile.Name);
            AddWheelAction(adjacentTile);
            SetDefaultControls(adjacentTile, CreateWheelControl());
        }

        if (toolbar.SelectAdjacentVariant is { } adjacentVariant)
        {
            AdjacentVariantActions.Add(adjacentVariant.Name);
            AddWheelAction(adjacentVariant);
            SetDefaultControls(adjacentVariant, CreateWheelControl(KeyboardInputs.Shift));
        }

        if (toolbar.SelectToolbarAdjacent is { } adjacentPage)
        {
            AdjacentPageActions.Add(adjacentPage.Name);
            AddWheelAction(adjacentPage);
            var controls = new List<InputControl>
            {
                CreateWheelControl(KeyboardInputs.Control, KeyboardInputs.Shift)
            };
            InputControl legacyPageBinding = CreateWheelControl(KeyboardInputs.Control, KeyboardInputs.Alt);
            if (!HasDefaultControlConflict(adjacentPage, legacyPageBinding))
                controls.Add(legacyPageBinding);
            SetDefaultControls(adjacentPage, controls.ToArray());
        }
    }

    private static bool HasDefaultControlConflict(InputActionDefinition action, InputControl control)
    {
        foreach (InputActionDefinition otherAction in Singleton<DefinitionManager>.Instance.GetDefinitionsOfType<InputActionDefinition>())
        {
            if (ReferenceEquals(action, otherAction))
                continue;

            if (otherAction.DefaultInputControls.Any(existing => existing.IsEquivalentTo(control)))
                return true;
        }

        return false;
    }

    private static InputControl CreateWheelControl(params DigitalInput[] modifiers)
    {
        var wheel = new AnalogControl(MouseInputs.VerticalWheel);
        if (modifiers.Length == 0)
            return wheel;

        return new AnalogCompositeInputControl(wheel, modifiers.Select(modifier => (InputControl)new DigitalControl(modifier)));
    }

    private static void SetDefaultControls(InputActionDefinition action, params InputControl[] controls)
    {
        if (DefaultInputControlsProperty is null)
        {
            Log.Write($"Could not set default controls for {action.Name}: DefaultInputControls is unavailable.");
            return;
        }

        DefaultInputControlsProperty.SetValue(action, new ListReader<InputControl>(controls.ToList()));
    }

    private static void ConfigureToolbarBindings()
    {
        var manager = Singleton<DefinitionManager>.Instance;
        var definitions = manager.GetDefinitionsOfType<ToolbarDefinition>().ToArray();
        if (definitions.Length == 0)
            return;

        foreach (ToolbarDefinition definition in definitions)
            ConfigureToolbarBindings(definition);

        _toolbarBindingsConfigured = true;
        Log.Write($"Default toolbar input bindings configured for {definitions.Length} toolbar definitions.");
    }

    private static void ControlMappingPostfix(object __instance)
    {
        if (__instance is not ControlCustomizationViewModel viewModel)
            return;

        if (!_toolbarBindingsConfigured)
            ConfigureToolbarBindings();

        if (!_toolbarBindingsConfigured || (AdjacentVariantActions.Count == 0 && AdjacentPageActions.Count == 0))
        {
            if (!PendingControlMappings.Any(entry => entry.TryGetTarget(out var pending) && ReferenceEquals(pending, viewModel)))
                PendingControlMappings.Add(new WeakReference<ControlCustomizationViewModel>(viewModel));
            Log.Write("Control settings update queued until toolbar input definitions are loaded.");
            return;
        }

        SynchronizeControlMappings(viewModel);
    }

    private static void SynchronizeControlMappings(ControlCustomizationViewModel viewModel)
    {
        InputControl legacyVariantBinding = CreateWheelControl(KeyboardInputs.Control, KeyboardInputs.Shift);
        InputControl variantBinding = CreateWheelControl(KeyboardInputs.Shift);
        InputControl legacyPageBinding = CreateWheelControl(KeyboardInputs.Control, KeyboardInputs.Alt);
        InputControl pageBinding = CreateWheelControl(KeyboardInputs.Control, KeyboardInputs.Shift);
        int matchedEntries = 0;
        int updatedEntries = 0;
        foreach (ControlCustomizationViewModel.ActionControlEntry entry in viewModel.Actions)
        {
            if (AdjacentVariantActions.Contains(entry.Definition.Name))
            {
                matchedEntries++;
                if (!entry.IsModified)
                {
                    if (ApplyDefinitionControls(entry))
                        updatedEntries++;
                }
                else if (entry.PrimaryControl?.IsEquivalentTo(legacyVariantBinding) == true)
                {
                    entry.PrimaryControl = variantBinding;
                    if (entry.SecondaryControl?.IsEquivalentTo(variantBinding) == true)
                        entry.SecondaryControl = null;
                    updatedEntries++;
                }
                else if (entry.SecondaryControl?.IsEquivalentTo(legacyVariantBinding) == true)
                {
                    entry.SecondaryControl = variantBinding;
                    updatedEntries++;
                }
            }
            else if (AdjacentPageActions.Contains(entry.Definition.Name))
            {
                matchedEntries++;
                if (!entry.IsModified)
                {
                    if (ApplyDefinitionControls(entry))
                        updatedEntries++;
                }
                else if (entry.PrimaryControl?.IsEquivalentTo(legacyPageBinding) == true)
                {
                    entry.PrimaryControl = pageBinding;
                    if (entry.SecondaryControl is null && !HasDefaultControlConflict(entry.Definition, legacyPageBinding))
                        entry.SecondaryControl = legacyPageBinding;
                    updatedEntries++;
                }
            }
        }

        Log.Write($"Control settings synchronized for {updatedEntries} of {matchedEntries} toolbar actions.");
    }

    private static void InputCategoryEntriesPrefix(ref ImmutableArray<ControlCustomizationViewModel.ActionControlEntry> __1)
    {
        if (__1.IsDefaultOrEmpty)
            return;

        List<ControlCustomizationViewModel.ActionControlEntry> entries = __1.ToList();
        List<int> selectionPositions = new();
        for (int i = 0; i < entries.Count; i++)
        {
            if (ToolbarSelectionActions.ContainsKey(entries[i].Definition.Name))
                selectionPositions.Add(i);
        }

        if (selectionPositions.Count > 1)
        {
            var orderedSelections = selectionPositions
                .Select(position => entries[position])
                .OrderBy(entry => ToolbarSelectionActions[entry.Definition.Name] == 9
                    ? -1
                    : ToolbarSelectionActions[entry.Definition.Name])
                .ToArray();

            for (int i = 0; i < selectionPositions.Count; i++)
                entries[selectionPositions[i]] = orderedSelections[i];
        }

        int pagePosition = entries.FindIndex(entry => AdjacentPageActions.Contains(entry.Definition.Name));
        int variantPosition = entries.FindIndex(entry => AdjacentVariantActions.Contains(entry.Definition.Name));
        if (pagePosition >= 0 && variantPosition >= 0 && pagePosition != variantPosition + 1)
        {
            ControlCustomizationViewModel.ActionControlEntry pageAction = entries[pagePosition];
            entries.RemoveAt(pagePosition);
            variantPosition = entries.FindIndex(entry => AdjacentVariantActions.Contains(entry.Definition.Name));
            entries.Insert(variantPosition + 1, pageAction);
        }

        __1 = entries.ToImmutableArray();
    }

    private static void ApplyPendingControlMappings()
    {
        if (!_toolbarBindingsConfigured || (AdjacentVariantActions.Count == 0 && AdjacentPageActions.Count == 0))
            return;

        for (int i = PendingControlMappings.Count - 1; i >= 0; i--)
        {
            if (!PendingControlMappings[i].TryGetTarget(out var viewModel))
            {
                PendingControlMappings.RemoveAt(i);
                continue;
            }

            SynchronizeControlMappings(viewModel);
            PendingControlMappings.RemoveAt(i);
        }
    }

    private static bool ApplyDefinitionControls(ControlCustomizationViewModel.ActionControlEntry entry)
    {
        ListReader<InputControl> controls = entry.Definition.DefaultInputControls;
        InputControl? primary = controls.Count > 0 ? controls[0] : null;
        InputControl? secondary = controls.Count > 1 ? controls[1] : null;
        bool primaryChanged = !ControlsEquivalent(entry.PrimaryControl, primary);
        bool secondaryChanged = !ControlsEquivalent(entry.SecondaryControl, secondary);

        if (primaryChanged)
            entry.PrimaryControl = primary;
        if (secondaryChanged)
            entry.SecondaryControl = secondary;

        return primaryChanged || secondaryChanged;
    }

    private static bool ControlsEquivalent(InputControl? left, InputControl? right)
    {
        if (left is null || right is null)
            return left is null && right is null;

        return left.IsEquivalentTo(right);
    }

    private static void SelectAdjacentPage(float wheel)
    {
        for (int i = ToolbarHandlers.Count - 1; i >= 0; i--)
        {
            if (!ToolbarHandlers[i].TryGetTarget(out var handler))
            {
                ToolbarHandlers.RemoveAt(i);
                continue;
            }

            if (!handler.IsToolbarActive
                || ToolbarStateField?.GetValue(handler) is not IToolbarStateHandler state
                || state.Tiles.Count < 2)
                continue;

            ToolbarSelection current = state.Selection;
            int pageCount = state.Tiles.Count;
            int currentPage = current.ToolbarIndexIndex;
            if (currentPage < 0 || currentPage >= pageCount)
                currentPage = wheel > 0f ? pageCount - 1 : 0;

            int direction = wheel > 0f ? 1 : -1;
            int targetPage = (currentPage + direction + pageCount) % pageCount;
            if (state.Tiles[targetPage].Count == 0)
                continue;

            int tile = Math.Clamp(current.TileIndex, 0, state.Tiles[targetPage].Count - 1);
            state.Selection = new ToolbarSelection(targetPage, tile);
            Log.Write($"Toolbar page selected: {targetPage + 1} (slots {targetPage * 10 + 1}-{targetPage * 10 + 10}).");
            return;
        }

        if (!_loggedMissingToolbar)
        {
            Log.Write("Toolbar page action fired, but no active toolbar with two visible pages was available.");
            _loggedMissingToolbar = true;
        }
    }

    private static void SelectAdjacentTile(float wheel)
    {
        for (int i = ToolbarHandlers.Count - 1; i >= 0; i--)
        {
            if (!ToolbarHandlers[i].TryGetTarget(out var handler))
            {
                ToolbarHandlers.RemoveAt(i);
                continue;
            }

            if (!handler.IsToolbarActive
                || ToolbarStateField?.GetValue(handler) is not IToolbarStateHandler state)
                continue;

            ToolbarSelection current = state.Selection;
            int page = current.ToolbarIndexIndex;
            if (page < 0 || page >= state.Tiles.Count)
                continue;

            int tileCount = state.Tiles[page].Count;
            if (tileCount == 0)
                return;

            int currentTile = Math.Clamp(current.TileIndex, 0, tileCount - 1);
            int direction = wheel > 0f ? -1 : 1;
            int targetTile = (currentTile + direction + tileCount) % tileCount;
            state.Selection = new ToolbarSelection(page, targetTile);
            Log.Write($"Toolbar tile selected: page {page + 1}, slot {page * 10 + targetTile + 1}.");
            return;
        }
    }

    public static void Shutdown()
    {
        if (_inputHookInstalled && _inputDevices is not null)
            _inputDevices.OnBeforeProcessInput -= ProcessInput;

        _inputDevices = null;
        _inputHookInstalled = false;
        _suppressAdjacentAction = false;
        _suppressAdjacentTileAction = false;
        _shiftVariantInvoked = false;
        _controlHeld = false;
        _shiftHeld = false;
        _shiftWheelValue = 0f;
        _loggedMissingToolbar = false;
        ToolbarHandlers.Clear();
        WheelToolbarActions.Clear();
        AdjacentPageActions.Clear();
        AdjacentTileActions.Clear();
        AdjacentVariantActions.Clear();
        ToolbarSelectionActions.Clear();
        ServerToolbarData.Clear();
        PendingControlMappings.Clear();
        _toolbarBindingsConfigured = false;
    }

    private static bool DispatchPrefix(InputContext __instance, InputActionDefinition action, ControlActivation activation)
    {
        if (activation != ControlActivation.Start || _shiftWheelValue == 0f)
            return true;

        if (_controlHeld && _shiftHeld && WheelToolbarActions.Contains(action.Name))
            return false;

        if (AdjacentPageActions.Contains(action.Name))
        {
            _suppressAdjacentAction = true;
            SelectAdjacentPage(_shiftWheelValue);
            return false;
        }

        if (_suppressAdjacentAction && WheelToolbarActions.Contains(action.Name))
            return false;

        if (AdjacentVariantActions.Contains(action.Name))
        {
            if (_shiftVariantInvoked)
                return false;

            _shiftVariantInvoked = true;
            return true;
        }

        if (!AdjacentTileActions.Contains(action.Name))
            return true;

        if (_suppressAdjacentTileAction || _shiftVariantInvoked)
            return false;

        _suppressAdjacentTileAction = true;
        SelectAdjacentTile(_shiftWheelValue);
        return false;
    }

    public static void Tick() => Main.Run(() =>
    {
        if (!_toolbarBindingsConfigured)
            ConfigureToolbarBindings();
        ApplyPendingControlMappings();

        if (_inputHookInstalled || Sessions.Client is null)
            return;

        var inputEngine = Singleton<VRageCore>.Instance?.Engine?.TryGet<InputEngineComponent>();
        if (inputEngine is null)
        {
            if (!_loggedWaitingForInput)
            {
                Log.Write("Input engine not available yet; will retry after session initialization.");
                _loggedWaitingForInput = true;
            }
            return;
        }

        _inputDevices = inputEngine.DeviceManager;
        _inputDevices.OnBeforeProcessInput += ProcessInput;
        _inputHookInstalled = true;
        Log.Write("Raw input listener installed.");
    });
}
