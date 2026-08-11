using System.Windows;
using System.Windows.Controls;
using NewDesk.Models;
using NewDesk.Services.DynamicData;

namespace NewDesk.Dialogs;

public partial class BasicDynamicDataEditorDialog : Window
{
    private readonly DynamicDataSource _source;
    private bool _initialized;
    private bool _refreshEdited;
    public DynamicDataSource? ResultSource { get; private set; }

    public BasicDynamicDataEditorDialog(DynamicDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        InitializeComponent();
        _source = source;
        NameTextBox.Text = source.Name;
        PrefixTextBox.Text = source.FormatPrefix;
        SuffixTextBox.Text = source.FormatSuffix;
        SelectRefresh(source.RefreshIntervalMinutes);
        _initialized = true;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameTextBox.Text))
        {
            ErrorText.Text = "名称不能为空。";
            ErrorBorder.Visibility = Visibility.Visible;
            return;
        }
        DynamicDataSource draft = DynamicDataSourceEditService.Clone(_source);
        draft.Name = NameTextBox.Text.Trim();
        draft.FormatPrefix = PrefixTextBox.Text;
        draft.FormatSuffix = SuffixTextBox.Text;
        int requested = !_refreshEdited
            ? _source.RefreshIntervalMinutes
            : int.TryParse((RefreshComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out int minutes) ? minutes : 15;
        draft.RefreshIntervalMinutes = DynamicDataRefreshPolicy.Normalize(draft, requested);
        if (_refreshEdited)
            draft.CacheTtlMinutes = draft.RefreshIntervalMinutes > 0 ? draft.RefreshIntervalMinutes : Math.Max(1, draft.CacheTtlMinutes);
        ResultSource = draft;
        DialogResult = true;
        Close();
    }

    private void SelectRefresh(int minutes)
    {
        foreach (ComboBoxItem item in RefreshComboBox.Items)
        {
            if (item.Tag?.ToString() != minutes.ToString()) continue;
            RefreshComboBox.SelectedItem = item;
            return;
        }
        RefreshComboBox.SelectedIndex = 3;
    }

    private void RefreshComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initialized) _refreshEdited = true;
    }
}
