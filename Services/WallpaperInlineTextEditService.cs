using NewDesk.Models;

namespace NewDesk.Services;

public static class WallpaperInlineTextEditService
{
    public static bool Apply(TextElementState element, string? editedText)
    {
        string normalized = editedText ?? string.Empty;
        if (string.Equals(element.Text, normalized, StringComparison.Ordinal)) return false;
        element.Text = normalized;
        return true;
    }
}
