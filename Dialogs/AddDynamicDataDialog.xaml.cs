using System.Windows;
using System.Windows.Controls;
using NewDesk.Services.Tutorials;

namespace NewDesk.Dialogs;

public enum AddDynamicDataChoice
{
    None,
    Weather,
    WebSelection,
    AdvancedApi
}

public partial class AddDynamicDataDialog : Window
{
    public AddDynamicDataChoice SelectedChoice { get; private set; }

    public AddDynamicDataDialog()
    {
        InitializeComponent();
        Loaded += (_, _) => TutorialEventHub.Publish(TutorialEvents.DynamicAddDialogOpened);
    }

    private void ChoiceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } ||
            !System.Enum.TryParse(tag, out AddDynamicDataChoice choice))
            return;

        SelectedChoice = choice;
        if (choice == AddDynamicDataChoice.WebSelection)
            TutorialEventHub.Publish(TutorialEvents.DynamicWebSelectionChosen);
        DialogResult = true;
        Close();
    }
}
