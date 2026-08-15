using System.Windows;

namespace NewDesk.Services.Tutorials;

public static class TutorialTarget
{
    public static readonly DependencyProperty IdProperty = DependencyProperty.RegisterAttached(
        "Id", typeof(string), typeof(TutorialTarget), new PropertyMetadata(null, OnChanged));
    public static readonly DependencyProperty ContextIdProperty = DependencyProperty.RegisterAttached(
        "ContextId", typeof(string), typeof(TutorialTarget), new PropertyMetadata(null, OnChanged));
    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.RegisterAttached(
        "Description", typeof(string), typeof(TutorialTarget), new PropertyMetadata(null));

    public static void SetId(DependencyObject target, string? value) => target.SetValue(IdProperty, value);
    public static string? GetId(DependencyObject target) => target.GetValue(IdProperty) as string;
    public static void SetContextId(DependencyObject target, string? value) => target.SetValue(ContextIdProperty, value);
    public static string? GetContextId(DependencyObject target) => target.GetValue(ContextIdProperty) as string;
    public static void SetDescription(DependencyObject target, string? value) => target.SetValue(DescriptionProperty, value);
    public static string? GetDescription(DependencyObject target) => target.GetValue(DescriptionProperty) as string;

    private static void OnChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is FrameworkElement element) TutorialTargetRegistry.Current.Track(element);
    }
}
