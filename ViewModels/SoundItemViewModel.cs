using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Soundboard.Models;

namespace Soundboard.ViewModels;

public partial class SoundItemViewModel(SoundItem model) : ObservableObject
{
    private readonly SoundItem _soundModel = model;

    public string Name
    {
        get => _soundModel.Name;
        set
        {
            if (_soundModel.Name != value)
            {
                _soundModel.Name = value;
                OnPropertyChanged(nameof(Name));
            }
        }
    }

    public string FilePath
    {
        get => _soundModel.FilePath;
        set => _soundModel.FilePath = value;
    }

    [ObservableProperty]
    public partial bool IsFavorite { get; set; } = model.IsFavorite;

    partial void OnIsFavoriteChanged(bool value)
    {
        _soundModel.IsFavorite = value;
    }

    [RelayCommand]
    private void ToggleFavorite()
    {
        IsFavorite = !IsFavorite;
    }
}