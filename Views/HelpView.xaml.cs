using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using NewDesk.Services;
using NewDesk.Services.Tutorials;
using NewDesk.Dialogs;

namespace NewDesk.Views;

public partial class HelpView : UserControl
{
    public HelpView()
    {
        InitializeComponent();
        LocalizationService.LocalizeTree(this);
        Loaded += (_, _) =>
        {
            LocalizationService.LocalizeTree(this);
            RefreshTutorialProgress();
        };
    }

    private void OpenTutorialCenterButton_Click(object sender, RoutedEventArgs e)
    {
        var window = new TutorialCenterWindow { Owner = Window.GetWindow(this) };
        window.ShowDialog();
        RefreshTutorialProgress();
    }

    private void RefreshTutorialProgress()
    {
        int total = new TutorialCatalogService().Load().Count;
        int completed = new TutorialProgressService().Load().Count(item => item.Status == Models.Tutorials.TutorialProgressStatus.Completed);
        TutorialProgressText.Text = $"{completed} / {total} 个教程完成";
        TutorialProgressBar.Maximum = Math.Max(1, total);
        TutorialProgressBar.Value = completed;
    }

    private void OpenDataFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AppDataPath.Initialize();
            Process.Start(new ProcessStartInfo
            {
                FileName = AppDataPath.DataFolder,
                UseShellExecute = true,
                Verb = "open"
            });
        }
        catch (Exception ex)
        {
            ToastManager.Show("错误", $"无法打开数据目录: {ex.Message}", ToastType.Error);
        }
    }

    private void GitHubButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/geniusjunmin/NewDesk",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore
        }
    }

    private void FeedbackButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/geniusjunmin/NewDesk/issues",
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore
        }
    }
}
