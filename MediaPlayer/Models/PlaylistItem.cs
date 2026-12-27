using CommunityToolkit.Mvvm.ComponentModel;
using DunnaePlayer.Services;

namespace DunnaePlayer.Models;

public sealed partial class PlaylistItem : ObservableObject
{
    public PlaylistItem(string path)
    {
        Path = path;
        Name = System.IO.Path.GetFileName(path);
        IsAudio = MediaFiles.IsAudio(path);
    }

    public string Path { get; }

    public string Name { get; }

    public bool IsAudio { get; }

    [ObservableProperty]
    private bool _isCurrent;
}
