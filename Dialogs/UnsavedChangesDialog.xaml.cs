using System.Windows;

namespace NewDesk.Dialogs;

public enum UnsavedChangesChoice { Cancel, Discard, Save }

public partial class UnsavedChangesDialog : Window
{
    public UnsavedChangesChoice Choice { get; private set; }

    public UnsavedChangesDialog() => InitializeComponent();

    private void SaveButton_Click(object sender, RoutedEventArgs e) => Complete(UnsavedChangesChoice.Save, true);
    private void DiscardButton_Click(object sender, RoutedEventArgs e) => Complete(UnsavedChangesChoice.Discard, true);
    private void CancelButton_Click(object sender, RoutedEventArgs e) => Complete(UnsavedChangesChoice.Cancel, false);

    private void Complete(UnsavedChangesChoice choice, bool dialogResult)
    {
        Choice = choice;
        DialogResult = dialogResult;
        Close();
    }
}
