using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace NewDesk.Services;

public sealed record SupportedLanguage(string CultureName, string NativeName, string FlowDirection = "LTR");

public static class LocalizationService
{
    public static readonly DependencyProperty ExcludeProperty = DependencyProperty.RegisterAttached(
        "Exclude",
        typeof(bool),
        typeof(LocalizationService),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    private static readonly IReadOnlyList<SupportedLanguage> Languages = LoadLanguages();

    private static readonly ConditionalWeakTable<DependencyObject, ElementState> ElementStates = new();
    private static readonly HashSet<string> UserDataBindingNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Name", "Title", "Value", "Text", "Content", "Description", "Notes", "UserName", "Password",
        "LastCachedValue", "InputText", "SelectedText", "WallpaperName", "NativeName", "DisplayName", "SourceDisplayName"
    };
    private static Dictionary<string, string> _catalog = new(StringComparer.Ordinal);
    private static List<TemplateTranslation> _templates = [];
    private static List<KeyValuePair<string, string>> _segments = [];
    private static bool _initialized;

    public static event EventHandler? LanguageChanged;
    public static IReadOnlyList<SupportedLanguage> SupportedLanguages => Languages;
    public static string CurrentLanguage { get; private set; } = "zh-CN";

    public static void SetExclude(DependencyObject target, bool value) => target.SetValue(ExcludeProperty, value);
    public static bool GetExclude(DependencyObject target) => (bool)target.GetValue(ExcludeProperty);

    public static void Initialize(string? cultureName)
    {
        if (!_initialized)
        {
            EventManager.RegisterClassHandler(
                typeof(FrameworkElement),
                FrameworkElement.LoadedEvent,
                new RoutedEventHandler(Element_Loaded),
                handledEventsToo: true);
            _initialized = true;
        }
        ApplyLanguage(NormalizeCulture(cultureName), notify: false);
    }

    public static void SetLanguage(string? cultureName)
    {
        string normalized = NormalizeCulture(cultureName);
        if (string.Equals(normalized, CurrentLanguage, StringComparison.OrdinalIgnoreCase)) return;
        ApplyLanguage(normalized, notify: true);
    }

    public static string Translate(string? source)
    {
        if (string.IsNullOrEmpty(source) || CurrentLanguage == "zh-CN") return source ?? string.Empty;
        if (_catalog.TryGetValue(source, out string? direct)) return direct;

        foreach (TemplateTranslation template in _templates)
        {
            Match match = template.Pattern.Match(source);
            if (!match.Success) continue;
            object[] values = match.Groups.Cast<Group>().Skip(1).Select(group => (object)group.Value).ToArray();
            try { return string.Format(CultureInfo.CurrentCulture, template.Target, values); }
            catch (FormatException) { return template.Target; }
        }
        if (Regex.IsMatch(source, "[\\u3400-\\u9fff]"))
        {
            string composed = source;
            foreach ((string key, string value) in _segments)
                if (composed.Contains(key, StringComparison.Ordinal)) composed = composed.Replace(key, value, StringComparison.Ordinal);
            if (!string.Equals(composed, source, StringComparison.Ordinal)) return composed;
        }
        return source;
    }

