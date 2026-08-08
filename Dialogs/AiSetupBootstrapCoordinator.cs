using System.Windows;
using NewDesk.Models.Ai;
using NewDesk.Services.Ai;

namespace NewDesk.Dialogs;

public static class AiSetupBootstrapCoordinator
{
    public static async Task<AiProviderConfig?> EnsureProviderAsync(
        Window? owner,
        bool openManualEditorWhenNotDetected,
        CancellationToken cancellationToken = default)
    {
        var service = new AiSetupBootstrapService();
        var result = await service.DiscoverAsync(cancellationToken);
        if (result.ExistingProvider != null) return result.ExistingProvider;

        if (result.DetectedProviders.Count > 0)
        {
            var chooser = new AiSetupBootstrapDialog(result, service) { Owner = owner };
            return chooser.ShowDialog() == true ? chooser.SelectedProvider : null;
        }

        if (!openManualEditorWhenNotDetected) return null;

        var editor = new AiProviderEditorWindow { Owner = owner };
        return editor.ShowDialog() == true ? editor.Config : null;
    }
}
