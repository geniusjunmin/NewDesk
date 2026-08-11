using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;

namespace NewDesk.Controls;

public sealed class WallpaperDiagnosticActionEventArgs(WallpaperDiagnosticIssue? issue) : EventArgs
{
    public WallpaperDiagnosticIssue? Issue { get; } = issue;
}

public partial class WallpaperReviewPanel : UserControl
{
    public event EventHandler<WallpaperDiagnosticActionEventArgs>? IssueActionRequested;
    public event EventHandler? AutoFixAllRequested;
    public event EventHandler? RerunRequested;

    public WallpaperReviewPanel() => InitializeComponent();

    public void SetReport(WallpaperDiagnosticReport report)
    {
        IssuesItemsControl.ItemsSource = report.Issues;
        DetailsItemsControl.ItemsSource = report.Issues;
        SuccessCard.Visibility = report.Issues.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SummaryText.Text = report.Issues.Count == 0
            ? "没有发现问题。"
            : $"发现 {report.Issues.Count} 个建议，其中 {report.Issues.Count(issue => issue.Severity == WallpaperDiagnosticSeverity.Error)} 个需要处理。";
        AutoFixAllButton.Visibility = report.Issues.Any(issue => issue.CanAutoFix)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void IssueActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WallpaperDiagnosticIssue issue })
            IssueActionRequested?.Invoke(this, new WallpaperDiagnosticActionEventArgs(issue));
    }

    private void AutoFixAllButton_Click(object sender, RoutedEventArgs e) => AutoFixAllRequested?.Invoke(this, EventArgs.Empty);
    private void RerunButton_Click(object sender, RoutedEventArgs e) => RerunRequested?.Invoke(this, EventArgs.Empty);
}
