using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using NewDesk.Services;
using Xunit;

namespace NewDesk.Tests;

public sealed class ThemeConsistencyTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThemePalette_HasMatchingKeysAndReadableTextContrast(bool isDark)
    {
        IReadOnlyDictionary<string, string> palette = ThemeManager.GetPalette(isDark);
        Assert.Equal(
            ThemeManager.GetPalette(true).Keys.Order(),
            ThemeManager.GetPalette(false).Keys.Order());

        (string Foreground, string Background)[] pairs =
        [
            ("TextPrimary", "WindowBackground"),
            ("TextPrimary", "SurfaceBackground"),
            ("TextSecondary", "WindowBackground"),
            ("InfoTextBrush", "InfoSurfaceBrush"),
            ("SuccessTextBrush", "SuccessSurfaceBrush"),
            ("WarningTextBrush", "WindowBackground"),
            ("DangerTextBrush", "DangerSurfaceBrush"),
            ("SidebarTextSelected", "SidebarItemSelected")
        ];

        foreach ((string foreground, string background) in pairs)
        {
            double contrast = Contrast(palette[foreground], palette[background]);
            Assert.True(contrast >= 4.5,
                $"{(isDark ? "Dark" : "Light")} palette contrast for {foreground}/{background} was only {contrast:F2}:1.");
        }
    }

    [Fact]
    public void CommonControls_ProvideThemeSafeStylesForSystemDefaults()
    {
        string controls = File.ReadAllText(Path.Combine(FindProjectRoot(), "Themes", "Controls.xaml"));
        string[] controlsThatMustBeStyled =
        [
            "Button", "CheckBox", "RadioButton", "ListView", "ListViewItem", "GridViewColumnHeader",
            "TabControl", "TabItem", "ContextMenu", "MenuItem", "DatePicker", "DatePickerTextBox",
            "Calendar", "CalendarItem", "CalendarButton", "CalendarDayButton",
            "Slider", "ProgressBar", "ScrollViewer", "ScrollBar", "ToolTip"
        ];

        Assert.All(controlsThatMustBeStyled, control =>
            Assert.Contains($"TargetType=\"{control}\"", controls, StringComparison.Ordinal));

        Assert.DoesNotContain("<ControlTemplate TargetType=\"ListViewItem\">", controls, StringComparison.Ordinal);
        Assert.Contains("<WrapPanel IsItemsHost=\"True\" Orientation=\"Horizontal\"", controls, StringComparison.Ordinal);
        Assert.Contains("<Setter Property=\"MinHeight\" Value=\"34\"/>", controls, StringComparison.Ordinal);
        Assert.Contains("<ControlTemplate TargetType=\"ContextMenu\">", controls, StringComparison.Ordinal);
        Assert.Contains("<ControlTemplate TargetType=\"MenuItem\">", controls, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PART_Calendar\"", controls, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PART_MonthView\"", controls, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PART_YearView\"", controls, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PART_Watermark\"", controls, StringComparison.Ordinal);
        Assert.Contains("DynamicResource InputBackground", controls, StringComparison.Ordinal);
        Assert.Contains("DynamicResource SurfaceBackground", controls, StringComparison.Ordinal);
        Assert.Contains("CornerRadius=\"10\"", controls, StringComparison.Ordinal);
    }

    [Fact]
    public void ThemeManager_UsesDwmImmersiveTitleBarAndRefreshesOpenWindows()
    {
        string root = FindProjectRoot();
        string manager = File.ReadAllText(Path.Combine(root, "Services", "ThemeManager.cs"));
        string app = File.ReadAllText(Path.Combine(root, "App.xaml.cs"));

        Assert.Contains("DwmSetWindowAttribute", manager, StringComparison.Ordinal);
        Assert.Contains("DwmUseImmersiveDarkMode", manager, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowChromeToOpenWindows", manager, StringComparison.Ordinal);
        Assert.Contains("ThemeManager.ApplyWindowChrome(window)", app, StringComparison.Ordinal);
    }

    [Fact]
    public void DatePickerTemplate_ProvidesAllInteractiveCalendarParts()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var dictionary = (ResourceDictionary)Application.LoadComponent(
                    new Uri("/NewDesk;component/Themes/Controls.xaml", UriKind.Relative));
                var picker = new DatePicker { Style = Assert.IsType<Style>(dictionary[typeof(DatePicker)]) };
                picker.ApplyTemplate();

                Assert.IsType<DatePickerTextBox>(picker.Template.FindName("PART_TextBox", picker));
                Button openButton = Assert.IsType<Button>(picker.Template.FindName("PART_Button", picker));
                Calendar calendar = Assert.IsType<Calendar>(picker.Template.FindName("PART_Calendar", picker));
                calendar.ApplyTemplate();
                CalendarItem item = Assert.IsType<CalendarItem>(calendar.Template.FindName("PART_CalendarItem", calendar));
                item.ApplyTemplate();

                Assert.NotNull(item.Template.FindName("PART_PreviousButton", item));
                Assert.NotNull(item.Template.FindName("PART_HeaderButton", item));
                Assert.NotNull(item.Template.FindName("PART_NextButton", item));
                Assert.NotNull(item.Template.FindName("PART_MonthView", item));
                Assert.NotNull(item.Template.FindName("PART_YearView", item));

                openButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.True(picker.IsDropDownOpen);
                DateTime selected = new(2026, 8, 15);
                calendar.SelectedDate = selected;
                Assert.Equal(selected, picker.SelectedDate);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [Fact]
    public void WallpaperList_DisablesHorizontalScrollingAndKeepsMoreMenuVisible()
    {
        string root = FindProjectRoot();
        string editor = File.ReadAllText(Path.Combine(root, "WallpaperEditorWindow.xaml"));
        string editorCode = File.ReadAllText(Path.Combine(root, "WallpaperEditorWindow.xaml.cs"));

        Assert.Contains("ScrollViewer.HorizontalScrollBarVisibility=\"Disabled\"", editor, StringComparison.Ordinal);
        Assert.Contains("HorizontalContentAlignment=\"Stretch\"", editor, StringComparison.Ordinal);
        Assert.Contains("Width=\"32\"", editor, StringComparison.Ordinal);
        Assert.Contains("PlacementTarget = btn", editorCode, StringComparison.Ordinal);
        Assert.Contains("PlacementMode.Bottom", editorCode, StringComparison.Ordinal);
    }

    [Fact]
    public void PasswordManager_UsesResponsiveCardsAndUnifiedEditor()
    {
        string root = FindProjectRoot();
        string view = File.ReadAllText(Path.Combine(root, "Views", "PasswordsView.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "Views", "PasswordsView.xaml.cs"));
        string editor = File.ReadAllText(Path.Combine(root, "PasswordEditorWindow.xaml"));

        Assert.Contains("ScrollViewer.HorizontalScrollBarVisibility=\"Disabled\"", view, StringComparison.Ordinal);
        Assert.Contains("VirtualizingPanel.VirtualizationMode=\"Recycling\"", view, StringComparison.Ordinal);
        Assert.Contains("SearchPlaceholderText", view, StringComparison.Ordinal);
        Assert.Contains("ClearSearchButton", view, StringComparison.Ordinal);
        Assert.DoesNotContain("<GridView>", view, StringComparison.Ordinal);
        Assert.Contains("new PasswordEditorWindow(entry)", code, StringComparison.Ordinal);
        Assert.DoesNotContain("new InputDialog(\"添加新密码\"", code, StringComparison.Ordinal);
        Assert.Contains("Clipboard.GetText() == _copiedPasswordText", code, StringComparison.Ordinal);
        Assert.Contains("Height=\"700\" MinHeight=\"680\"", editor, StringComparison.Ordinal);
        Assert.DoesNotContain("ImportLegacyButton", view, StringComparison.Ordinal);
        Assert.DoesNotContain("ImportLegacyPasswords", code, StringComparison.Ordinal);
    }

    [Fact]
    public void HelpPage_DoesNotExposeRepositoryOrIssueFeedbackActions()
    {
        string root = FindProjectRoot();
        string view = File.ReadAllText(Path.Combine(root, "Views", "HelpView.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "Views", "HelpView.xaml.cs"));

        Assert.DoesNotContain("GitHubButton", view, StringComparison.Ordinal);
        Assert.DoesNotContain("FeedbackButton", view, StringComparison.Ordinal);
        Assert.DoesNotContain("github.com/geniusjunmin/NewDesk", code, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("FeedbackButton_Click", code, StringComparison.Ordinal);
    }

    [Fact]
    public void LegacyDialogs_DoNotForceTheOldLightOnlyPalette()
    {
        string root = FindProjectRoot();
        string[] dialogs =
        [
            "InputDialog.xaml", "MasterPasswordWindow.xaml", "ChangeMasterPasswordWindow.xaml",
            "ApiTextConfigWindow.xaml", Path.Combine("Dialogs", "HotkeyCaptureDialog.xaml")
        ];
        string[] forbidden = ["Background=\"#F5F5F5\"", "Color=\"#333333\"", "Color=\"#E0E0E0\""];

        foreach (string dialog in dialogs)
        {
            string xaml = File.ReadAllText(Path.Combine(root, dialog));
            Assert.All(forbidden, value => Assert.DoesNotContain(value, xaml, StringComparison.OrdinalIgnoreCase));
            Assert.Contains("DynamicResource", xaml, StringComparison.Ordinal);
        }
    }

    private static double Contrast(string first, string second)
    {
        double lighter = Math.Max(Luminance(first), Luminance(second));
        double darker = Math.Min(Luminance(first), Luminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double Luminance(string hex)
    {
        string value = hex.TrimStart('#');
        double Channel(int index)
        {
            double channel = Convert.ToInt32(value.Substring(index, 2), 16) / 255d;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }

    private static string FindProjectRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NewDesk.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("NewDesk project root was not found.");
    }
}
