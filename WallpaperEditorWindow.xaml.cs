using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ColorPickerWPF;
using Microsoft.Win32;
using NewDesk.Dialogs;
using NewDesk.Controls;
using NewDesk.Models;
using NewDesk.Models.DynamicData;
using NewDesk.Services;
using NewDesk.Services.Tutorials;
using NewDesk.Services.DynamicData;
using NewDesk.Views;

namespace NewDesk;

public partial class WallpaperEditorWindow : Window
{
    public bool HasSavedChanges { get; private set; }

    private List<WallpaperState> _wallpapers = new();
    private WallpaperState? _currentWallpaper;
    private TextElementState? _selectedElement;

    private WallpaperUndoManager _undoManager = new();
    private WallpaperEditorSession? _editorSession;
    private bool _isInitializing = true;
    private bool _isDirty = false;
    private bool _isPreviewMode = false;

    private double _zoomFactor = 1.0;
    private bool _isDraggingElement = false;
    private bool _dragHasMoved;
    private Point _dragStartPoint;
    private double _dragStartElementX;
    private double _dragStartElementY;
    private UIElement? _draggedVisualElement;
    private bool _updatingPositionFromDrag;
    private WallpaperRenderContext _previewRenderContext = new();
    private int _previewRenderContextVersion;
    private readonly WallpaperWizardContentService _wizardContentService = new();
    private readonly WallpaperAlignmentGuideService _alignmentGuideService = new();
    private readonly WallpaperDesignDiagnosticsService _diagnosticsService = new();
    private readonly WallpaperDesktopCheckpointService _desktopCheckpointService = new();
    private readonly WallpaperWizardSuggestionService _suggestionService = new();
    private readonly WallpaperQuickTemplateService _quickTemplateService = new();
    private readonly WallpaperAutoLayoutService _autoLayoutService = new();
    private WallpaperImageAnalysisResult? _wizardImageAnalysis;
    private WallpaperDiagnosticReport _diagnosticReport = new();
    private WallpaperDesktopCheckpoint? _desktopCheckpoint;
    private string? _checkpointPreviousWallpaperName;
    private bool _showWizardQuickStyle;
    private bool _updatingWallpaperSelectors;
    private bool _updatingDynamicRefreshControls;
    private bool _isWizardRightPanelCollapsed;
    private bool _autoFitCanvas = true;
    private bool _updatingZoomFromAutoFit;
    private bool _fitRequestPending;
    private double _draggedElementWidth;
    private double _draggedElementHeight;
    private List<WallpaperElementLayoutBox> _dragAlignmentBoxes = [];
    private TextBox? _inlineTextEditor;
    private TextElementState? _inlineEditingElement;
    private bool _endingInlineTextEdit;
    private readonly Guid? _initialElementId;
    internal int RenderCanvasCallCount { get; private set; }

    public WallpaperEditorWindow() : this(null, null)
    {
    }

    public WallpaperEditorWindow(WallpaperState? wallpaperState = null, Guid? initialElementId = null)
    {
        InitializeComponent();
        _currentWallpaper = wallpaperState;
        _initialElementId = initialElementId;

        _undoManager.StateChanged += UndoManager_StateChanged;

        WizardNavigation.StepRequested += WizardNavigation_StepRequested;
        WizardBackgroundPicker.ActionRequested += WizardBackgroundPicker_ActionRequested;
        WizardBackgroundPicker.RecentWallpaperRequested += WizardBackgroundPicker_RecentWallpaperRequested;
        WizardBackgroundPicker.FitModeRequested += WizardBackgroundPicker_FitModeRequested;
        WizardContentPicker.ContentRequested += WizardContentPicker_ContentRequested;
        WizardContentPicker.TemplateRequested += WizardContentPicker_TemplateRequested;
        WizardQuickStylePanel.ContinueAddingRequested += (_, _) =>
        {
            _showWizardQuickStyle = false;
            UpdateWizardUi();
        };
        WizardQuickStylePanel.MoreStylesRequested += (_, _) => NavigateWizard(WallpaperWizardStep.Style);
        WizardQuickStylePanel.PositionRequested += WizardQuickStylePanel_PositionRequested;
        WizardQuickStylePanel.SizeRequested += WizardQuickStylePanel_SizeRequested;
        WizardQuickStylePanel.ColorRequested += WizardQuickStylePanel_ColorRequested;
        WizardElementContextPanel.StyleRequested += WizardElementContextPanel_StyleRequested;
        WizardElementContextPanel.DoneFocusRequested += (_, _) => ExitFocusMode();
        WizardElementContextPanel.ChangeDynamicRequested += WizardElementContextPanel_ChangeDynamicRequested;
        WizardElementContextPanel.DeleteRequested += (sender, _) =>
            DeleteElementButton_Click(sender ?? WizardElementContextPanel, new RoutedEventArgs());
        WizardReviewPanel.IssueActionRequested += WizardReviewPanel_IssueActionRequested;
        WizardReviewPanel.AutoFixAllRequested += (_, _) => AutoFixDiagnostics(_diagnosticReport.Issues.Where(issue => issue.CanAutoFix));
        WizardReviewPanel.RerunRequested += (_, _) => UpdateReviewStep();
        WizardSavePanel.SaveRequested += WizardSavePanel_SaveRequested;
        WizardSavePanel.UndoDesktopRequested += WizardSavePanel_UndoDesktopRequested;
        WizardSuggestionCard.ActionRequested += WizardSuggestionCard_ActionRequested;
        WizardLayerDrawer.CloseRequested += (_, _) => WizardLayerDrawer.Visibility = Visibility.Collapsed;
        WizardLayerDrawer.ActionRequested += WizardLayerDrawer_ActionRequested;

        Loaded += WallpaperEditorWindow_Loaded;
    }

    private void WallpaperEditorWindow_Loaded(object sender, RoutedEventArgs e)
    {
        _isInitializing = true;
        try
        {
            LoadSystemFonts();
            LoadWallpapersList();
            LoadRotationSettings();

            // A caller may pass a wallpaper instance loaded before this window.
            // Rebind it to the editor's persisted collection so subsequent Save
            // and Apply operations commit the exact object shown in the preview.
            if (_currentWallpaper != null)
            {
                WallpaperState requested = _currentWallpaper;
                _currentWallpaper = _wallpapers.FirstOrDefault(item =>
                    string.Equals(item.Name, requested.Name, StringComparison.Ordinal));
                if (_currentWallpaper == null)
                {
                    _currentWallpaper = requested;
                    _wallpapers.Add(requested);
                    FilterWallpaperList();
                }
            }

            if (_currentWallpaper == null && _wallpapers.Count > 0)
            {
                SelectWallpaper(_wallpapers[0]);
            }
            else if (_currentWallpaper != null)
            {
                SelectWallpaper(_currentWallpaper);
            }
            else
            {
                UpdateEmptyState();
            }
            if (_initialElementId.HasValue && _currentWallpaper != null)
            {
                TextElementState? initialElement = _currentWallpaper.TextElements.FirstOrDefault(element => element.Id == _initialElementId.Value);
                if (initialElement != null)
                {
                    SelectElement(initialElement);
                    _editorSession?.GoToStep(WallpaperWizardStep.Style);
                    _showWizardQuickStyle = false;
                    UpdateWizardUi();
                }
            }
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperEditorWindow_Loaded", ex);
        }
        finally
        {
            _isInitializing = false;
            TutorialEventHub.Publish(TutorialEvents.WallpaperEditorOpened);
        }
    }

    private void LoadSystemFonts()
    {
        FontFamilyComboBox.Items.Clear();
        foreach (var font in Fonts.SystemFontFamilies.OrderBy(f => f.Source))
        {
            FontFamilyComboBox.Items.Add(font.Source);
        }
        FontFamilyComboBox.SelectedItem = "Microsoft YaHei";
        WizardElementContextPanel.SetFontFamilies(FontFamilyComboBox.Items.Cast<string>());
    }

    private void LoadWallpapersList()
    {
        _wallpapers = WallpaperService.LoadWallpapers();
        FilterWallpaperList();
    }

    private void FilterWallpaperList()
    {
        string search = WallpaperSearchTextBox.Text.Trim().ToLower();
        var filtered = string.IsNullOrEmpty(search)
            ? _wallpapers
            : _wallpapers.Where(w => w.Name.ToLower().Contains(search)).ToList();

        WallpaperListBox.ItemsSource = null;
        WallpaperListBox.ItemsSource = filtered;
        bool hasSearch = !string.IsNullOrEmpty(search);
        WallpaperSearchEmptyState.Visibility = hasSearch && filtered.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        WallpaperCountText.Text = hasSearch
            ? $"找到 {filtered.Count} 张，共 {_wallpapers.Count} 张"
            : $"共 {_wallpapers.Count} 张壁纸";

        UpdateEmptyState();
    }

    private void LoadRotationSettings()
    {
        var settings = SettingsService.LoadSettings();
        EnableRotationCheckBox.IsChecked = settings.IsWallpaperRotationEnabled;
        RotationModeComboBox.SelectedIndex = settings.WallpaperRotationMode == WallpaperRotationMode.Sequential ? 0 : 1;

        RotationIntervalComboBox.SelectedIndex = settings.WallpaperRotationIntervalMinutes switch
        {
            5 => 0,
            10 => 1,
            15 => 2,
            30 => 3,
            60 => 4,
            120 => 5,
            _ => 3
        };
    }

