using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Keen.Game2.Client.UI.Library.Controls.ContentControls;
using Keen.VRage.Core;
using Keen.VRage.Library.Localization;
using Keen.VRage.Library.Utils;
using SE2Core;

namespace SE2ExtendedToolbars.Game;

internal static class ToolbarSettingsView
{
    private sealed record Texts(string Name, string Description);

    private static readonly IReadOnlyDictionary<string, Texts> LocalizedTexts = new Dictionary<string, Texts>(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new("Toolbar pages", "Sets how many building-toolbar pages can be selected. Valid values: 9–30."),
        ["cs"] = new("Počet stránek panelu nástrojů", "Nastaví počet stránek stavebního panelu. Povolené hodnoty: 9–30."),
        ["da"] = new("Antal værktøjslinjesider", "Angiver antallet af sider i byggepanelet. Tilladte værdier: 9–30."),
        ["de"] = new("Anzahl der Werkzeugleisten-Seiten", "Legt die Anzahl der Baumenü-Seiten fest. Zulässige Werte: 9–30."),
        ["es"] = new("Páginas de la barra de herramientas", "Establece cuántas páginas puede tener la barra de construcción. Valores permitidos: 9–30."),
        ["fi"] = new("Työkalupalkin sivujen määrä", "Määrittää rakennuspalkin sivujen määrän. Sallitut arvot: 9–30."),
        ["fr"] = new("Nombre de pages de la barre d’outils", "Définit le nombre de pages du panneau de construction. Valeurs autorisées : 9–30."),
        ["it"] = new("Numero di pagine della barra degli strumenti", "Imposta il numero di pagine della barra di costruzione. Valori consentiti: 9–30."),
        ["ja"] = new("ツールバーのページ数", "建築ツールバーで選択できるページ数を設定します。設定範囲: 9～30。"),
        ["ko"] = new("도구 모음 페이지 수", "건설 도구 모음에서 선택할 수 있는 페이지 수를 설정합니다. 허용 범위: 9~30."),
        ["nl"] = new("Aantal werkbalkpagina’s", "Stelt het aantal pagina’s van de bouwbalk in. Toegestane waarden: 9–30."),
        ["pl"] = new("Liczba stron paska narzędzi", "Ustawia liczbę stron paska budowania. Dozwolone wartości: 9–30."),
        ["pt-BR"] = new("Número de páginas da barra de ferramentas", "Define quantas páginas a barra de construção pode ter. Valores permitidos: 9–30."),
        ["ru"] = new("Количество страниц панели строительства", "Определяет количество доступных страниц панели строительства. Допустимые значения: 9–30."),
        ["tr"] = new("Araç çubuğu sayfa sayısı", "İnşa araç çubuğunda seçilebilecek sayfa sayısını belirler. İzin verilen değerler: 9–30."),
        ["zh-Hans"] = new("工具栏页数", "设置建造工具栏可选的页数。允许范围：9–30。"),
        ["zh-Hant"] = new("工具列頁數", "設定建造工具列可選的頁數。允許範圍：9–30。")
    };

    public static void AddTo(object __instance)
    {
        if (__instance is not UserControl userControl)
        {
            Log.Write($"Could not add toolbar page setting: {__instance.GetType().FullName} is not an Avalonia UserControl.");
            return;
        }

        if (userControl.Content is not StackPanel root)
        {
            Log.Write($"Could not add toolbar page setting: GUI view content is {userControl.Content?.GetType().FullName ?? "null"}, not a StackPanel.");
            return;
        }

        if (root.Children.OfType<DescriptionControl>().Any(row => row.Name == "ExtendedToolbarsPageCountSetting"))
            return;

        Grid? templateGrid = root.Children.OfType<DescriptionControl>()
            .Where(row => row.Content is Grid)
            .Select(row => (Grid)row.Content!)
            .FirstOrDefault(grid => grid.ColumnDefinitions.Count == 3);
        if (templateGrid is null)
        {
            Log.Write("Could not match the toolbar page setting to the native GUI slider layout: no three-column option row was found.");
            return;
        }

        Texts texts = GetTexts();
        var row = new DescriptionControl
        {
            Name = "ExtendedToolbarsPageCountSetting"
        };
        var grid = new Grid
        {
            Margin = templateGrid.Margin
        };
        foreach (ColumnDefinition column in templateGrid.ColumnDefinitions)
            grid.ColumnDefinitions.Add(new ColumnDefinition(column.Width));

        var labelGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        var label = new TextBlock
        {
            Text = texts.Name,
            Classes = { "OptionSubTitle" },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            TextWrapping = TextWrapping.NoWrap
        };
        labelGroup.Children.Add(label);

        var marker = new TextBlock
        {
            Text = "ExT",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.Parse("#D88A12")),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(marker, texts.Description);
        labelGroup.Children.Add(marker);
        Grid.SetColumn(labelGroup, 0);
        grid.Children.Add(labelGroup);

        var slider = new SliderControl
        {
            Minimum = ToolbarSettings.MinimumPageCount,
            Maximum = ToolbarSettings.MaximumPageCount,
            Increment = 1,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            Value = ToolbarSettings.PageCount,
            Rounding = 0,
            FormatString = "F0",
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "OptionSubTitle" }
        };
        ToolTip.SetTip(slider, texts.Description);
        slider.ValueChanged += (_, args) =>
        {
            int pageCount = (int)Math.Round(args.NewValue);
            ToolbarSettings.SetPageCount(pageCount);
            Hooks.RefreshVisibleToolbarPages();
        };
        Grid.SetColumn(slider, 2);
        grid.Children.Add(slider);
        row.Content = grid;
        root.Children.Add(row);
        Log.Write($"Added toolbar page setting to GUI view with {root.Children.Count} root options.");

        LocalizationManager localizationManager = Singleton<LocalizationManager>.Instance;
        Action updateTexts = () =>
        {
            Texts updatedTexts = GetTexts();
            label.Text = updatedTexts.Name;
            ToolTip.SetTip(slider, updatedTexts.Description);
            ToolTip.SetTip(marker, updatedTexts.Description);
        };
        localizationManager.OnCultureLoaded += updateTexts;
        root.DetachedFromVisualTree += (_, _) => localizationManager.OnCultureLoaded -= updateTexts;
    }

    public static void AddToSelectedOptionsView(object __instance)
    {
        if (__instance is not Visual optionsScreen)
        {
            Log.Write($"Could not locate the GUI settings view: {__instance.GetType().FullName} is not an Avalonia visual.");
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            UserControl? guiView = optionsScreen.GetVisualDescendants()
                .OfType<UserControl>()
                .FirstOrDefault(view => view.GetType().FullName == "Keen.Game2.Client.UI.Menu.Options.GUIView");
            if (guiView is null)
            {
                Log.Write("GUI settings view was not found in the options screen after tab selection.");
                return;
            }

            AddTo(guiView);
        });
    }

    private static Texts GetTexts()
    {
        string cultureName = Singleton<LocalizationManager>.Instance?.CurrentCulture.ToString()
            ?? CultureInfo.CurrentUICulture.Name;
        if (LocalizedTexts.TryGetValue(cultureName, out Texts? texts)
            || LocalizedTexts.TryGetValue(cultureName.Split('-')[0], out texts))
            return texts;

        return LocalizedTexts["en"];
    }
}
