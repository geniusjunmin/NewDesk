using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NewDesk;

public partial class ReminderToastWindow : Window
{
    private bool _autoClose;

    public ReminderToastWindow(
        string title,
        string message,
        Services.ToastType type = Services.ToastType.Info,
        bool autoClose = true,
        bool localizeTitle = true)
    {
        InitializeComponent();
        if (!localizeTitle) Services.LocalizationService.SetExclude(TitleTextBlock, true);
        _autoClose = autoClose;
        TitleTextBlock.Text = title;
        MessageTextBlock.Text = message;

        string resourceKey = type switch
        {
            Services.ToastType.Success => "SuccessStrongTextBrush",
            Services.ToastType.Warning => "WarningTextBrush",
            Services.ToastType.Error => "DangerTextBrush",
            _ => "AccentTextBrush"
        };
        TitleTextBlock.Foreground = TryFindResource(resourceKey) as Brush ?? Brushes.DodgerBlue;
        
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var workingArea = SystemParameters.WorkArea;
        
        // Calculate offset based on other open toast windows
        int openCount = 0;
        foreach (Window window in Application.Current.Windows)
        {
            if (window is ReminderToastWindow && window != this && window.IsLoaded)
            {
                openCount++;
            }
        }

        // Each toast is ~120px high + 10px margin
        double offset = openCount * (Height + 10);

        Left = workingArea.Right - Width - 10;
        Top = workingArea.Bottom;

        var slideInAnimation = new DoubleAnimation
        {
            From = workingArea.Bottom,
            To = workingArea.Bottom - Height - 10 - offset,
            Duration = TimeSpan.FromSeconds(0.3),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        BeginAnimation(TopProperty, slideInAnimation);

        if (_autoClose)
        {
            var fadeOutAnimation = new DoubleAnimation
            {
                From = 1,
                To = 0,
                Duration = TimeSpan.FromSeconds(0.5),
                BeginTime = TimeSpan.FromSeconds(4)
            };

            fadeOutAnimation.Completed += (s, a) => Close();
            BeginAnimation(OpacityProperty, fadeOutAnimation);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
