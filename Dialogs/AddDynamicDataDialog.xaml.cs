using System.Windows;
using System.Windows.Controls;

namespace NewDesk.Dialogs;

public enum AddDynamicDataChoice
{
    None,
    Weather,
    WebSelection,
    AiText,
    AdvancedApi
}

public partial class AddDynamicDataDialog : Window
{
    public AddDynamicDataChoice SelectedChoice { get; private set; }

    public AddDynamicDataDialog()
    {
        InitializeComponent();
    }

    private void ChoiceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } ||
            !System.Enum.TryParse(tag, out AddDynamicDataChoice choice))
            return;

        SelectedChoice = choice;
        DialogResult = true;
        Close();
    }
}
