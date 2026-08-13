using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace NewDesk.Models;

public sealed class WallpaperGalleryItem : INotifyPropertyChanged
{
    private ImageSource? _previewImage;

    public WallpaperGalleryItem(WallpaperState wallpaper, string previewImagePath, bool isCurrent)
    {
        Wallpaper = wallpaper;
        PreviewImagePath = previewImagePath;
        IsCurrent = isCurrent;
    }

    public WallpaperState Wallpaper { get; }
    public string PreviewImagePath { get; }
    public bool IsCurrent { get; }
    public int TextElementCount => Wallpaper.TextElements.Count;

    public ImageSource? PreviewImage
    {
        get => _previewImage;
        set
        {
            if (ReferenceEquals(_previewImage, value)) return;
            _previewImage = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