    private void SelectWallpaper(WallpaperState state)
    {
        CommitInlineTextEdit();
        if (_isDirty && !PromptSaveUnsavedChanges())
        {
            RestoreWallpaperSelectorSelection();
            return;
        }

        var settings = SettingsService.LoadSettings();
        _editorSession = new WallpaperEditorSession(state, settings.PreferredWallpaperEditorMode);
        SetUndoManager(_editorSession.UndoManager);
        _currentWallpaper = _editorSession.WorkingWallpaper;
        _updatingWallpaperSelectors = true;
        WallpaperListBox.SelectedItem = state;
        RefreshWizardWallpaperSelector(state);
        _updatingWallpaperSelectors = false;

        // Phase 21: Resolve asset path with fallback
        string resolvedPath = WallpaperService.ResolveAssetPath(_currentWallpaper.BackgroundImagePath, _currentWallpaper.BackgroundAssetId);

        if (!string.IsNullOrEmpty(resolvedPath) && File.Exists(resolvedPath))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(resolvedPath);
                bmp.EndInit();
                BackgroundImage.Source = bmp;

                if (_currentWallpaper.DesignWidth <= 0 || _currentWallpaper.DesignHeight <= 0)
                {
                    _currentWallpaper.DesignWidth = bmp.PixelWidth > 0 ? bmp.PixelWidth : 1920;
                    _currentWallpaper.DesignHeight = bmp.PixelHeight > 0 ? bmp.PixelHeight : 1080;
                }
            }
            catch
            {
                BackgroundImage.Source = null;
            }
        }
        else
        {
            BackgroundImage.Source = null;
        }
        ApplyEditorBackground(_currentWallpaper);
        BackgroundImage.Stretch = _currentWallpaper.BackgroundImageFitMode == WallpaperImageFitMode.Cover
            ? Stretch.UniformToFill
            : Stretch.Uniform;

        CanvasBorder.Width = _currentWallpaper.DesignWidth;
        CanvasBorder.Height = _currentWallpaper.DesignHeight;
        MainCanvas.Width = _currentWallpaper.DesignWidth;
        MainCanvas.Height = _currentWallpaper.DesignHeight;

        _selectedElement = null;
        _isDirty = false;
        _previewRenderContext = WallpaperTextRenderer.CreateCachedRenderContext(DynamicDataService.LoadSources());
        UpdateWindowTitle();
        _autoFitCanvas = true;
        FitToScreen();
        RenderCanvasElements();
        UpdatePropertiesPanel();
        UpdateEmptyState();
        _ = RefreshPreviewRenderContextAsync(_currentWallpaper);
        _wizardImageAnalysis = null;
        WizardBackgroundPicker.SetRecentWallpapers(_wallpapers.Where(wallpaper => !ReferenceEquals(wallpaper, state)));
        WizardBackgroundPicker.SetFitMode(
            _currentWallpaper.BackgroundImageFitMode,
            HasImageBackground(_currentWallpaper));
        UpdateAdvancedDynamicRefreshControls();
        ApplyEditorMode(_editorSession.Mode, persist: false);
        UpdateWizardUi();
    }

    private void ApplyEditorMode(WallpaperEditorMode mode, bool persist)
    {
        _editorSession?.SetMode(mode);
        bool wizard = mode == WallpaperEditorMode.Wizard;
        AdvancedLeftPanel.Visibility = wizard ? Visibility.Collapsed : Visibility.Visible;
        AdvancedRightPanel.Visibility = wizard ? Visibility.Collapsed : Visibility.Visible;
        AdvancedTopToolbar.Visibility = wizard ? Visibility.Collapsed : Visibility.Visible;
        AdvancedQuickInsertToolbar.Visibility = wizard ? Visibility.Collapsed : Visibility.Visible;
        WizardNavigation.Visibility = wizard ? Visibility.Visible : Visibility.Collapsed;
        WizardRightPanel.Visibility = wizard ? Visibility.Visible : Visibility.Collapsed;
        WizardTopToolbar.Visibility = wizard ? Visibility.Visible : Visibility.Collapsed;
        AdvancedCanvasAlignmentTools.Visibility = wizard ? Visibility.Collapsed : Visibility.Visible;
        WizardCanvasTools.Visibility = wizard ? Visibility.Visible : Visibility.Collapsed;
        if (wizard) SetWizardRightPanelCollapsed(_isWizardRightPanelCollapsed);
        else EditorRightColumn.Width = new GridLength(320);
        if (!wizard)
        {
            WizardSuggestionCard.Visibility = Visibility.Collapsed;
            WizardLayerDrawer.Visibility = Visibility.Collapsed;
        }

        if (persist)
        {
            AppSettings settings = SettingsService.LoadSettings();
            settings.PreferredWallpaperEditorMode = mode;
            SettingsService.SaveSettings(settings);
        }

        if (wizard) UpdateWizardUi();
        else UpdateAdvancedDynamicRefreshControls();
        RequestAutoFit();
    }

    private void RefreshWizardWallpaperSelector(WallpaperState selected)
    {
        List<WallpaperState> items = _wallpapers.ToList();
        if (!items.Contains(selected)) items.Add(selected);
        WizardWallpaperComboBox.ItemsSource = items;
        WizardWallpaperComboBox.SelectedItem = selected;
    }

    private void RestoreWallpaperSelectorSelection()
    {
        WallpaperState? original = _editorSession?.OriginalWallpaper;
        if (original == null) return;
        _updatingWallpaperSelectors = true;
        WallpaperListBox.SelectedItem = original;
        WizardWallpaperComboBox.SelectedItem = original;
        _updatingWallpaperSelectors = false;
    }

    private void UpdateWizardUi()
    {
        if (_editorSession == null) return;
        WallpaperWizardStep step = _editorSession.WizardStep;
        WizardNavigation.UpdateState(_editorSession);
        WizardBackgroundPicker.Visibility = step == WallpaperWizardStep.Background ? Visibility.Visible : Visibility.Collapsed;
        bool showQuickStyle = step == WallpaperWizardStep.Content && _showWizardQuickStyle && _selectedElement != null;
        WizardContentPicker.Visibility = step == WallpaperWizardStep.Content && !showQuickStyle ? Visibility.Visible : Visibility.Collapsed;
        WizardQuickStylePanel.Visibility = showQuickStyle ? Visibility.Visible : Visibility.Collapsed;
        if (showQuickStyle) WizardQuickStylePanel.SetElement(_selectedElement!);
        WizardElementContextPanel.Visibility = step == WallpaperWizardStep.Style ? Visibility.Visible : Visibility.Collapsed;
        if (step == WallpaperWizardStep.Style)
        {
            DynamicDataSource? source = _selectedElement == null ? null : DynamicDataService.LoadSources()
                .FirstOrDefault(item => item.Id == _selectedElement.DataSourceId);
            WizardElementContextPanel.SetElement(
                _selectedElement,
                source,
                _editorSession.FocusElementId != null);
        }
        WizardReviewPanel.Visibility = step == WallpaperWizardStep.Review ? Visibility.Visible : Visibility.Collapsed;
        WizardSavePanel.Visibility = WallpaperWizardVisibilityPolicy.ShowRotation(step) ? Visibility.Visible : Visibility.Collapsed;
        WizardLaterStepPanel.Visibility = Visibility.Collapsed;
        if (step == WallpaperWizardStep.Save && _currentWallpaper != null)
            WizardSavePanel.SetState(_currentWallpaper, SettingsService.LoadSettings(), _desktopCheckpoint != null);
        WizardStepTitle.Text = step switch
        {
            WallpaperWizardStep.Background => "1. 选择背景",
            WallpaperWizardStep.Content => "2. 添加内容",
            WallpaperWizardStep.Style => "3. 调整样式",
            WallpaperWizardStep.Review => "4. 检查效果",
            WallpaperWizardStep.Save => "5. 保存并应用",
            _ => "创建桌面"
        };
        WizardDraftStatus.Visibility = _editorSession.IsDirty ? Visibility.Visible : Visibility.Collapsed;
        WizardPreviousButton.IsEnabled = step > WallpaperWizardStep.Background;
        WizardNextButton.Visibility = step == WallpaperWizardStep.Save ? Visibility.Collapsed : Visibility.Visible;
        WizardNextButton.Content = "下一步 →";

        (WizardLaterStepIcon.Text, WizardLaterStepTitle.Text, WizardLaterStepDescription.Text) = step switch
        {
            WallpaperWizardStep.Style => ("🎨", "调整样式", "选择画布上的文字后，可切换到高级模式调整字体、颜色、阴影与精确位置。"),
            WallpaperWizardStep.Review => ("👁", "检查效果", "请检查画布中的裁剪、文字可读性和元素位置。"),
            WallpaperWizardStep.Save => ("✓", "保存并应用", _editorSession.IsDirty ? "草稿尚未保存。点击上方按钮写入壁纸配置。" : "当前壁纸已经保存。"),
            _ => ("✨", "继续完善", string.Empty)
        };
        bool showSuggestion = step <= WallpaperWizardStep.Style;
        WizardSuggestionCard.Visibility = showSuggestion ? Visibility.Visible : Visibility.Collapsed;
        if (showSuggestion && _currentWallpaper != null)
            WizardSuggestionCard.SetSuggestion(_suggestionService.GetSuggestion(
                _currentWallpaper,
                _wizardImageAnalysis,
                DynamicDataService.LoadSources()));
        if (step == WallpaperWizardStep.Review) UpdateReviewStep();
        else UpdateFinalPreviewVisibility();
        if (WizardLayerDrawer.Visibility == Visibility.Visible) RefreshWizardLayerDrawer();
    }

    private void UpdateReviewStep()
    {
        if (_currentWallpaper == null || _editorSession == null) return;
        string backgroundPath = WallpaperService.ResolveAssetPath(
            _currentWallpaper.BackgroundImagePath,
            _currentWallpaper.BackgroundAssetId);
        _diagnosticReport = _diagnosticsService.Analyze(
            _currentWallpaper,
            DynamicDataService.LoadSources(),
            backgroundPath);
        _editorSession.SetReviewResult(_diagnosticReport.HasErrors);
        WizardReviewPanel.SetReport(_diagnosticReport);
        WizardNavigation.UpdateState(_editorSession);
        UpdateFinalPreviewVisibility();
    }

    private void UpdateFinalPreviewVisibility()
    {
        bool showFinal = _isPreviewMode || _editorSession?.WizardStep == WallpaperWizardStep.Review;
        FinalPreviewImage.Visibility = showFinal ? Visibility.Visible : Visibility.Collapsed;
        MainCanvas.Visibility = showFinal ? Visibility.Collapsed : Visibility.Visible;
        if (showFinal) RenderFinalPreview();
    }

    private void RenderFinalPreview()
    {
        if (_currentWallpaper == null) return;
        try
        {
            double sourceWidth = Math.Max(1, _currentWallpaper.DesignWidth);
            double sourceHeight = Math.Max(1, _currentWallpaper.DesignHeight);
            const double maxDimension = 2560;
            double scale = Math.Min(1, maxDimension / Math.Max(sourceWidth, sourceHeight));
            int width = Math.Max(1, (int)Math.Round(sourceWidth * scale));
            int height = Math.Max(1, (int)Math.Round(sourceHeight * scale));
            FinalPreviewImage.Source = WallpaperFinalPreviewService.Render(
                _currentWallpaper, width, height, BackgroundImage.Source, _previewRenderContext);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperEditorWindow.RenderFinalPreview", ex);
            FinalPreviewImage.Source = null;
        }
    }

    private void WizardReviewPanel_IssueActionRequested(object? sender, WallpaperDiagnosticActionEventArgs e)
    {
        if (e.Issue == null) return;
        if (e.Issue.CanAutoFix)
        {
            AutoFixDiagnostics([e.Issue]);
            return;
        }

        if (e.Issue.Kind == WallpaperDiagnosticKind.MissingBackground)
        {
            NavigateWizard(WallpaperWizardStep.Background);
            return;
        }
        if (e.Issue.Kind == WallpaperDiagnosticKind.BrokenDataSource && e.Issue.ElementId.HasValue && _currentWallpaper != null)
        {
            SelectElement(_currentWallpaper.TextElements.FirstOrDefault(element => element.Id == e.Issue.ElementId.Value));
            WizardElementContextPanel_ChangeDynamicRequested(this, EventArgs.Empty);
            UpdateReviewStep();
        }
    }

    private void AutoFixDiagnostics(IEnumerable<WallpaperDiagnosticIssue> issues)
    {
        if (_currentWallpaper == null) return;
        List<WallpaperDiagnosticIssue> fixable = issues.Where(issue => issue.CanAutoFix).ToList();
        if (fixable.Count == 0)
        {
            ToastManager.Show("没有可自动修正的问题", "锁定元素或失效的动态数据需要手动处理。", ToastType.Info);
            return;
        }

        WallpaperState beforeFix = WallpaperEditorSession.DeepClone(_currentWallpaper);
        int appliedCount = 0;
        foreach (WallpaperDiagnosticIssue issue in fixable)
        {
            TextElementState? element = issue.ElementId.HasValue
                ? _currentWallpaper.TextElements.FirstOrDefault(item => item.Id == issue.ElementId.Value)
                : null;
            if (element == null) continue;
            if (element.IsLocked && issue.Kind is WallpaperDiagnosticKind.OutOfBounds or WallpaperDiagnosticKind.NearEdge or WallpaperDiagnosticKind.Overlap)
                continue;
            switch (issue.Kind)
            {
                case WallpaperDiagnosticKind.OutOfBounds:
                case WallpaperDiagnosticKind.NearEdge:
                    if (FitDiagnosticElementInsideCanvas(_currentWallpaper, element, GetElementSize)) appliedCount++;
                    break;
                case WallpaperDiagnosticKind.MissingFont:
                    if (!string.Equals(element.FontFamily, "Microsoft YaHei", StringComparison.OrdinalIgnoreCase))
                    {
                        element.FontFamily = "Microsoft YaHei";
                        appliedCount++;
                    }
                    break;
                case WallpaperDiagnosticKind.LowContrast:
                    string automaticColor = GetWizardAutomaticTextColor();
                    if (!string.Equals(element.Color, automaticColor, StringComparison.OrdinalIgnoreCase))
                    {
                        element.Color = automaticColor;
                        appliedCount++;
                    }
                    break;
                case WallpaperDiagnosticKind.Overlap:
                    double oldX = element.X;
                    double oldY = element.Y;
                    int index = _currentWallpaper.TextElements.IndexOf(element);
                    _currentWallpaper.TextElements.Remove(element);
                    new WallpaperElementPlacementService().Place(_currentWallpaper, element, _wizardImageAnalysis);
                    _currentWallpaper.TextElements.Insert(Math.Clamp(index, 0, _currentWallpaper.TextElements.Count), element);
                    bool fitted = FitDiagnosticElementInsideCanvas(_currentWallpaper, element, GetElementSize);
                    if (fitted || Math.Abs(oldX - element.X) > 0.1 || Math.Abs(oldY - element.Y) > 0.1) appliedCount++;
                    break;
            }
        }

        if (appliedCount == 0)
        {
            UpdateReviewStep();
            ToastManager.Show("无法自动修正", "这些问题需要手动调整，或先在图层中解锁相关元素。", ToastType.Warning);
            return;
        }

        _undoManager.PushSnapshot(beforeFix);
        RenderCanvasElements();
        MarkDirty();
        UpdateReviewStep();
        ToastManager.Show("自动修正完成", $"已处理 {appliedCount} 个问题，可使用撤销恢复。", ToastType.Success);
    }

    internal static bool FitDiagnosticElementInsideCanvas(
        WallpaperState wallpaper,
        TextElementState element,
        Func<TextElementState, (double Width, double Height)> measure)
    {
        double oldX = element.X;
        double oldY = element.Y;
        double oldFontSize = element.FontSize;
        double canvasWidth = Math.Max(1, wallpaper.DesignWidth);
        double canvasHeight = Math.Max(1, wallpaper.DesignHeight);
        double marginX = Math.Min(32, canvasWidth * 0.1);
        double marginY = Math.Min(32, canvasHeight * 0.1);
        double availableWidth = Math.Max(1, canvasWidth - marginX * 2);
        double availableHeight = Math.Max(1, canvasHeight - marginY * 2);

        (double width, double height) = measure(element);
        for (int attempt = 0; attempt < 12 &&
             (width > availableWidth || height > availableHeight) && element.FontSize > 8; attempt++)
        {
            double scale = Math.Min(availableWidth / Math.Max(1, width), availableHeight / Math.Max(1, height));
            double nextSize = Math.Max(8, Math.Floor(element.FontSize * Math.Clamp(scale, 0.1, 0.95)));
            if (nextSize >= element.FontSize) nextSize = Math.Max(8, element.FontSize - 1);
            element.FontSize = nextSize;
            (width, height) = measure(element);
        }

        element.X = width <= availableWidth
            ? Math.Clamp(element.X, marginX, Math.Max(marginX, canvasWidth - marginX - width))
            : Math.Max(0, (canvasWidth - width) / 2);
        element.Y = height <= availableHeight
            ? Math.Clamp(element.Y, marginY, Math.Max(marginY, canvasHeight - marginY - height))
            : Math.Max(0, (canvasHeight - height) / 2);

        return Math.Abs(oldX - element.X) > 0.1 ||
               Math.Abs(oldY - element.Y) > 0.1 ||
               Math.Abs(oldFontSize - element.FontSize) > 0.1;
    }

    private async void WizardSavePanel_SaveRequested(object? sender, WallpaperSaveRequestedEventArgs e)
    {
        if (_currentWallpaper == null) return;
        if (string.IsNullOrWhiteSpace(e.Options.Name))
        {
            ToastManager.Show("请输入壁纸名称", "名称用于在壁纸列表中识别这个桌面。", ToastType.Info);
            return;
        }

        if (!string.Equals(_currentWallpaper.Name, e.Options.Name, StringComparison.Ordinal))
        {
            _currentWallpaper.Name = e.Options.Name;
            MarkDirty();
        }
        if (_currentWallpaper.RefreshIntervalMinutes != e.Options.RefreshIntervalMinutes)
        {
            _currentWallpaper.RefreshIntervalMinutes = e.Options.RefreshIntervalMinutes;
            MarkDirty();
        }
        if (!SaveCurrentWallpaper()) return;
        ConfigureWizardRotation(e.Options);
        FilterWallpaperList();

        if (!e.Options.ApplyToDesktop)
        {
            ToastManager.Show("已保存", $"“{_currentWallpaper.Name}”已保存，未更改当前桌面。", ToastType.Success);
            UpdateWizardUi();
            return;
        }

        AppSettings beforeSettings = SettingsService.LoadSettings();
        OperationResult<WallpaperDesktopCheckpoint> checkpointResult = _desktopCheckpointService.Capture();
        WallpaperDesktopCheckpoint? candidateCheckpoint = checkpointResult.IsSuccess ? checkpointResult.Value : null;
        try
        {
            OperationResult result = await GenerateWallpaperMatchingPreviewAsync(_currentWallpaper);
            if (!result.IsSuccess)
            {
                ToastManager.Show("应用失败", result.Message, ToastType.Error);
                return;
            }

            AppSettings settings = SettingsService.LoadSettings();
            settings.CurrentWallpaperName = _currentWallpaper.Name;
            SettingsService.SaveSettings(settings);
            WallpaperService.StartAutoRefresh(_currentWallpaper);
            _desktopCheckpoint = candidateCheckpoint;
            _checkpointPreviousWallpaperName = beforeSettings.CurrentWallpaperName;
            ToastManager.Show("应用成功", $"“{_currentWallpaper.Name}”已设为当前 Windows 桌面壁纸。", ToastType.Success);
            TutorialEventHub.Publish(TutorialEvents.WallpaperApplied,
                new Dictionary<string, string> { ["WallpaperName"] = _currentWallpaper.Name });
            UpdateWizardUi();
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperEditorWindow.WizardSaveApply", ex);
            ToastManager.Show("应用失败", ex.Message, ToastType.Error);
        }
    }

    private void ConfigureWizardRotation(WallpaperSaveOptions options)
    {
        AppSettings settings = SettingsService.LoadSettings();
        settings.IsWallpaperRotationEnabled = options.EnableRotation;
        settings.WallpaperRotationIntervalMinutes = options.RotationIntervalMinutes;
        settings.WallpaperRotationMode = options.RotationMode;
        SettingsService.SaveSettings(settings);
        if (options.EnableRotation)
            WallpaperService.StartRotation(_wallpapers, options.RotationIntervalMinutes, options.RotationMode);
        else
            WallpaperService.StopRotation();
    }

    private void WizardSavePanel_UndoDesktopRequested(object? sender, EventArgs e)
    {
        if (_desktopCheckpoint == null) return;
        OperationResult result = _desktopCheckpointService.Restore(_desktopCheckpoint);
        if (!result.IsSuccess)
        {
            ToastManager.Show("恢复失败", result.Message, ToastType.Error);
            return;
        }
        AppSettings settings = SettingsService.LoadSettings();
        settings.CurrentWallpaperName = _checkpointPreviousWallpaperName;
        SettingsService.SaveSettings(settings);
        _desktopCheckpoint = null;
        _checkpointPreviousWallpaperName = null;
        ToastManager.Show("已恢复", result.Message, ToastType.Success);
        UpdateWizardUi();
    }

    private void WizardModeButton_Click(object sender, RoutedEventArgs e) =>
        ApplyEditorMode(WallpaperEditorMode.Wizard, persist: true);

    private void AdvancedModeButton_Click(object sender, RoutedEventArgs e)
    {
        ApplyEditorMode(WallpaperEditorMode.Advanced, persist: true);
        AppSettings settings = SettingsService.LoadSettings();
        if (settings.HasSeenWallpaperAdvancedModeHint) return;
        settings.HasSeenWallpaperAdvancedModeHint = true;
        SettingsService.SaveSettings(settings);
        ToastManager.Show("专业编辑模式", "这里会显示更多布局、图层和视觉参数；可随时切回向导模式。", ToastType.Info);
    }

    private void WizardWallpaperComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingWallpaperSelectors || _isInitializing) return;
        if (WizardWallpaperComboBox.SelectedItem is WallpaperState wallpaper &&
            !ReferenceEquals(wallpaper, _editorSession?.OriginalWallpaper))
            SelectWallpaper(wallpaper);
    }

    private void NewWizardWallpaperButton_Click(object sender, RoutedEventArgs e)
    {
        var wallpaper = new WallpaperState { Name = $"新建桌面 {_wallpapers.Count + 1}" };
        SelectWallpaper(wallpaper);
    }

    private void ManageWizardWallpapersButton_Click(object sender, RoutedEventArgs e)
    {
        AdvancedModeButton_Click(sender, e);
        WallpaperListBox.Focus();
    }

    private void WizardLayersButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentWallpaper == null) return;
        SetWizardRightPanelCollapsed(false);
        bool show = WizardLayerDrawer.Visibility != Visibility.Visible;
        WizardLayerDrawer.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) RefreshWizardLayerDrawer();
    }

    private void WizardRightPanelToggleButton_Click(object sender, RoutedEventArgs e) =>
        SetWizardRightPanelCollapsed(!_isWizardRightPanelCollapsed);

    private void SetWizardRightPanelCollapsed(bool collapsed)
    {
        _isWizardRightPanelCollapsed = collapsed;
        bool wizard = _editorSession?.Mode == WallpaperEditorMode.Wizard;
        EditorRightColumn.Width = collapsed && wizard ? new GridLength(0) : new GridLength(320);
        WizardRightPanel.Visibility = wizard && !collapsed ? Visibility.Visible : Visibility.Collapsed;
        if (collapsed) WizardLayerDrawer.Visibility = Visibility.Collapsed;
        WizardRightPanelToggleButton.Content = collapsed ? "展开设置" : "收起设置";
        RequestAutoFit();
    }

    private void RefreshWizardLayerDrawer()
    {
        if (_currentWallpaper == null) return;
        WizardLayerDrawer.SetElements(_currentWallpaper.TextElements, _selectedElement?.Id);
    }

    private void WizardLayerDrawer_ActionRequested(object? sender, WallpaperLayerActionEventArgs e)
    {
        if (_currentWallpaper == null) return;
        TextElementState? element = _currentWallpaper.TextElements.FirstOrDefault(item => item.Id == e.Element.Id);
        if (element == null) return;

        if (e.Action == WallpaperLayerAction.Edit)
        {
            if (!element.IsVisible)
            {
                PushUndoSnapshot();
                element.IsVisible = true;
                MarkDirty();
            }
            SelectElement(element);
            NavigateWizard(WallpaperWizardStep.Style);
            RenderCanvasElements();
            WizardLayerDrawer.Visibility = Visibility.Collapsed;
            return;
        }

        if (e.Action == WallpaperLayerAction.Delete)
        {
            SelectElement(element);
            DeleteElementButton_Click(this, new RoutedEventArgs());
            RefreshWizardLayerDrawer();
            return;
        }

        PushUndoSnapshot();
        switch (e.Action)
        {
            case WallpaperLayerAction.ToggleVisibility:
                element.IsVisible = !element.IsVisible;
                break;
            case WallpaperLayerAction.ToggleLock:
                element.IsLocked = !element.IsLocked;
                break;
            case WallpaperLayerAction.Duplicate:
                TextElementState copy = element.Clone();
                _currentWallpaper.TextElements.Add(copy);
                SelectElement(copy);
                break;
            case WallpaperLayerAction.MoveUp:
                element.ZIndex++;
                break;
            case WallpaperLayerAction.MoveDown:
                element.ZIndex = Math.Max(0, element.ZIndex - 1);
                break;
            default:
                return;
        }
        RenderCanvasElements();
        MarkDirty();
        RefreshWizardLayerDrawer();
    }

    private void WizardPreviewButton_Click(object sender, RoutedEventArgs e)
    {
        _isPreviewMode = WizardPreviewButton.IsChecked == true;
        PreviewButton.IsChecked = _isPreviewMode;
        if (_isPreviewMode) HideAlignmentGuides();
        UpdateSelectionBorder();
        UpdateFinalPreviewVisibility();
    }

    private void WizardNavigation_StepRequested(object? sender, WallpaperWizardStepRequestedEventArgs e)
    {
        NavigateWizard(e.Step);
    }

    private void NavigateWizard(WallpaperWizardStep step)
    {
        if (_editorSession == null) return;
        if (step > WallpaperWizardStep.Background && !_editorSession.IsStepComplete(WallpaperWizardStep.Background))
            ToastManager.Show("小提示", "建议先选择一个背景，也可以稍后再回来设置。", ToastType.Info);
        _editorSession.GoToStep(step);
        if (step != WallpaperWizardStep.Content) _showWizardQuickStyle = false;
        UpdateWizardUi();
    }

    private void WizardPreviousButton_Click(object sender, RoutedEventArgs e)
    {
        if (_editorSession == null) return;
        NavigateWizard((WallpaperWizardStep)Math.Max(0, (int)_editorSession.WizardStep - 1));
    }

    private void WizardNextButton_Click(object sender, RoutedEventArgs e)
    {
        if (_editorSession == null) return;
        if (_editorSession.WizardStep == WallpaperWizardStep.Save)
            return;
        NavigateWizard((WallpaperWizardStep)Math.Min((int)WallpaperWizardStep.Save, (int)_editorSession.WizardStep + 1));
    }

    private async void WizardBackgroundPicker_ActionRequested(object? sender, WallpaperBackgroundActionEventArgs e)
    {
        if (_currentWallpaper == null) return;
        try
        {
            switch (e.Action)
            {
                case WallpaperBackgroundPickerAction.Image:
                    ChooseWizardBackgroundImage();
                    break;
                case WallpaperBackgroundPickerAction.Solid:
                    ChooseWizardSolidBackground();
                    break;
                case WallpaperBackgroundPickerAction.Gradient:
                    ChooseWizardGradientBackground();
                    break;
                case WallpaperBackgroundPickerAction.Analyze:
                    await AnalyzeWizardBackgroundAsync();
                    break;
            }
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperWizard.Background", ex);
            ToastManager.Show("背景设置失败", ex.Message, ToastType.Error);
        }
    }

    private void ChooseWizardBackgroundImage()
    {
        if (_currentWallpaper == null) return;
        var dialog = new OpenFileDialog
        {
            Title = "选择壁纸图片",
            Filter = LocalizationService.Translate("图片文件|*.jpg;*.jpeg;*.png;*.bmp;*.webp|所有文件|*.*")
        };
        if (dialog.ShowDialog(this) != true) return;

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(dialog.FileName, UriKind.Absolute);
        bitmap.EndInit();
        _currentWallpaper.BackgroundMode = WallpaperBackgroundMode.Image;
        _currentWallpaper.BackgroundImagePath = dialog.FileName;
        _currentWallpaper.BackgroundAssetId = null;
        _currentWallpaper.DesignWidth = bitmap.PixelWidth > 0 ? bitmap.PixelWidth : 1920;
        _currentWallpaper.DesignHeight = bitmap.PixelHeight > 0 ? bitmap.PixelHeight : 1080;
        ReloadWizardBackground();
        _wizardImageAnalysis = null;
        WizardBackgroundPicker.SetAnalysisHint("图片已加入草稿。点击分析后会推荐更适合放文字的区域。");
        MarkDirty();
    }

    private void ChooseWizardSolidBackground()
    {
        if (_currentWallpaper == null || !ColorPickerWindow.ShowDialog(out Color color)) return;
        _currentWallpaper.BackgroundMode = WallpaperBackgroundMode.Solid;
        _currentWallpaper.BackgroundColor1 = $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
        _currentWallpaper.BackgroundImagePath = null;
        _currentWallpaper.BackgroundAssetId = null;
        ReloadWizardBackground();
        _wizardImageAnalysis = null;
        MarkDirty();
    }

    private void ChooseWizardGradientBackground()
    {
        if (_currentWallpaper == null || !ColorPickerWindow.ShowDialog(out Color first)) return;
        if (!ColorPickerWindow.ShowDialog(out Color second)) return;
        _currentWallpaper.BackgroundMode = WallpaperBackgroundMode.LinearGradient;
        _currentWallpaper.BackgroundColor1 = $"#{first.A:X2}{first.R:X2}{first.G:X2}{first.B:X2}";
        _currentWallpaper.BackgroundColor2 = $"#{second.A:X2}{second.R:X2}{second.G:X2}{second.B:X2}";
        _currentWallpaper.BackgroundImagePath = null;
        _currentWallpaper.BackgroundAssetId = null;
        ReloadWizardBackground();
        _wizardImageAnalysis = null;
        MarkDirty();
    }

    private void WizardBackgroundPicker_RecentWallpaperRequested(object? sender, WallpaperRecentWallpaperEventArgs e)
    {
        if (_currentWallpaper == null) return;
        WallpaperState source = e.Wallpaper;
        _currentWallpaper.BackgroundMode = source.BackgroundMode;
        _currentWallpaper.BackgroundImageFitMode = source.BackgroundImageFitMode;
        _currentWallpaper.BackgroundImagePath = source.BackgroundImagePath;
        _currentWallpaper.BackgroundAssetId = source.BackgroundAssetId;
        _currentWallpaper.BackgroundColor1 = source.BackgroundColor1;
        _currentWallpaper.BackgroundColor2 = source.BackgroundColor2;
        _currentWallpaper.BackgroundGradientAngle = source.BackgroundGradientAngle;
        _currentWallpaper.DesignWidth = source.DesignWidth;
        _currentWallpaper.DesignHeight = source.DesignHeight;
        ReloadWizardBackground();
        _wizardImageAnalysis = null;
        MarkDirty();
    }

    private void WizardBackgroundPicker_FitModeRequested(object? sender, WallpaperImageFitModeEventArgs e)
    {
        if (_currentWallpaper == null || _currentWallpaper.BackgroundImageFitMode == e.Mode) return;
        _currentWallpaper.BackgroundImageFitMode = e.Mode;
        BackgroundImage.Stretch = e.Mode == WallpaperImageFitMode.Cover ? Stretch.UniformToFill : Stretch.Uniform;
        MarkDirty();
        RenderFinalPreview();
    }

    private void ReloadWizardBackground()
    {
        if (_currentWallpaper == null) return;
        string path = WallpaperService.ResolveAssetPath(_currentWallpaper.BackgroundImagePath, _currentWallpaper.BackgroundAssetId);
        BackgroundImage.Source = null;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            BackgroundImage.Source = bitmap;
        }
        ApplyEditorBackground(_currentWallpaper);
        BackgroundImage.Stretch = _currentWallpaper.BackgroundImageFitMode == WallpaperImageFitMode.Cover
            ? Stretch.UniformToFill
            : Stretch.Uniform;
        WizardBackgroundPicker.SetFitMode(
            _currentWallpaper.BackgroundImageFitMode,
            HasImageBackground(_currentWallpaper));
        CanvasBorder.Width = MainCanvas.Width = _currentWallpaper.DesignWidth;
        CanvasBorder.Height = MainCanvas.Height = _currentWallpaper.DesignHeight;
        RequestAutoFit();
        RenderCanvasElements();
    }

    private static bool HasImageBackground(WallpaperState wallpaper)
    {
        return wallpaper.BackgroundMode == WallpaperBackgroundMode.Image ||
               !string.IsNullOrWhiteSpace(wallpaper.BackgroundImagePath) ||
               !string.IsNullOrWhiteSpace(wallpaper.BackgroundAssetId);
    }

    private async Task AnalyzeWizardBackgroundAsync()
    {
        if (_currentWallpaper == null) return;
        string path = WallpaperService.ResolveAssetPath(_currentWallpaper.BackgroundImagePath, _currentWallpaper.BackgroundAssetId);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            ToastManager.Show("没有可分析的图片", "请先选择一张本地图片。", ToastType.Info);
            return;
        }

        WizardBackgroundPicker.SetAnalysisHint("正在本地分析图片，不会上传到网络……");
        _wizardImageAnalysis = await new WallpaperImageAnalysisService().AnalyzeForTargetAsync(
            path, _currentWallpaper.DesignWidth, _currentWallpaper.DesignHeight);
        WallpaperSafeTextZone? zone = _wizardImageAnalysis.SafeTextZones.FirstOrDefault();
        string zoneName = zone?.Name switch
        {
            "TopLeft" => "左上方", "TopRight" => "右上方", "CenterLeft" => "左侧",
            "Center" => "中央", "CenterRight" => "右侧", "BottomLeft" => "左下方",
            "BottomRight" => "右下方", _ => "留白区域"
        };
        WizardBackgroundPicker.SetAnalysisHint($"建议把主要文字放在{zoneName}，NewDesk 添加内容时会优先使用这里。");
    }

    private void WizardContentPicker_ContentRequested(object? sender, WallpaperContentRequestedEventArgs e) =>
        AddWizardContent(e.Kind);

    private void AddWizardContent(WallpaperWizardContentKind kind)
    {
        if (_currentWallpaper == null) return;
        if (kind == WallpaperWizardContentKind.DynamicData)
        {
            var dialog = new DynamicDataSourcePickerDialog { Owner = this };
            if (dialog.ShowDialog() != true || dialog.SelectedDataSource == null) return;
            PushUndoSnapshot();
            TextElementState dynamicElement = _wizardContentService.AddDataSource(_currentWallpaper, dialog.SelectedDataSource, _wizardImageAnalysis);
            SelectElement(dynamicElement);
        }
        else
        {
            PushUndoSnapshot();
            TextElementState element = _wizardContentService.Add(_currentWallpaper, kind, _wizardImageAnalysis);
            SelectElement(element);
        }
        _showWizardQuickStyle = true;
        RenderCanvasElements();
        MarkDirty();
    }

    private void WizardContentPicker_TemplateRequested(object? sender, WallpaperTemplateRequestedEventArgs e)
    {
        if (_currentWallpaper == null) return;
        PushUndoSnapshot();
        IReadOnlyList<TextElementState> added = _quickTemplateService.Apply(
            _currentWallpaper,
            e.Template,
            DynamicDataService.LoadSources(),
            _wizardImageAnalysis);
        if (added.Count == 0)
        {
            ToastManager.Show("模板已存在", "当前壁纸已经包含这个模板的主要内容。", ToastType.Info);
            return;
        }
        SelectElement(added[^1]);
        _showWizardQuickStyle = true;
        RenderCanvasElements();
        MarkDirty();
        ToastManager.Show("已添加模板", "模板内容已经自动排版，可继续自由调整。", ToastType.Success);
    }

    private void WizardSuggestionCard_ActionRequested(object? sender, WallpaperSuggestionActionEventArgs e)
    {
        if (_currentWallpaper == null) return;
        switch (e.Action)
        {
            case WallpaperWizardSuggestionAction.AddDate:
                AddWizardContent(WallpaperWizardContentKind.GregorianDate);
                break;
            case WallpaperWizardSuggestionAction.AddDynamicData:
                AddWizardContent(WallpaperWizardContentKind.DynamicData);
                break;
            case WallpaperWizardSuggestionAction.UseDarkText:
                PushUndoSnapshot();
                foreach (TextElementState element in _currentWallpaper.TextElements.Where(element => element.IsVisible))
                    element.Color = "#111111";
                RenderCanvasElements();
                MarkDirty();
                break;
            case WallpaperWizardSuggestionAction.RepairDynamicData:
                TextElementState? broken = _currentWallpaper.TextElements.FirstOrDefault(element =>
                    !string.IsNullOrWhiteSpace(element.DataSourceId) &&
                    DynamicDataService.LoadSources().Any(source => source.Id == element.DataSourceId &&
                        source.Health is DynamicDataSourceHealth.Broken or DynamicDataSourceHealth.NeedsLogin));
                SelectElement(broken);
                if (broken != null) WizardElementContextPanel_ChangeDynamicRequested(this, EventArgs.Empty);
                break;
            case WallpaperWizardSuggestionAction.ReviewLayout:
                NavigateWizard(WallpaperWizardStep.Style);
                break;
        }
    }

    private void ImproveWizardColorsAndFonts()
    {
        if (_currentWallpaper == null || _currentWallpaper.TextElements.Count == 0) return;
        PushUndoSnapshot();
        HashSet<string> fonts = Fonts.SystemFontFamilies.Select(font => font.Source)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (TextElementState element in _currentWallpaper.TextElements.Where(element => element.IsVisible))
        {
            element.Color = GetWizardAutomaticTextColor();
            if (!fonts.Contains(element.FontFamily)) element.FontFamily = "Microsoft YaHei";
        }
        RenderCanvasElements();
        MarkDirty();
        ToastManager.Show("已调整", "已根据背景优化文字颜色，并替换不可用字体。", ToastType.Success);
    }

    private void WizardQuickStylePanel_PositionRequested(object? sender, WallpaperQuickPositionEventArgs e)
    {
        if (_currentWallpaper == null || _selectedElement == null || _selectedElement.IsLocked) return;
        PushUndoSnapshot();
        const double margin = 64;
        (double width, double height) = GetElementSize(_selectedElement);
        double centerX = Math.Max(margin, (_currentWallpaper.DesignWidth - width) / 2);
        double right = Math.Max(margin, _currentWallpaper.DesignWidth - margin - width);
        double bottom = Math.Max(margin, _currentWallpaper.DesignHeight - margin - height);
        (_selectedElement.X, _selectedElement.Y) = e.Position switch
        {
            WallpaperQuickPosition.TopLeft => (margin, margin),
            WallpaperQuickPosition.TopCenter => (centerX, margin),
            WallpaperQuickPosition.TopRight => (right, margin),
            WallpaperQuickPosition.BottomLeft => (margin, bottom),
            WallpaperQuickPosition.BottomCenter => (centerX, bottom),
            _ => (right, bottom)
        };
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void WizardQuickStylePanel_SizeRequested(object? sender, WallpaperQuickSizeEventArgs e)
    {
        if (_selectedElement == null) return;
        PushUndoSnapshot();
        _selectedElement.FontSize = e.Size;
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void WizardQuickStylePanel_ColorRequested(object? sender, WallpaperQuickColorEventArgs e)
    {
        if (_selectedElement == null || _currentWallpaper == null) return;
        PushUndoSnapshot();
        _selectedElement.Color = e.Color == "Auto" ? GetWizardAutomaticTextColor() : e.Color;
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private string GetWizardAutomaticTextColor()
    {
        WallpaperSafeTextZone? zone = _wizardImageAnalysis?.SafeTextZones.FirstOrDefault();
        if (zone != null) return zone.RecommendedTextColor;
        if (_currentWallpaper?.BackgroundMode is WallpaperBackgroundMode.Solid or WallpaperBackgroundMode.LinearGradient)
        {
            Color color = ParseColor(_currentWallpaper.BackgroundColor1, Color.FromRgb(15, 23, 42));
            double luminance = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255d;
            return WallpaperAutomaticTextColorService.FromLuminance(luminance);
        }
        return "#FFFFFF";
    }

    private void EnterFocusMode(TextElementState element)
    {
        if (_editorSession == null) return;
        WallpaperFocusModeService.Enter(_editorSession, element);
        _selectedElement = element;
        _editorSession.GoToStep(WallpaperWizardStep.Style);
        _showWizardQuickStyle = false;
        RenderCanvasElements();
        UpdateWizardUi();
        WizardElementContextPanel.FocusContentEditor();
    }

    private void ExitFocusMode()
    {
        if (_editorSession?.FocusElementId == null) return;
        WallpaperFocusModeService.Exit(_editorSession);
        RenderCanvasElements();
        UpdateWizardUi();
    }

    private void WizardElementContextPanel_StyleRequested(object? sender, WallpaperElementStyleRequestEventArgs e)
    {
        if (_selectedElement == null || _currentWallpaper == null) return;
        if (_selectedElement.IsLocked && e.Action is WallpaperElementStyleAction.Position or WallpaperElementStyleAction.Coordinates)
            return;
        if (e.Action == WallpaperElementStyleAction.Content &&
            string.Equals(_selectedElement.Text, e.Value as string ?? string.Empty, StringComparison.Ordinal))
            return;

        PushUndoSnapshot();
        switch (e.Action)
        {
            case WallpaperElementStyleAction.Content:
                _selectedElement.Text = e.Value as string ?? string.Empty;
                break;
            case WallpaperElementStyleAction.FontFamily:
                _selectedElement.FontFamily = e.Value as string ?? _selectedElement.FontFamily;
                break;
            case WallpaperElementStyleAction.FontSize:
                _selectedElement.FontSize = Math.Clamp(Convert.ToDouble(e.Value), 8, 300);
                break;
            case WallpaperElementStyleAction.Color:
                if (e.Value as string == "Custom")
                {
                    if (!ColorPickerWindow.ShowDialog(out Color chosen)) return;
                    _selectedElement.Color = $"#{chosen.A:X2}{chosen.R:X2}{chosen.G:X2}{chosen.B:X2}";
                }
                else _selectedElement.Color = e.Value as string == "Auto" ? GetWizardAutomaticTextColor() : e.Value as string ?? _selectedElement.Color;
                break;
            case WallpaperElementStyleAction.Bold:
                _selectedElement.Bold = e.Value is true;
                break;
            case WallpaperElementStyleAction.Italic:
                _selectedElement.Italic = e.Value is true;
                break;
            case WallpaperElementStyleAction.Underline:
                _selectedElement.Underline = e.Value is true;
                break;
            case WallpaperElementStyleAction.Alignment:
                _selectedElement.Alignment = e.Value as string ?? _selectedElement.Alignment;
                break;
            case WallpaperElementStyleAction.Position when e.Value is WallpaperPositionPreset preset:
                ApplyPositionPreset(_selectedElement, preset);
                break;
            case WallpaperElementStyleAction.EffectPreset when e.Value is WallpaperEffectPreset effect:
                ApplyEffectPreset(_selectedElement, effect);
                break;
            case WallpaperElementStyleAction.Shadow:
                _selectedElement.ShadowEnabled = e.Value is true;
                break;
            case WallpaperElementStyleAction.Stroke:
                _selectedElement.StrokeEnabled = e.Value is true;
                break;
            case WallpaperElementStyleAction.Background:
                _selectedElement.BackgroundEnabled = e.Value is true;
                break;
            case WallpaperElementStyleAction.Coordinates when e.Value is ValueTuple<double, double> coordinates:
                WallpaperEditorElementFactory.TrySetPosition(_selectedElement, coordinates.Item1, coordinates.Item2);
                break;
            case WallpaperElementStyleAction.ZIndex:
                _selectedElement.ZIndex = Math.Max(0, Convert.ToInt32(e.Value));
                break;
            case WallpaperElementStyleAction.Lock:
                _selectedElement.IsLocked = e.Value is true;
                break;
            case WallpaperElementStyleAction.Visible:
                _selectedElement.IsVisible = e.Value is true;
                break;
        }
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void ApplyPositionPreset(TextElementState element, WallpaperPositionPreset preset)
    {
        if (_currentWallpaper == null) return;
        const double margin = 64;
        (double width, double height) = GetElementSize(element);
        double left = margin;
        double centerX = Math.Max(margin, (_currentWallpaper.DesignWidth - width) / 2);
        double right = Math.Max(margin, _currentWallpaper.DesignWidth - margin - width);
        double top = margin;
        double centerY = Math.Max(margin, (_currentWallpaper.DesignHeight - height) / 2);
        double bottom = Math.Max(margin, _currentWallpaper.DesignHeight - margin - height);
        (element.X, element.Y) = preset switch
        {
            WallpaperPositionPreset.TopLeft => (left, top),
            WallpaperPositionPreset.TopCenter => (centerX, top),
            WallpaperPositionPreset.TopRight => (right, top),
            WallpaperPositionPreset.CenterLeft => (left, centerY),
            WallpaperPositionPreset.Center => (centerX, centerY),
            WallpaperPositionPreset.CenterRight => (right, centerY),
            WallpaperPositionPreset.BottomLeft => (left, bottom),
            WallpaperPositionPreset.BottomCenter => (centerX, bottom),
            _ => (right, bottom)
        };
    }

    private static void ApplyEffectPreset(TextElementState element, WallpaperEffectPreset preset)
    {
        element.ShadowEnabled = preset is WallpaperEffectPreset.Clear or WallpaperEffectPreset.SoftShadow or WallpaperEffectPreset.InfoCard;
        element.StrokeEnabled = false;
        element.BackgroundEnabled = preset == WallpaperEffectPreset.InfoCard;
        element.ShadowOpacity = preset == WallpaperEffectPreset.SoftShadow ? 0.45 : 0.65;
        element.ShadowBlur = preset == WallpaperEffectPreset.SoftShadow ? 10 : 4;
        element.ShadowOffsetX = preset == WallpaperEffectPreset.None ? 0 : 2;
        element.ShadowOffsetY = preset == WallpaperEffectPreset.None ? 0 : 2;
        if (preset == WallpaperEffectPreset.InfoCard)
        {
            element.BackgroundColor = "#000000";
            element.BackgroundOpacity = 0.35;
            element.BackgroundPadding = 10;
        }
    }

    private void WizardElementContextPanel_ChangeDynamicRequested(object? sender, EventArgs e)
    {
        if (_selectedElement == null) return;
        if (LegacyWallpaperApiService.IsLegacyApi(_selectedElement))
        {
            ConfigureDynamicElementButton_Click(sender ?? WizardElementContextPanel, new RoutedEventArgs());
            return;
        }
        var dialog = new DynamicDataSourcePickerDialog { Owner = this };
        if (dialog.ShowDialog() != true || dialog.SelectedDataSource == null) return;
        PushUndoSnapshot();
        _selectedElement.DynamicType = "DataSource";
        _selectedElement.DataSourceId = dialog.SelectedDataSource.Id;
        _selectedElement.Text = "{API数据}";
        RenderCanvasElements();
        MarkDirty();
        _ = RefreshPreviewRenderContextAsync(_currentWallpaper!);
    }

    private void SetUndoManager(WallpaperUndoManager manager)
    {
        _undoManager.StateChanged -= UndoManager_StateChanged;
        _undoManager = manager;
        _undoManager.StateChanged += UndoManager_StateChanged;
        UpdateUndoRedoButtons();
    }

    private void UndoManager_StateChanged(object? sender, EventArgs e) => UpdateUndoRedoButtons();

    private async Task RefreshPreviewRenderContextAsync(WallpaperState state)
    {
        int version = ++_previewRenderContextVersion;
        try
        {
            var context = await WallpaperService.BuildRenderContextAsync(state, DynamicDataService.LoadSources());
            if (version != _previewRenderContextVersion || !ReferenceEquals(_currentWallpaper, state)) return;
            _previewRenderContext = context;
            RenderCanvasElements();
            if (_isPreviewMode || _editorSession?.WizardStep == WallpaperWizardStep.Review)
                RenderFinalPreview();
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperEditorWindow.RefreshPreviewRenderContext", ex);
        }
    }

    private void UpdateEmptyState()
    {
        EmptyCanvasState.Visibility = _wallpapers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CanvasBorder.Visibility = _wallpapers.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RenderCanvasElements()
    {
        if (_currentWallpaper == null) return;
        if (_inlineTextEditor != null && !_endingInlineTextEdit) return;
        RenderCanvasCallCount++;

        MainCanvas.Children.Clear();
        MainCanvas.Children.Add(VerticalGuideLine);
        MainCanvas.Children.Add(HorizontalGuideLine);
        MainCanvas.Children.Add(SelectionBorder);
        Canvas.SetZIndex(VerticalGuideLine, 9998);
        Canvas.SetZIndex(HorizontalGuideLine, 9998);

        // Phase 23: Omit invisible elements
        foreach (var element in _currentWallpaper.TextElements.Where(e => e.IsVisible).OrderBy(e => e.ZIndex))
        {
            var textBlock = CreateTextBlockForElement(element);
            Canvas.SetLeft(textBlock, element.X);
            Canvas.SetTop(textBlock, element.Y);
            Canvas.SetZIndex(textBlock, element.ZIndex);
            textBlock.Opacity = WallpaperFocusModeService.GetOpacity(_editorSession, element);
            textBlock.IsHitTestVisible = WallpaperFocusModeService.CanInteract(_editorSession, element);

            textBlock.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (!WallpaperFocusModeService.CanInteract(_editorSession, element)) return;
                if (_inlineTextEditor != null)
                {
                    CommitInlineTextEdit();
                    SelectElement(element);
                    TextBlock? refreshedVisual = FindCanvasTextVisual(element);
                    if (e.ClickCount >= 2 && !_isPreviewMode && refreshedVisual != null)
                        BeginInlineTextEdit(element, refreshedVisual);
                    return;
                }
                SelectElement(element);

                if (e.ClickCount >= 2 && !_isPreviewMode)
                {
                    BeginInlineTextEdit(element, textBlock);
                    return;
                }

                // Phase 23: Reject drag if element is locked
                if (!element.IsLocked)
                {
                    StartElementDrag(e, textBlock);
                }
            };
            textBlock.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (WallpaperFocusModeService.CanInteract(_editorSession, element))
                    ShowElementContextMenu(element, textBlock);
            };

            MainCanvas.Children.Add(textBlock);
        }

        UpdateSelectionBorder();
        UpdateLayersList();
    }

    private void BeginInlineTextEdit(TextElementState element, TextBlock visual)
    {
        if (_isPreviewMode) return;
        if (_inlineTextEditor != null)
        {
            if (ReferenceEquals(_inlineEditingElement, element))
            {
                _inlineTextEditor.Focus();
                return;
            }
            CommitInlineTextEdit();
        }

        visual.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        TextBox editor = WallpaperElementVisualFactory.CreateInlineEditor(element);
        editor.MinWidth = Math.Max(60, visual.DesiredSize.Width + 12);
        editor.MinHeight = Math.Max(24, visual.DesiredSize.Height + 8);
        double canvasWidth = double.IsFinite(MainCanvas.Width) && MainCanvas.Width > 0
            ? MainCanvas.Width
            : Math.Max(MainCanvas.ActualWidth, element.X + editor.MinWidth);
        double availableWidth = Math.Max(editor.MinWidth, canvasWidth - element.X + 4);
        editor.MaxWidth = availableWidth;
        editor.PreviewKeyDown += InlineTextEditor_PreviewKeyDown;
        editor.LostKeyboardFocus += InlineTextEditor_LostKeyboardFocus;
        LocalizationService.SetExclude(editor, true);

        _inlineTextEditor = editor;
        _inlineEditingElement = element;
        visual.Visibility = Visibility.Collapsed;
        SelectionBorder.Visibility = Visibility.Collapsed;
        Canvas.SetLeft(editor, Math.Max(0, element.X - 2));
        Canvas.SetTop(editor, Math.Max(0, element.Y - 2));
        Canvas.SetZIndex(editor, 10000);
        MainCanvas.Children.Add(editor);

        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!ReferenceEquals(_inlineTextEditor, editor)) return;
            editor.Focus();
            editor.SelectAll();
        }));
    }

    private void InlineTextEditor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelInlineTextEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            CommitInlineTextEdit();
            e.Handled = true;
        }
    }

    private void InlineTextEditor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!_endingInlineTextEdit) CommitInlineTextEdit();
    }

    private void CommitInlineTextEdit()
    {
        if (_inlineTextEditor == null || _inlineEditingElement == null || _endingInlineTextEdit) return;
        TextBox editor = _inlineTextEditor;
        TextElementState element = _inlineEditingElement;
        string editedText = editor.Text;
        EndInlineTextEdit();
        if (!string.Equals(element.Text, editedText, StringComparison.Ordinal))
        {
            PushUndoSnapshot();
            WallpaperInlineTextEditService.Apply(element, editedText);
            MarkDirty();
        }
        RenderCanvasElements();
        UpdatePropertiesPanel();
    }

    private void CancelInlineTextEdit()
    {
        if (_inlineTextEditor == null || _endingInlineTextEdit) return;
        EndInlineTextEdit();
        RenderCanvasElements();
        UpdatePropertiesPanel();
    }

    private void EndInlineTextEdit()
    {
        _endingInlineTextEdit = true;
        try
        {
            if (_inlineTextEditor != null)
            {
                _inlineTextEditor.PreviewKeyDown -= InlineTextEditor_PreviewKeyDown;
                _inlineTextEditor.LostKeyboardFocus -= InlineTextEditor_LostKeyboardFocus;
                MainCanvas.Children.Remove(_inlineTextEditor);
            }
            _inlineTextEditor = null;
            _inlineEditingElement = null;
        }
        finally
        {
            _endingInlineTextEdit = false;
        }
    }

    private void ShowElementContextMenu(TextElementState element, UIElement placementTarget)
    {
        var menu = new ContextMenu { PlacementTarget = placementTarget };
        var edit = new MenuItem { Header = "编辑" };
        edit.Click += (_, _) =>
        {
            SelectElement(element);
            if (_editorSession?.Mode == WallpaperEditorMode.Wizard) EnterFocusMode(element);
        };
        var duplicate = new MenuItem { Header = "复制" };
        duplicate.Click += (_, _) =>
        {
            PushUndoSnapshot();
            TextElementState copy = element.Clone();
            _currentWallpaper?.TextElements.Add(copy);
            SelectElement(copy);
            RenderCanvasElements();
            MarkDirty();
        };
        var moveUp = new MenuItem { Header = "上移一层" };
        moveUp.Click += (_, _) =>
        {
            PushUndoSnapshot();
            element.ZIndex++;
            RenderCanvasElements();
            MarkDirty();
        };
        var moveDown = new MenuItem { Header = "下移一层" };
        moveDown.Click += (_, _) =>
        {
            PushUndoSnapshot();
            element.ZIndex = Math.Max(0, element.ZIndex - 1);
            RenderCanvasElements();
            MarkDirty();
        };
        var locked = new MenuItem { Header = element.IsLocked ? "解锁" : "锁定" };
        locked.Click += (_, _) =>
        {
            PushUndoSnapshot();
            element.IsLocked = !element.IsLocked;
            RenderCanvasElements();
            MarkDirty();
        };
        var hidden = new MenuItem { Header = "隐藏" };
        hidden.Click += (_, _) =>
        {
            PushUndoSnapshot();
            element.IsVisible = false;
            RenderCanvasElements();
            MarkDirty();
        };
        var delete = new MenuItem { Header = "删除" };
        delete.Click += (_, _) =>
        {
            SelectElement(element);
            DeleteElementButton_Click(this, new RoutedEventArgs());
        };
        menu.Items.Add(edit);
        menu.Items.Add(duplicate);
        menu.Items.Add(new Separator());
        menu.Items.Add(moveUp);
        menu.Items.Add(moveDown);
        menu.Items.Add(locked);
        menu.Items.Add(hidden);
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);
        menu.IsOpen = true;
    }

    private TextBlock CreateTextBlockForElement(TextElementState element)
    {
        string text = WallpaperTextRenderer.ResolveElementText(element, _previewRenderContext);
        TextBlock textBlock = WallpaperElementVisualFactory.CreateTextBlock(element, text);
        if (string.Equals(element.DynamicType, "DataSource", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(element.DataSourceId))
        {
            TutorialTarget.SetId(textBlock, "wallpaper.element.dynamic");
            TutorialTarget.SetContextId(textBlock, element.DataSourceId);
        }
        LocalizationService.SetExclude(textBlock, true);
        return textBlock;
    }

    private void SelectElement(TextElementState? element)
    {
        _selectedElement = element;
        if (_editorSession != null) _editorSession.SelectedElementId = element?.Id;
        UpdateSelectionBorder();
        UpdatePropertiesPanel();
        if (_editorSession?.Mode == WallpaperEditorMode.Wizard)
        {
            if (_editorSession.WizardStep == WallpaperWizardStep.Content && element != null)
                _showWizardQuickStyle = true;
            if (_editorSession.WizardStep is WallpaperWizardStep.Content or WallpaperWizardStep.Style)
                UpdateWizardUi();
        }
    }

    private void UpdateSelectionBorder()
    {
        if (_selectedElement == null || !_selectedElement.IsVisible || _isPreviewMode)
        {
            SelectionBorder.Visibility = Visibility.Collapsed;
            return;
        }

        TextBlock? target = FindCanvasTextVisual(_selectedElement);

        if (target != null)
        {
            SelectionBorder.Visibility = Visibility.Visible;
            Canvas.SetLeft(SelectionBorder, _selectedElement.X - 4);
            Canvas.SetTop(SelectionBorder, _selectedElement.Y - 4);
            Canvas.SetZIndex(SelectionBorder, 9999);

            target.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            SelectionBorder.Width = Math.Max(20, target.DesiredSize.Width + 8);
            SelectionBorder.Height = Math.Max(20, target.DesiredSize.Height + 8);
        }
        else
        {
            SelectionBorder.Visibility = Visibility.Collapsed;
        }
    }

    private TextBlock? FindCanvasTextVisual(TextElementState element) =>
        MainCanvas.Children.OfType<TextBlock>().FirstOrDefault(textBlock => ReferenceEquals(textBlock.Tag, element));

    private void StartElementDrag(MouseButtonEventArgs e, UIElement visualElement)
    {
        if (_selectedElement == null || _selectedElement.IsLocked || _isPreviewMode) return;

        _isDraggingElement = true;
        _dragHasMoved = false;
        _draggedVisualElement = visualElement;
        _dragStartPoint = e.GetPosition(MainCanvas);
        _dragStartElementX = _selectedElement.X;
        _dragStartElementY = _selectedElement.Y;
        (_draggedElementWidth, _draggedElementHeight) = GetElementSize(_selectedElement);
        _dragAlignmentBoxes = _currentWallpaper?.TextElements
            .Where(element => element.IsVisible && element.Id != _selectedElement.Id)
            .Select(element =>
            {
                (double width, double height) = GetElementSize(element);
                return new WallpaperElementLayoutBox(element.Id, element.X, element.Y, width, height);
            }).ToList() ?? [];

        Mouse.Capture(MainCanvas);
        MainCanvas.MouseMove += MainCanvas_MouseMove;
        MainCanvas.MouseLeftButtonUp += MainCanvas_MouseLeftButtonUp;
    }

    // Phase 24: Direct visual positioning on MouseMove without full canvas re-renders!
    private void MainCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isDraggingElement && _selectedElement != null && _draggedVisualElement != null)
        {
            Point current = e.GetPosition(MainCanvas);
            double deltaX = current.X - _dragStartPoint.X;
            double deltaY = current.Y - _dragStartPoint.Y;

            double requestedX = Math.Max(0, _dragStartElementX + deltaX);
            double requestedY = Math.Max(0, _dragStartElementY + deltaY);
            WallpaperAlignmentResult aligned = _alignmentGuideService.Snap(
                requestedX,
                requestedY,
                _draggedElementWidth,
                _draggedElementHeight,
                _currentWallpaper?.DesignWidth ?? MainCanvas.Width,
                _currentWallpaper?.DesignHeight ?? MainCanvas.Height,
                _dragAlignmentBoxes);
            double newX = aligned.X;
            double newY = aligned.Y;

            if (!_dragHasMoved &&
                (Math.Abs(newX - _selectedElement.X) > 0.01 || Math.Abs(newY - _selectedElement.Y) > 0.01))
            {
                PushUndoSnapshot();
                _dragHasMoved = true;
            }

            if (!WallpaperEditorElementFactory.TrySetPosition(_selectedElement, newX, newY)) return;

            Canvas.SetLeft(_draggedVisualElement, newX);
            Canvas.SetTop(_draggedVisualElement, newY);
            Canvas.SetLeft(SelectionBorder, newX - 4);
            Canvas.SetTop(SelectionBorder, newY - 4);
            UpdateAlignmentGuides(aligned);

            _updatingPositionFromDrag = true;
            try
            {
                PositionXTextBox.Text = Math.Round(newX).ToString();
                PositionYTextBox.Text = Math.Round(newY).ToString();
            }
            finally
            {
                _updatingPositionFromDrag = false;
            }
        }
    }

    private void MainCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingElement)
        {
            _isDraggingElement = false;
            _draggedVisualElement = null;
            Mouse.Capture(null);
            MainCanvas.MouseMove -= MainCanvas_MouseMove;
            MainCanvas.MouseLeftButtonUp -= MainCanvas_MouseLeftButtonUp;
            HideAlignmentGuides();
            if (_dragHasMoved) MarkDirty();
            _dragHasMoved = false;
        }
    }

    private void UpdateAlignmentGuides(WallpaperAlignmentResult result)
    {
        if (_currentWallpaper == null || _isPreviewMode)
        {
            HideAlignmentGuides();
            return;
        }
        if (result.VerticalGuide.HasValue)
        {
            VerticalGuideLine.X1 = VerticalGuideLine.X2 = result.VerticalGuide.Value;
            VerticalGuideLine.Y1 = 0;
            VerticalGuideLine.Y2 = _currentWallpaper.DesignHeight;
            VerticalGuideLine.Visibility = Visibility.Visible;
        }
        else VerticalGuideLine.Visibility = Visibility.Collapsed;

        if (result.HorizontalGuide.HasValue)
        {
            HorizontalGuideLine.X1 = 0;
            HorizontalGuideLine.X2 = _currentWallpaper.DesignWidth;
            HorizontalGuideLine.Y1 = HorizontalGuideLine.Y2 = result.HorizontalGuide.Value;
            HorizontalGuideLine.Visibility = Visibility.Visible;
        }
        else HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    private void HideAlignmentGuides()
    {
        VerticalGuideLine.Visibility = Visibility.Collapsed;
        HorizontalGuideLine.Visibility = Visibility.Collapsed;
    }

    private void UpdatePropertiesPanel()
    {
        _isInitializing = true;
        try
        {
            if (_selectedElement == null)
            {
                SelectedElementTag.Text = "● 未选中任何元素";
                DeleteElementButton.IsEnabled = false;
                ContentTextBox.Text = "";
                PositionXTextBox.Text = "0";
                PositionYTextBox.Text = "0";
                DynamicDataPropertiesCard.Visibility = Visibility.Collapsed;
                bool editMode = EditTabRadio?.IsChecked != false;
                PropertiesScrollViewer.Visibility = Visibility.Collapsed;
                EmptyPropertiesState.Visibility = editMode ? Visibility.Visible : Visibility.Collapsed;
                return;
            }

            DeleteElementButton.IsEnabled = true;
            EmptyPropertiesState.Visibility = Visibility.Collapsed;
            PropertiesScrollViewer.Visibility = EditTabRadio?.IsChecked != false
                ? Visibility.Visible
                : Visibility.Collapsed;
            SelectedElementTag.Text = $"● {_selectedElement.Text}";

            FontFamilyComboBox.SelectedItem = _selectedElement.FontFamily;
            FontSizeSlider.Value = _selectedElement.FontSize;
            FontSizeTextBox.Text = _selectedElement.FontSize.ToString();

            BoldToggle.IsChecked = _selectedElement.Bold;
            ItalicToggle.IsChecked = _selectedElement.Italic;
            UnderlineToggle.IsChecked = _selectedElement.Underline;

            AlignLeftRadio.IsChecked = _selectedElement.Alignment == "Left";
            AlignCenterRadio.IsChecked = _selectedElement.Alignment == "Center";
            AlignRightRadio.IsChecked = _selectedElement.Alignment == "Right";

            PositionXTextBox.Text = Math.Round(_selectedElement.X).ToString();
            PositionYTextBox.Text = Math.Round(_selectedElement.Y).ToString();

            ShadowCheckBox.IsChecked = _selectedElement.ShadowEnabled;
            StrokeCheckBox.IsChecked = _selectedElement.StrokeEnabled;
            BackgroundCheckBox.IsChecked = _selectedElement.BackgroundEnabled;

            ContentTextBox.Text = _selectedElement.Text;
            UpdateDynamicDataProperties(_selectedElement);
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void UpdateDynamicDataProperties(TextElementState element)
    {
        bool isDataSource = element.DynamicType == "DataSource" || !string.IsNullOrWhiteSpace(element.DataSourceId);
        bool isLegacyApi = element.DynamicType == "Api" ||
                           (element.Text.Contains("{API数据}", StringComparison.Ordinal) && !isDataSource);

        DynamicDataPropertiesCard.Visibility = isDataSource || isLegacyApi
            ? Visibility.Visible
            : Visibility.Collapsed;
        if (DynamicDataPropertiesCard.Visibility != Visibility.Visible) return;

        if (isDataSource)
        {
            DynamicDataSource? source = DynamicDataService.LoadSources()
                .FirstOrDefault(item => string.Equals(item.Id, element.DataSourceId, StringComparison.Ordinal));
            DynamicElementKindText.Text = "新版动态数据源";
            ConfigureDynamicElementButton.Content = "配置当前动态数据源";
            DynamicSourceSummaryText.Text = source == null
                ? "当前元素引用的数据源不存在。点击下方按钮可选择或重新配置数据源。"
                : $"数据源：{source.Name}　转换：{GetTransformModeLabel(source.TransformMode)}";
            return;
        }

        DynamicElementKindText.Text = "API 动态文本";
        ConfigureDynamicElementButton.Content = "配置 API 提取与数据转换";
        string endpoint = string.IsNullOrWhiteSpace(element.ApiUrl) ? "尚未配置 API 地址" : "API 地址已配置";
        DynamicSourceSummaryText.Text = $"{endpoint}　转换：{GetLegacyTransformModeLabel(element)}";
    }

    private static string GetTransformModeLabel(DynamicDataTransformMode mode) => mode switch
    {
        DynamicDataTransformMode.ByteSize => "自动换算 B / KB / MB / GB",
        DynamicDataTransformMode.Script => "安全转换脚本",
        _ => "直接显示"
    };

    private static string GetLegacyTransformModeLabel(TextElementState element)
    {
        if (!string.IsNullOrWhiteSpace(element.ApiTransformScript) ||
            element.ApiFormatting?.Contains("转换脚本", StringComparison.OrdinalIgnoreCase) == true)
            return "安全转换脚本";
        if (element.ApiFormatting?.Contains("B -> MB/GB", StringComparison.OrdinalIgnoreCase) == true)
            return "自动换算 B / KB / MB / GB";
        return "直接显示";
    }

    private void ConfigureDynamicElementButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement == null) return;

        bool isDataSource = _selectedElement.DynamicType == "DataSource" ||
                            !string.IsNullOrWhiteSpace(_selectedElement.DataSourceId);
        if (isDataSource)
        {
            var configurationWindow = new Window
            {
                Title = "动态数据源配置",
                Width = 920,
                Height = 780,
                MinWidth = 760,
                MinHeight = 620,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = (Brush)FindResource("WindowBackground"),
                Content = new DynamicInfoView(_selectedElement.DataSourceId)
            };
            configurationWindow.ShowDialog();
            UpdatePropertiesPanel();
            _ = RefreshPreviewRenderContextAsync(_currentWallpaper!);
            return;
        }

        if (_currentWallpaper == null) return;
        string serializedSnapshot = JsonSerializer.Serialize(_currentWallpaper.TextElements);
        var dialog = new ApiDataWizardWindow(_selectedElement) { Owner = this };
        if (dialog.ShowDialog() != true) return;

        var snapshot = JsonSerializer.Deserialize<List<TextElementState>>(serializedSnapshot);
        if (snapshot != null) _undoManager.PushSnapshot(snapshot);
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
        _ = RefreshPreviewRenderContextAsync(_currentWallpaper);
    }

    private void AddElement(TextElementState element)
    {
        if (_currentWallpaper == null) return;

        PushUndoSnapshot();
        _currentWallpaper.TextElements.Add(element);
        SelectElement(element);
        RenderCanvasElements();
        MarkDirty();
    }

    private void AddGregorianDateButton_Click(object sender, RoutedEventArgs e)
        => AddWizardContent(WallpaperWizardContentKind.GregorianDate);

    private void AddLunarDateButton_Click(object sender, RoutedEventArgs e)
        => AddWizardContent(WallpaperWizardContentKind.LunarDate);

    private void AddDayOfWeekButton_Click(object sender, RoutedEventArgs e)
        => AddWizardContent(WallpaperWizardContentKind.DayOfWeek);

    // Phase 22: Dynamic Data Source Picker
    private void AddApiDataButton_Click(object sender, RoutedEventArgs e)
        => AddWizardContent(WallpaperWizardContentKind.DynamicData);

    private void AddCustomTextButton_Click(object sender, RoutedEventArgs e)
        => AddWizardContent(WallpaperWizardContentKind.CustomText);

    private async void AutoLayoutButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentWallpaper == null) return;
        int editableCount = _currentWallpaper.TextElements.Count(element => element.IsVisible && !element.IsLocked);
        if (editableCount == 0)
        {
            ToastManager.Show("没有可排版的元素", "请先添加文字，或解锁需要自动调整的元素。", ToastType.Info);
            return;
        }

        WallpaperState targetWallpaper = _currentWallpaper;
        WallpaperAutoLayoutStyle style = SelectedAutoLayoutStyle();
        AutoLayoutButton.IsEnabled = false;
        try
        {
            WallpaperImageAnalysisResult? analysis = await EnsureAutoLayoutImageAnalysisAsync(targetWallpaper);
            if (!ReferenceEquals(_currentWallpaper, targetWallpaper)) return;
            PushUndoSnapshot();
            WallpaperAutoLayoutResult result = _autoLayoutService.Apply(
                targetWallpaper, style, analysis, _previewRenderContext);
            RenderCanvasElements();
            UpdatePropertiesPanel();
            MarkDirty();

            string styleName = AutoLayoutStyleComboBox.SelectedItem is ComboBoxItem item
                ? item.Content?.ToString() ?? style.ToString()
                : style.ToString();
            ToastManager.Show(
                "一键排版完成",
                $"已按“{styleName}”风格调整 {result.ArrangedCount} 个元素；锁定的 {result.SkippedLockedCount} 个元素保持不变。",
                ToastType.Success);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperEditorWindow.AutoLayout", ex);
            ToastManager.Show("排版失败", $"无法分析或调整当前壁纸：{ex.Message}", ToastType.Error);
        }
        finally
        {
            AutoLayoutButton.IsEnabled = true;
        }
    }

    private WallpaperAutoLayoutStyle SelectedAutoLayoutStyle()
    {
        string? value = (AutoLayoutStyleComboBox.SelectedItem as ComboBoxItem)?.Tag as string;
        return Enum.TryParse(value, ignoreCase: true, out WallpaperAutoLayoutStyle style)
            ? style
            : WallpaperAutoLayoutStyle.Minimal;
    }

    private async Task<WallpaperImageAnalysisResult?> EnsureAutoLayoutImageAnalysisAsync(WallpaperState wallpaper)
    {
        if (_wizardImageAnalysis != null) return _wizardImageAnalysis;
        if (!HasImageBackground(wallpaper)) return null;

        string path = WallpaperService.ResolveAssetPath(
            wallpaper.BackgroundImagePath,
            wallpaper.BackgroundAssetId);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;

        WallpaperImageAnalysisResult analysis = await new WallpaperImageAnalysisService().AnalyzeForTargetAsync(
            path,
            wallpaper.DesignWidth,
            wallpaper.DesignHeight);
        if (ReferenceEquals(_currentWallpaper, wallpaper)) _wizardImageAnalysis = analysis;
        return analysis;
    }

    private void PushUndoSnapshot()
    {
        if (_currentWallpaper != null)
        {
            _undoManager.PushSnapshot(_currentWallpaper);
        }
    }

    private void UndoButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentWallpaper == null) return;
        WallpaperState? prev = _undoManager.Undo(_currentWallpaper);
        if (prev != null)
        {
            ApplyWallpaperHistoryState(prev);
            MarkDirty();
        }
    }

    private void RedoButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentWallpaper == null) return;
        WallpaperState? next = _undoManager.Redo(_currentWallpaper);
        if (next != null)
        {
            ApplyWallpaperHistoryState(next);
            MarkDirty();
        }
    }

    private void ApplyWallpaperHistoryState(WallpaperState restored)
    {
        if (_editorSession == null) return;
        Guid? selectedId = _selectedElement?.Id ?? _editorSession.SelectedElementId;
        _editorSession.ReplaceWorkingWallpaper(restored, markDirty: true, clearUndo: false);
        _currentWallpaper = _editorSession.WorkingWallpaper;
        _selectedElement = selectedId.HasValue
            ? _currentWallpaper.TextElements.FirstOrDefault(element => element.Id == selectedId.Value)
            : null;
        _editorSession.SelectedElementId = _selectedElement?.Id;
        ReloadWizardBackground();
        UpdatePropertiesPanel();
    }

    private void UpdateUndoRedoButtons()
    {
        UndoButton.IsEnabled = _undoManager.CanUndo;
        RedoButton.IsEnabled = _undoManager.CanRedo;
    }

    private void MarkDirty()
    {
        _isDirty = true;
        _editorSession?.MarkDirty();
        UpdateWindowTitle();
        if (_editorSession?.Mode == WallpaperEditorMode.Wizard) UpdateWizardUi();
        else UpdateAdvancedDynamicRefreshControls();
    }

    private void UpdateWindowTitle()
    {
        string name = _currentWallpaper?.Name ?? "新建壁纸";
        Title = _isDirty ? $"NewDesk 桌面编辑器 - {name} *" : $"NewDesk 桌面编辑器 - {name}";
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentWallpaper();
    }

    private void ApplyEditorBackground(WallpaperState state)
    {
        if (state.BackgroundMode == WallpaperBackgroundMode.LinearGradient)
        {
            Color first = ParseColor(state.BackgroundColor1, Color.FromRgb(15, 23, 42));
            Color second = ParseColor(state.BackgroundColor2, Color.FromRgb(30, 41, 59));
            double radians = state.BackgroundGradientAngle * Math.PI / 180;
            double x = Math.Cos(radians) * 0.5;
            double y = Math.Sin(radians) * 0.5;
            CanvasBorder.Background = new LinearGradientBrush(first, second, new Point(0.5 - x, 0.5 - y), new Point(0.5 + x, 0.5 + y));
        }
        else
        {
            CanvasBorder.Background = new SolidColorBrush(ParseColor(state.BackgroundColor1, Color.FromRgb(15, 23, 42)));
        }
    }

    private static Color ParseColor(string value, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(value); }
        catch { return fallback; }
    }

    // Phase 27: Save wallpapers via WallpaperService
    private bool SaveCurrentWallpaper()
    {
        CommitInlineTextEdit();
        var materializedAssets = new List<(WallpaperState Wallpaper, string? OldPath, string? OldAssetId, string NewAssetId)>();
        WallpaperState? originalSnapshot = _editorSession == null
            ? null
            : WallpaperEditorSession.DeepClone(_editorSession.OriginalWallpaper);
        try
        {
            SynchronizeCurrentWallpaperDynamicSources();
            _editorSession?.Commit();
            if (_editorSession != null && !_wallpapers.Contains(_editorSession.OriginalWallpaper))
                _wallpapers.Add(_editorSession.OriginalWallpaper);
            foreach (WallpaperState wallpaper in _wallpapers.Where(wallpaper =>
                         !string.IsNullOrWhiteSpace(wallpaper.BackgroundImagePath) &&
                         string.IsNullOrWhiteSpace(wallpaper.BackgroundAssetId)))
            {
                OperationResult<string> assetResult = WallpaperService.SaveWallpaperAsset(wallpaper.BackgroundImagePath!);
                if (!assetResult.IsSuccess || string.IsNullOrWhiteSpace(assetResult.Value))
                    throw assetResult.Exception ?? new IOException(assetResult.Message);
                materializedAssets.Add((wallpaper, wallpaper.BackgroundImagePath, wallpaper.BackgroundAssetId, assetResult.Value));
                wallpaper.BackgroundAssetId = assetResult.Value;
                wallpaper.BackgroundImagePath = null;
            }

            var res = WallpaperService.SaveWallpapers(_wallpapers);
            if (res.IsSuccess)
            {
                HasSavedChanges = true;
                Guid? selectedId = _selectedElement?.Id;
                if (_editorSession != null)
                {
                    _editorSession.ReplaceWorkingWallpaper(_editorSession.OriginalWallpaper, markDirty: false);
                    _currentWallpaper = _editorSession.WorkingWallpaper;
                    _selectedElement = selectedId.HasValue
                        ? _currentWallpaper.TextElements.FirstOrDefault(element => element.Id == selectedId.Value)
                        : null;
                    ApplyEditorBackground(_currentWallpaper);
                    BackgroundImage.Stretch = _currentWallpaper.BackgroundImageFitMode == WallpaperImageFitMode.Cover
                        ? Stretch.UniformToFill
                        : Stretch.Uniform;
                    RenderCanvasElements();
                    UpdatePropertiesPanel();
                    _updatingWallpaperSelectors = true;
                    RefreshWizardWallpaperSelector(_editorSession.OriginalWallpaper);
                    _updatingWallpaperSelectors = false;
                }
                _isDirty = false;
                UpdateWindowTitle();
                AppSettings currentSettings = SettingsService.LoadSettings();
                if (_currentWallpaper != null &&
                    string.Equals(currentSettings.CurrentWallpaperName, _currentWallpaper.Name, StringComparison.Ordinal))
                    WallpaperService.StartAutoRefresh(_currentWallpaper);
                ToastManager.Show("保存成功", "壁纸配置已保存！", ToastType.Success);
                TutorialEventHub.Publish(TutorialEvents.WallpaperSaved,
                    new Dictionary<string, string> { ["WallpaperName"] = _currentWallpaper?.Name ?? string.Empty });
                return true;
            }
            throw res.Exception ?? new IOException(res.Message);
        }
        catch (Exception ex)
        {
            if (_editorSession != null && originalSnapshot != null)
            {
                WallpaperEditorSession.CopyState(originalSnapshot, _editorSession.OriginalWallpaper);
                _editorSession.MarkDirty();
                _isDirty = true;
            }
            foreach (var materialized in materializedAssets)
            {
                materialized.Wallpaper.BackgroundImagePath = materialized.OldPath;
                materialized.Wallpaper.BackgroundAssetId = materialized.OldAssetId;
                WallpaperService.DeleteWallpaperAsset(materialized.NewAssetId);
            }
            ToastManager.Show("保存错误", ex.Message, ToastType.Error);
            return false;
        }
    }

    private void SynchronizeCurrentWallpaperDynamicSources()
    {
        if (_currentWallpaper == null || _currentWallpaper.RefreshIntervalMinutes <= 0) return;
        List<DynamicDataSource> sources = DynamicDataService.LoadSources();
        if (!WallpaperDynamicRefreshPolicy.SynchronizeBoundSources(
                _currentWallpaper,
                sources,
                _currentWallpaper.RefreshIntervalMinutes)) return;
        OperationResult result = DynamicDataService.SaveSources(sources);
        if (!result.IsSuccess)
            ToastManager.Show("刷新设置未完全保存", result.Message, ToastType.Warning);
    }

    private async void ApplyToDesktopButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentWallpaper == null) return;

        if (!SaveCurrentWallpaper()) return;
        try
        {
            var result = await GenerateWallpaperMatchingPreviewAsync(_currentWallpaper);
            if (result.IsSuccess)
            {
                var settings = SettingsService.LoadSettings();
                settings.CurrentWallpaperName = _currentWallpaper.Name;
                SettingsService.SaveSettings(settings);
                WallpaperService.StartAutoRefresh(_currentWallpaper);
                ToastManager.Show("应用成功", $"“{_currentWallpaper.Name}”已成功设为当前 Windows 桌面壁纸。", ToastType.Success);
                TutorialEventHub.Publish(TutorialEvents.WallpaperApplied,
                    new Dictionary<string, string> { ["WallpaperName"] = _currentWallpaper.Name });
            }
            else
            {
                ToastManager.Show("应用失败", result.Message, ToastType.Error);
            }
        }
        catch (Exception ex)
        {
            ToastManager.Show("应用失败", ex.Message, ToastType.Error);
        }
    }

    private async Task<OperationResult> GenerateWallpaperMatchingPreviewAsync(WallpaperState state)
    {
        var renderContext = await WallpaperService.BuildRenderContextAsync(
            state,
            DynamicDataService.LoadSources());
        if (ReferenceEquals(_currentWallpaper, state))
        {
            _previewRenderContextVersion++;
            _previewRenderContext = renderContext;
            RenderCanvasElements();
        }
        return await WallpaperService.GenerateAndSetWallpaperAsync(state, renderContext);
    }

    // Phase 20 & 21: Import background image with WallpaperService.SaveWallpaperAsset
    private void ImportImageButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new OpenFileDialog
            {
                Filter = LocalizationService.Translate("图片文件 (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp")
            };

            if (dialog.ShowDialog() == true)
            {
                var assetResult = WallpaperService.SaveWallpaperAsset(dialog.FileName);
                if (!assetResult.IsSuccess || string.IsNullOrEmpty(assetResult.Value))
                {
                    ToastManager.Show("导入错误", assetResult.Message, ToastType.Error);
                    return;
                }
                string assetId = assetResult.Value;
                string assetPath = WallpaperService.GetAssetPath(assetId);

                double width = 1920;
                double height = 1080;
                try
                {
                    var bmp = BitmapFrame.Create(new Uri(assetPath), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    if (bmp.PixelWidth > 0 && bmp.PixelHeight > 0)
                    {
                        width = bmp.PixelWidth;
                        height = bmp.PixelHeight;
                    }
                }
                catch { }

                string name = Path.GetFileNameWithoutExtension(dialog.FileName);
                var newState = new WallpaperState
                {
                    Name = name,
                    BackgroundImagePath = assetPath,
                    BackgroundAssetId = assetId,
                    DesignWidth = width,
                    DesignHeight = height
                };

                _wallpapers.Add(newState);
                SelectWallpaper(newState);
                SaveCurrentWallpaper();
                FilterWallpaperList();
            }
        }
        catch (Exception ex)
        {
            ToastManager.Show("导入错误", ex.Message, ToastType.Error);
        }
    }

    private void DeleteElementButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentWallpaper != null && _selectedElement != null)
        {
            if (_selectedElement.IsLocked)
            {
                ToastManager.Show("元素已锁定", "请先解锁，再删除这个元素。", ToastType.Info);
                return;
            }
            PushUndoSnapshot();
            bool wasFocused = _editorSession?.FocusElementId == _selectedElement.Id;
            _currentWallpaper.TextElements.Remove(_selectedElement);
            if (wasFocused && _editorSession != null) WallpaperFocusModeService.Exit(_editorSession);
            SelectElement(null);
            RenderCanvasElements();
            MarkDirty();
        }
    }

    private void FontProperty_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing || _selectedElement == null) return;
        PushUndoSnapshot();
        _selectedElement.FontFamily = FontFamilyComboBox.SelectedItem?.ToString() ?? "Microsoft YaHei";
        RenderCanvasElements();
        MarkDirty();
    }

    private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing || _selectedElement == null) return;
        _selectedElement.FontSize = Math.Round(FontSizeSlider.Value);
        FontSizeTextBox.Text = _selectedElement.FontSize.ToString();
        RenderCanvasElements();
        MarkDirty();
    }

    private void FontSizeTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing || _selectedElement == null) return;
        if (double.TryParse(FontSizeTextBox.Text, out double size))
        {
            PushUndoSnapshot();
            _selectedElement.FontSize = Math.Clamp(size, 8, 300);
            RenderCanvasElements();
            MarkDirty();
        }
    }

    private void TextFormat_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _selectedElement == null) return;
        PushUndoSnapshot();
        _selectedElement.Bold = BoldToggle.IsChecked == true;
        _selectedElement.Italic = ItalicToggle.IsChecked == true;
        _selectedElement.Underline = UnderlineToggle.IsChecked == true;
        RenderCanvasElements();
        MarkDirty();
    }

    private void ColorPickerButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement == null) return;
        if (ColorPickerWindow.ShowDialog(out Color newColor))
        {
            PushUndoSnapshot();
            _selectedElement.Color = $"#{newColor.A:X2}{newColor.R:X2}{newColor.G:X2}{newColor.B:X2}";
            RenderCanvasElements();
            MarkDirty();
        }
    }

    private void Align_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _selectedElement == null) return;
        PushUndoSnapshot();
        if (AlignLeftRadio.IsChecked == true) _selectedElement.Alignment = "Left";
        else if (AlignCenterRadio.IsChecked == true) _selectedElement.Alignment = "Center";
        else if (AlignRightRadio.IsChecked == true) _selectedElement.Alignment = "Right";
        RenderCanvasElements();
        MarkDirty();
    }

    private void Position_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing || _updatingPositionFromDrag || _selectedElement == null || _selectedElement.IsLocked) return;
        if (double.TryParse(PositionXTextBox.Text, out double x) && double.TryParse(PositionYTextBox.Text, out double y))
        {
            if (!WallpaperEditorElementFactory.TrySetPosition(_selectedElement, x, y)) return;
            UpdateSelectedVisualPosition();
            MarkDirty();
        }
    }

    private void UpdateSelectedVisualPosition()
    {
        if (_selectedElement == null) return;
        var visual = MainCanvas.Children.OfType<TextBlock>().FirstOrDefault(item => ReferenceEquals(item.Tag, _selectedElement));
        if (visual != null)
        {
            Canvas.SetLeft(visual, _selectedElement.X);
            Canvas.SetTop(visual, _selectedElement.Y);
        }
        UpdateSelectionBorder();
    }

    // Phase 25: Exact alignment math using element size measurement
    private (double Width, double Height) GetElementSize(TextElementState elem)
    {
        var tb = CreateTextBlockForElement(elem);
        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return (tb.DesiredSize.Width, tb.DesiredSize.Height);
    }

    private void QuickAlignLeft_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement == null || _selectedElement.IsLocked) return;
        PushUndoSnapshot();
        _selectedElement.X = 0;
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void QuickAlignCenterH_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement == null || _selectedElement.IsLocked || _currentWallpaper == null) return;
        PushUndoSnapshot();
        var (w, _) = GetElementSize(_selectedElement);
        _selectedElement.X = Math.Max(0, (_currentWallpaper.DesignWidth - w) / 2);
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void QuickAlignRight_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement == null || _selectedElement.IsLocked || _currentWallpaper == null) return;
        PushUndoSnapshot();
        var (w, _) = GetElementSize(_selectedElement);
        _selectedElement.X = Math.Max(0, _currentWallpaper.DesignWidth - w);
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void QuickAlignTop_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement == null || _selectedElement.IsLocked) return;
        PushUndoSnapshot();
        _selectedElement.Y = 0;
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void QuickAlignCenterV_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement == null || _selectedElement.IsLocked || _currentWallpaper == null) return;
        PushUndoSnapshot();
        var (_, h) = GetElementSize(_selectedElement);
        _selectedElement.Y = Math.Max(0, (_currentWallpaper.DesignHeight - h) / 2);
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void QuickAlignBottom_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement == null || _selectedElement.IsLocked || _currentWallpaper == null) return;
        PushUndoSnapshot();
        var (_, h) = GetElementSize(_selectedElement);
        _selectedElement.Y = Math.Max(0, _currentWallpaper.DesignHeight - h);
        RenderCanvasElements();
        UpdatePropertiesPanel();
        MarkDirty();
    }

    private void EffectCheckBox_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || _selectedElement == null) return;
        PushUndoSnapshot();
        _selectedElement.ShadowEnabled = ShadowCheckBox.IsChecked == true;
        _selectedElement.StrokeEnabled = StrokeCheckBox.IsChecked == true;
        _selectedElement.BackgroundEnabled = BackgroundCheckBox.IsChecked == true;
        RenderCanvasElements();
        MarkDirty();
    }

    private void ContentTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing || _selectedElement == null) return;
        _selectedElement.Text = ContentTextBox.Text;
        RenderCanvasElements();
        MarkDirty();
    }

    private void TabRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (PropertiesScrollViewer == null || LayersPanelContainer == null || EmptyPropertiesState == null) return;
        if (EditTabRadio.IsChecked == true)
        {
            PropertiesScrollViewer.Visibility = _selectedElement == null ? Visibility.Collapsed : Visibility.Visible;
            EmptyPropertiesState.Visibility = _selectedElement == null ? Visibility.Visible : Visibility.Collapsed;
            LayersPanelContainer.Visibility = Visibility.Collapsed;
        }
        else
        {
            PropertiesScrollViewer.Visibility = Visibility.Collapsed;
            EmptyPropertiesState.Visibility = Visibility.Collapsed;
            LayersPanelContainer.Visibility = Visibility.Visible;
            UpdateLayersList();
        }
    }

    private void UpdateLayersList()
    {
        if (_currentWallpaper == null) return;
        LayersListBox.ItemsSource = null;
        LayersListBox.ItemsSource = _currentWallpaper.TextElements.OrderByDescending(e => e.ZIndex).ToList();
    }

    private void LayersListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LayersListBox.SelectedItem is TextElementState elem)
        {
            SelectElement(elem);
        }
    }

    private void MoveLayerUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is TextElementState elem)
        {
            PushUndoSnapshot();
            elem.ZIndex++;
            RenderCanvasElements();
            MarkDirty();
        }
    }

    private void MoveLayerDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is TextElementState elem)
        {
            PushUndoSnapshot();
            elem.ZIndex = Math.Max(0, elem.ZIndex - 1);
            RenderCanvasElements();
            MarkDirty();
        }
    }

    private void ToggleLayerVisibility_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TextElementState element }) return;
        PushUndoSnapshot();
        element.IsVisible = !element.IsVisible;
        RenderCanvasElements();
        MarkDirty();
    }

    private void ToggleLayerLock_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TextElementState element }) return;
        PushUndoSnapshot();
        element.IsLocked = !element.IsLocked;
        RenderCanvasElements();
        MarkDirty();
    }

    private void ZoomSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ZoomText == null || CanvasBorder == null) return;
        if (!_updatingZoomFromAutoFit && !_isInitializing)
        {
            _autoFitCanvas = false;
            UpdateZoomFitButtonState();
        }
        _zoomFactor = ZoomSlider.Value / 100.0;
        ZoomText.Text = $"{Math.Round(ZoomSlider.Value)}%";

        var transform = new ScaleTransform(_zoomFactor, _zoomFactor);
        CanvasBorder.LayoutTransform = transform;
    }

    private void ZoomOutButton_Click(object sender, RoutedEventArgs e)
    {
        _autoFitCanvas = false;
        UpdateZoomFitButtonState();
        ZoomSlider.Value = Math.Max(ZoomSlider.Minimum, ZoomSlider.Value - 15);
    }

    private void ZoomInButton_Click(object sender, RoutedEventArgs e)
    {
        _autoFitCanvas = false;
        UpdateZoomFitButtonState();
        ZoomSlider.Value = Math.Min(ZoomSlider.Maximum, ZoomSlider.Value + 15);
    }

    private void ZoomFitButton_Click(object sender, RoutedEventArgs e)
    {
        _autoFitCanvas = true;
        FitToScreen();
    }

    private void FitToScreen()
    {
        if (_currentWallpaper == null || CanvasScrollViewer == null) return;
        double viewportWidth = CanvasScrollViewer.ViewportWidth;
        double viewportHeight = CanvasScrollViewer.ViewportHeight;
        if (!double.IsFinite(viewportWidth) || viewportWidth <= 0)
            viewportWidth = CanvasScrollViewer.ActualWidth > 0 ? CanvasScrollViewer.ActualWidth : 800;
        if (!double.IsFinite(viewportHeight) || viewportHeight <= 0)
            viewportHeight = CanvasScrollViewer.ActualHeight > 0 ? CanvasScrollViewer.ActualHeight : 500;

        double fitScale = WallpaperCanvasFitCalculator.CalculateScale(
            _currentWallpaper.DesignWidth,
            _currentWallpaper.DesignHeight,
            viewportWidth,
            viewportHeight);
        _updatingZoomFromAutoFit = true;
        try
        {
            ZoomSlider.Value = Math.Clamp(fitScale * 100.0, ZoomSlider.Minimum, ZoomSlider.Maximum);
        }
        finally
        {
            _updatingZoomFromAutoFit = false;
        }
        UpdateZoomFitButtonState();
    }

    private void CanvasScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e) => RequestAutoFit();

    private void RequestAutoFit()
    {
        if (!_autoFitCanvas || _fitRequestPending) return;
        _fitRequestPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            _fitRequestPending = false;
            if (_autoFitCanvas) FitToScreen();
        }));
    }

    private void UpdateZoomFitButtonState()
    {
        if (ZoomFitButton == null) return;
        ZoomFitButton.Content = _autoFitCanvas ? "✓ 适应窗口" : "适应窗口";
        ZoomFitButton.ToolTip = _autoFitCanvas
            ? "正在自动跟随编辑区域大小"
            : "自动跟随编辑区域大小";
    }

    private void AlignLeftCanvas_Click(object sender, RoutedEventArgs e) => QuickAlignLeft_Click(sender, e);
    private void AlignCenterCanvas_Click(object sender, RoutedEventArgs e) => QuickAlignCenterH_Click(sender, e);
    private void AlignRightCanvas_Click(object sender, RoutedEventArgs e) => QuickAlignRight_Click(sender, e);

    private void PreviewButton_Click(object sender, RoutedEventArgs e)
    {
        _isPreviewMode = PreviewButton.IsChecked == true;
        WizardPreviewButton.IsChecked = _isPreviewMode;
        if (_isPreviewMode) HideAlignmentGuides();
        UpdateSelectionBorder();
        UpdateFinalPreviewVisibility();
    }

    private void CanvasContainer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_inlineTextEditor != null) CommitInlineTextEdit();
        if (_editorSession?.FocusElementId != null) return;
        if (e.Source == CanvasContainerGrid || e.Source == MainCanvas || e.Source == BackgroundImage)
        {
            SelectElement(null);
        }
    }

    private void WallpaperListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (WallpaperListBox.SelectedItem is WallpaperState selected)
        {
            SelectWallpaper(selected);
        }
    }

    private void WallpaperSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        FilterWallpaperList();
    }

    private void ClearWallpaperSearchButton_Click(object sender, RoutedEventArgs e)
    {
        WallpaperSearchTextBox.Clear();
        WallpaperSearchTextBox.Focus();
    }

    private void RotationSettings_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        var settings = SettingsService.LoadSettings();
        settings.IsWallpaperRotationEnabled = EnableRotationCheckBox.IsChecked == true;
        settings.WallpaperRotationMode = RotationModeComboBox.SelectedIndex == 0 ? WallpaperRotationMode.Sequential : WallpaperRotationMode.Random;

        settings.WallpaperRotationIntervalMinutes = RotationIntervalComboBox.SelectedIndex switch
        {
            0 => 5,
            1 => 10,
            2 => 15,
            3 => 30,
            4 => 60,
            5 => 120,
            _ => 15
        };

        SettingsService.SaveSettings(settings);
    }

    private void UpdateAdvancedDynamicRefreshControls()
    {
        if (_currentWallpaper == null) return;
        bool hasDynamicContent = WallpaperDynamicRefreshPolicy.HasDynamicContent(_currentWallpaper);
        AdvancedDynamicRefreshSection.Visibility = hasDynamicContent ? Visibility.Visible : Visibility.Collapsed;
        AdvancedDynamicRefreshSeparator.Visibility = hasDynamicContent ? Visibility.Visible : Visibility.Collapsed;

        _updatingDynamicRefreshControls = true;
        try
        {
            bool enabled = hasDynamicContent && _currentWallpaper.RefreshIntervalMinutes > 0;
            AdvancedEnableDynamicRefreshCheckBox.IsChecked = enabled;
            AdvancedDynamicRefreshOptions.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            int interval = _currentWallpaper.RefreshIntervalMinutes > 0
                ? _currentWallpaper.RefreshIntervalMinutes
                : WallpaperDynamicRefreshPolicy.DefaultRefreshIntervalMinutes;
            ComboBoxItem? match = AdvancedDynamicRefreshIntervalComboBox.Items
                .OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), interval.ToString(), StringComparison.Ordinal));
            if (match == null)
            {
                match = new ComboBoxItem { Content = $"{interval} 分钟（当前）", Tag = interval.ToString() };
                AdvancedDynamicRefreshIntervalComboBox.Items.Add(match);
            }
            AdvancedDynamicRefreshIntervalComboBox.SelectedItem = match;
        }
        finally
        {
            _updatingDynamicRefreshControls = false;
        }
    }

    private void AdvancedDynamicRefreshCheckBox_Click(object sender, RoutedEventArgs e) =>
        ApplyAdvancedDynamicRefreshSelection();

    private void AdvancedDynamicRefreshIntervalComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ApplyAdvancedDynamicRefreshSelection();

    private void ApplyAdvancedDynamicRefreshSelection()
    {
        if (_isInitializing || _updatingDynamicRefreshControls || _currentWallpaper == null) return;
        int interval = 0;
        if (AdvancedEnableDynamicRefreshCheckBox.IsChecked == true)
        {
            interval = int.TryParse(
                (AdvancedDynamicRefreshIntervalComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(),
                out int selectedMinutes)
                ? selectedMinutes
                : WallpaperDynamicRefreshPolicy.DefaultRefreshIntervalMinutes;
        }
        AdvancedDynamicRefreshOptions.Visibility = interval > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_currentWallpaper.RefreshIntervalMinutes == interval) return;
        PushUndoSnapshot();
        _currentWallpaper.RefreshIntervalMinutes = interval;
        MarkDirty();
    }

    private void WallpaperMoreMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is WallpaperState targetState)
        {
            var cm = new ContextMenu
            {
                PlacementTarget = btn,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
            };

            var renameItem = new MenuItem { Header = "✏ 重命名" };
            renameItem.Click += (s, ev) =>
            {
                var dialog = new InputDialog("重命名壁纸", "请输入新的壁纸名称：", targetState.Name) { Owner = this };
                if (dialog.ShowDialog() == true && !string.IsNullOrEmpty(dialog.InputText))
                {
                    targetState.Name = dialog.InputText;
                    SaveCurrentWallpaper();
                    FilterWallpaperList();
                }
            };

            var duplicateItem = new MenuItem { Header = "📋 复制壁纸" };
            duplicateItem.Click += (s, ev) =>
            {
                WallpaperState copyState = WallpaperEditorSession.DeepClone(targetState);
                copyState.BuiltInId = null;
                copyState.Name = $"{targetState.Name} (副本)";
                copyState.TextElements = targetState.TextElements.Select(element => element.Clone()).ToList();
                _wallpapers.Add(copyState);
                SaveCurrentWallpaper();
                FilterWallpaperList();
            };

            var applyItem = new MenuItem { Header = "↻ 设为当前壁纸" };
            applyItem.Click += async (s, ev) =>
            {
                SelectWallpaper(targetState);
                var result = await GenerateWallpaperMatchingPreviewAsync(targetState);
                ToastManager.Show(result.IsSuccess ? "成功" : "失败", result.IsSuccess ? $"已设置壁纸“{targetState.Name}”。" : result.Message, result.IsSuccess ? ToastType.Success : ToastType.Error);
            };

            var deleteItem = new MenuItem { Header = "🗑 删除壁纸" };
            deleteItem.Click += (s, ev) =>
            {
                var confirm = new ConfirmDialog("删除壁纸", $"确定要删除“{targetState.Name}”吗？", isDanger: true) { Owner = this };
                if (confirm.ShowDialog() == true)
                {
                    _wallpapers.Remove(targetState);
                    SaveCurrentWallpaper();
                    FilterWallpaperList();
                }
            };

            cm.Items.Add(renameItem);
            cm.Items.Add(duplicateItem);
            cm.Items.Add(applyItem);
            cm.Items.Add(new Separator());
            cm.Items.Add(deleteItem);

            cm.IsOpen = true;
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (_inlineTextEditor?.IsKeyboardFocusWithin == true)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S)
            {
                CommitInlineTextEdit();
                SaveCurrentWallpaper();
                e.Handled = true;
            }
            return;
        }
        if (e.Key == Key.Escape)
        {
            if (_editorSession?.FocusElementId != null) ExitFocusMode();
            else SelectElement(null);
            e.Handled = true;
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.Z)
            {
                UndoButton_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.Y)
            {
                RedoButton_Click(sender, e);
                e.Handled = true;
            }
            else if (e.Key == Key.S)
            {
                SaveCurrentWallpaper();
                e.Handled = true;
            }
            else if (e.Key == Key.D && _selectedElement != null)
            {
                AddElement(_selectedElement.Clone());
                e.Handled = true;
            }
            else if (e.Key == Key.D0)
            {
                _autoFitCanvas = true;
                FitToScreen();
                e.Handled = true;
            }
            else if (e.Key == Key.D1)
            {
                _autoFitCanvas = false;
                UpdateZoomFitButtonState();
                ZoomSlider.Value = 100;
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Delete && _selectedElement != null)
        {
            DeleteElementButton_Click(sender, e);
            e.Handled = true;
        }
        else if (_selectedElement != null && !_selectedElement.IsLocked)
        {
            double step = Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1;
            bool movementKey = e.Key is Key.Left or Key.Right or Key.Up or Key.Down;
            if (movementKey) PushUndoSnapshot();
            (double width, double height) = GetElementSize(_selectedElement);
            double maxX = Math.Max(0, (_currentWallpaper?.DesignWidth ?? 1920) - width);
            double maxY = Math.Max(0, (_currentWallpaper?.DesignHeight ?? 1080) - height);
            if (e.Key == Key.Left) { _selectedElement.X = Math.Max(0, _selectedElement.X - step); e.Handled = true; }
            else if (e.Key == Key.Right) { _selectedElement.X = Math.Min(maxX, _selectedElement.X + step); e.Handled = true; }
            else if (e.Key == Key.Up) { _selectedElement.Y = Math.Max(0, _selectedElement.Y - step); e.Handled = true; }
            else if (e.Key == Key.Down) { _selectedElement.Y = Math.Min(maxY, _selectedElement.Y + step); e.Handled = true; }

            if (e.Handled)
            {
                RenderCanvasElements();
                UpdatePropertiesPanel();
                MarkDirty();
            }
        }
    }

    private bool PromptSaveUnsavedChanges()
    {
        if (!_isDirty) return true;
        var dialog = new UnsavedChangesDialog { Owner = this };
        dialog.ShowDialog();
        return dialog.Choice switch
        {
            UnsavedChangesChoice.Save => SaveCurrentWallpaper(),
            UnsavedChangesChoice.Discard => true,
            _ => false
        };
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        CommitInlineTextEdit();
        if (_isDirty)
        {
            e.Cancel = !PromptSaveUnsavedChanges();
        }
    }
}