    public static void LocalizeTree(DependencyObject? root)
    {
        if (root == null) return;
        var visited = new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance);
        LocalizeRecursive(root, visited);
    }

    public static string NormalizeCulture(string? cultureName)
    {
        if (string.IsNullOrWhiteSpace(cultureName)) return "zh-CN";
        SupportedLanguage? exact = Languages.FirstOrDefault(language =>
            string.Equals(language.CultureName, cultureName, StringComparison.OrdinalIgnoreCase));
        if (exact != null) return exact.CultureName;
        string neutral = cultureName.Split('-', '_')[0];
        return Languages.FirstOrDefault(language => language.CultureName.StartsWith(neutral + "-", StringComparison.OrdinalIgnoreCase))?.CultureName
               ?? "zh-CN";
    }

    private static IReadOnlyList<SupportedLanguage> LoadLanguages()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Localization", "languages.json");
        try
        {
            if (File.Exists(path))
            {
                var manifests = JsonSerializer.Deserialize<List<LanguageManifest>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (manifests is { Count: > 0 })
                    return manifests.Where(item => !string.IsNullOrWhiteSpace(item.Culture) && !string.IsNullOrWhiteSpace(item.NativeName))
                        .Select(item => new SupportedLanguage(item.Culture, item.NativeName, item.FlowDirection ?? "LTR")).ToList();
            }
        }
        catch (Exception ex) { AppDataPath.LogError("LocalizationService.LoadLanguages", ex); }
        return
        [
            new("zh-CN", "简体中文"), new("zh-TW", "繁體中文"), new("en-US", "English"),
            new("ja-JP", "日本語"), new("ko-KR", "한국어"), new("fr-FR", "Français"),
            new("de-DE", "Deutsch"), new("es-ES", "Español")
        ];
    }

    private sealed class LanguageManifest
    {
        public string Culture { get; set; } = string.Empty;
        public string NativeName { get; set; } = string.Empty;
        public string? FlowDirection { get; set; }
    }

    private static void ApplyLanguage(string cultureName, bool notify)
    {
        CurrentLanguage = cultureName;
        CultureInfo culture = CultureInfo.GetCultureInfo(cultureName);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        LoadCatalog(cultureName);

        if (Application.Current != null)
        {
            foreach (Window window in Application.Current.Windows) LocalizeTree(window);
        }
        if (notify) LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    private static void LoadCatalog(string cultureName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Localization", $"strings.{cultureName}.json");
        try
        {
            string json = File.ReadAllText(path);
            _catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new(StringComparer.Ordinal);
        }
        catch (Exception ex)
        {
            _catalog = new(StringComparer.Ordinal);
            AppDataPath.LogError("LocalizationService.LoadCatalog", ex);
        }

        _templates = _catalog
            .Where(pair => Regex.IsMatch(pair.Key, @"\{\d+\}"))
            .Select(pair => TemplateTranslation.Create(pair.Key, pair.Value))
            .Where(template => template != null)
            .Cast<TemplateTranslation>()
            .OrderByDescending(template => template.SourceLength)
            .ToList();
        _segments = _catalog
            .Where(pair => !Regex.IsMatch(pair.Key, @"\{\d+\}") && Regex.IsMatch(pair.Key, "[\\u3400-\\u9fff]"))
            .OrderByDescending(pair => pair.Key.Length)
            .ToList();
    }

    private static void Element_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element) return;
        element.Dispatcher.BeginInvoke(
            () => LocalizeTree(element),
            DispatcherPriority.Loaded);
    }

    private static void LocalizeRecursive(DependencyObject current, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(current)) return;
        LocalizeObject(current);

        if (current is FrameworkElement or FrameworkContentElement)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(current))
                if (child is DependencyObject dependencyChild) LocalizeRecursive(dependencyChild, visited);
        }
        if (current is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            int count = VisualTreeHelper.GetChildrenCount(current);
            for (int i = 0; i < count; i++) LocalizeRecursive(VisualTreeHelper.GetChild(current, i), visited);
        }
        if (current is ContextMenu menu)
        {
            foreach (object item in menu.Items)
                if (item is DependencyObject dependencyItem) LocalizeRecursive(dependencyItem, visited);
        }
        if (current is ListView { View: GridView gridView })
        {
            foreach (GridViewColumn column in gridView.Columns) LocalizeRecursive(column, visited);
        }
    }

    private static void LocalizeObject(DependencyObject target)
    {
        if (GetExclude(target)) return;
        switch (target)
        {
            case TextBlock:
                TranslateProperty(target, TextBlock.TextProperty);
                break;
            case Run:
                TranslateProperty(target, Run.TextProperty);
                break;
            case GridViewColumn:
                TranslateProperty(target, GridViewColumn.HeaderProperty);
                break;
        }
        if (target is ContentControl) TranslateProperty(target, ContentControl.ContentProperty);
        if (target is HeaderedContentControl) TranslateProperty(target, HeaderedContentControl.HeaderProperty);
        if (target is Window) TranslateProperty(target, Window.TitleProperty);
        TranslateProperty(target, ToolTipService.ToolTipProperty);
    }

    private static void TranslateProperty(DependencyObject target, DependencyProperty property)
    {
        if (ShouldExcludeBinding(target, property)) return;
        AttachWatcher(target, property);
        object currentValue = target.GetValue(property);
        if (currentValue is not string current || string.IsNullOrWhiteSpace(current)) return;

        ElementState state = ElementStates.GetOrCreateValue(target);
        PropertyState propertyState = state.Properties.GetValueOrDefault(property) ?? new PropertyState();
        state.Properties[property] = propertyState;
        if (propertyState.Updating) return;

        if (propertyState.Original == null ||
            (!string.Equals(current, propertyState.LastApplied, StringComparison.Ordinal) &&
             !string.Equals(current, propertyState.Original, StringComparison.Ordinal)))
        {
            propertyState.Original = current;
        }

        string translated = Translate(propertyState.Original);
        propertyState.LastApplied = translated;
        if (string.Equals(current, translated, StringComparison.Ordinal)) return;
        propertyState.Updating = true;
        try
        {
            target.SetCurrentValue(property, translated);
            if (target is Button button && property == ContentControl.ContentProperty)
            {
                double recommended = Math.Clamp(translated.Length * 7.5 + 34, 72, 240);
                if (button.MinWidth < recommended) button.MinWidth = recommended;
            }
        }
        finally { propertyState.Updating = false; }
    }

    private static void AttachWatcher(DependencyObject target, DependencyProperty property)
    {
        if (target is not FrameworkElement && target is not FrameworkContentElement) return;
        ElementState state = ElementStates.GetOrCreateValue(target);
        if (state.Watchers.Any(watcher => watcher.Property == property)) return;
        DependencyPropertyDescriptor? descriptor = DependencyPropertyDescriptor.FromProperty(property, target.GetType());
        if (descriptor == null) return;
        EventHandler handler = (_, _) => TranslateProperty(target, property);
        descriptor.AddValueChanged(target, handler);
        state.Watchers.Add(new PropertyWatcher(property, descriptor, handler));
        if (state.UnloadHandlerAttached) return;
        RoutedEventHandler unloaded = (_, _) => DetachWatchers(target);
        state.UnloadedHandler = unloaded;
        state.UnloadHandlerAttached = true;
        if (target is FrameworkElement element) element.Unloaded += unloaded;
        else if (target is FrameworkContentElement contentElement) contentElement.Unloaded += unloaded;
    }

    private static void DetachWatchers(DependencyObject target)
    {
        if (!ElementStates.TryGetValue(target, out ElementState? state)) return;
        foreach (PropertyWatcher watcher in state.Watchers)
            watcher.Descriptor.RemoveValueChanged(target, watcher.Handler);
        state.Watchers.Clear();
        if (state.UnloadedHandler != null)
        {
            if (target is FrameworkElement element) element.Unloaded -= state.UnloadedHandler;
            else if (target is FrameworkContentElement contentElement) contentElement.Unloaded -= state.UnloadedHandler;
        }
        state.UnloadedHandler = null;
        state.UnloadHandlerAttached = false;
    }

    private static bool ShouldExcludeBinding(DependencyObject target, DependencyProperty property)
    {
        BindingExpression? expression = BindingOperations.GetBindingExpression(target, property);
        string? path = expression?.ParentBinding.Path?.Path;
        if (string.IsNullOrWhiteSpace(path)) return false;
        string leaf = path.Split('.').Last();
        return UserDataBindingNames.Contains(leaf);
    }

    private sealed class ElementState
    {
        public Dictionary<DependencyProperty, PropertyState> Properties { get; } = [];
        public List<PropertyWatcher> Watchers { get; } = [];
        public RoutedEventHandler? UnloadedHandler { get; set; }
        public bool UnloadHandlerAttached { get; set; }
    }

    private sealed record PropertyWatcher(
        DependencyProperty Property,
        DependencyPropertyDescriptor Descriptor,
        EventHandler Handler);

    private sealed class PropertyState
    {
        public string? Original { get; set; }
        public string? LastApplied { get; set; }
        public bool Updating { get; set; }
    }

    private sealed record TemplateTranslation(Regex Pattern, string Target, int SourceLength)
    {
        public static TemplateTranslation? Create(string source, string target)
        {
            string pattern = Regex.Escape(source);
            int placeholderCount = 0;
            pattern = Regex.Replace(pattern, @"\\\{\d+\}", _ =>
            {
                placeholderCount++;
                return "(.+?)";
            });
            if (placeholderCount == 0) return null;
            try { return new TemplateTranslation(new Regex("^" + pattern + "$", RegexOptions.Compiled | RegexOptions.Singleline), target, source.Length); }
            catch (ArgumentException) { return null; }
        }
    }
}
