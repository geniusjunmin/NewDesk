using System.Windows;
using System.Windows.Controls;
using NewDesk.Models.Ai;
using NewDesk.Services.Ai;

namespace NewDesk.Dialogs;

public partial class AiSetupBootstrapDialog : Window
{
    private readonly AiSetupBootstrapService _service;
    public AiProviderConfig? SelectedProvider { get; private set; }

    public AiSetupBootstrapDialog(AiSetupBootstrapResult result, AiSetupBootstrapService service)
    {
        InitializeComponent();
        _service = service;
        ProviderComboBox.ItemsSource = result.DetectedProviders;
        ProviderComboBox.SelectedIndex = result.DetectedProviders.Count == 1 ? 0 : -1;
    }

    private void ProviderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProviderComboBox.SelectedItem is not AiProviderConfig provider)
        {
            ModelComboBox.ItemsSource = null;
            EndpointText.Text = string.Empty;
            return;
        }

        ModelComboBox.ItemsSource = provider.AvailableModels;
        ModelComboBox.SelectedIndex = -1;
        EndpointText.Text = $"{provider.Kind} · {provider.BaseUrl}";
    }

    private void Use_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ProviderComboBox.SelectedItem is not AiProviderConfig provider ||
                ModelComboBox.SelectedItem is not string model)
            {
                throw new InvalidOperationException("请先选择 Provider 和 Model。");
            }

            SelectedProvider = _service.UseDetectedProvider(provider, model);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
