using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using NAudio.Wave;
using Soundboard.Models;
using Soundboard.Services;

namespace Soundboard.ViewModels;

public partial class MainViewModel : ViewModelBase, IDisposable
{
    private static readonly string ConfigPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "favorites.json");

    private readonly AudioService _audioService;
    private readonly DispatcherTimer _progressTimer;
    private bool _isUpdatingProgressFromTimer;

    private SoundItemViewModel? _activeSound;
    public SoundItemViewModel? ActiveSound
    {
        get => _activeSound;
        set
        {
            if (SetProperty(ref _activeSound, value))
            {
                OnPropertyChanged(nameof(IsPlayerVisible));
                UpdateNavigationState();
            }
        }
    }

    public bool IsPlayerVisible => ActiveSound != null;

    private bool _isPlaying;
    public bool IsPlaying
    {
        get => _isPlaying;
        set => SetProperty(ref _isPlaying, value);
    }

    private string _currentTimeText = "00:00";
    public string CurrentTimeText
    {
        get => _currentTimeText;
        set => SetProperty(ref _currentTimeText, value);
    }

    private string _totalTimeText = "00:00";
    public string TotalTimeText
    {
        get => _totalTimeText;
        set => SetProperty(ref _totalTimeText, value);
    }

    private double _currentProgress;
    public double CurrentProgress
    {
        get => _currentProgress;
        set
        {
            if (SetProperty(ref _currentProgress, value))
            {
                if (!_isUpdatingProgressFromTimer && _audioService.IsPlaying)
                {
                    _audioService.CurrentTime = TimeSpan.FromSeconds(value);
                }
            }
        }
    }

    private double _maxProgress = 100;
    public double MaxProgress
    {
        get => _maxProgress;
        set => SetProperty(ref _maxProgress, value);
    }

    private double _volume = 80;
    public double Volume
    {
        get => _volume;
        set
        {
            if (SetProperty(ref _volume, value))
            {
                _audioService.SetMasterVolume((float)(value / 100.0));
                _audioService.Settings.MasterVolume = value;
                _audioService.SaveSettings();
            }
        }
    }

    private bool _canGoPrevious;
    public bool CanGoPrevious
    {
        get => _canGoPrevious;
        set => SetProperty(ref _canGoPrevious, value);
    }

    private bool _canGoNext;
    public bool CanGoNext
    {
        get => _canGoNext;
        set => SetProperty(ref _canGoNext, value);
    }

    private ObservableCollection<SoundItemViewModel> _currentSounds;
    public ObservableCollection<SoundItemViewModel> CurrentSounds
    {
        get => _currentSounds;
        set
        {
            if (SetProperty(ref _currentSounds, value))
            {
                UpdateNavigationState();
            }
        }
    }

    private bool _isShowingFavorites;
    public bool IsShowingFavorites
    {
        get => _isShowingFavorites;
        set => SetProperty(ref _isShowingFavorites, value);
    }

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    // ==========================================
    // AUDIO ROUTING SETTINGS
    // ==========================================

    private bool _isAudioSettingsOpen;
    public bool IsAudioSettingsOpen
    {
        get => _isAudioSettingsOpen;
        set => SetProperty(ref _isAudioSettingsOpen, value);
    }

    public ObservableCollection<AudioDeviceInfo> OutputDevices { get; } = [];
    public ObservableCollection<AudioDeviceInfo> InputDevices { get; } = [];

    private AudioDeviceInfo? _selectedPrimaryDevice;
    public AudioDeviceInfo? SelectedPrimaryDevice
    {
        get => _selectedPrimaryDevice;
        set
        {
            if (SetProperty(ref _selectedPrimaryDevice, value))
            {
                _audioService.Settings.PrimaryDeviceId = value?.Id;
                _audioService.SaveSettings();
            }
        }
    }

    private bool _isPrimaryEnabled = true;
    public bool IsPrimaryEnabled
    {
        get => _isPrimaryEnabled;
        set
        {
            if (SetProperty(ref _isPrimaryEnabled, value))
            {
                _audioService.Settings.IsPrimaryEnabled = value;
                _audioService.SaveSettings();
            }
        }
    }

    private double _primaryVolume = 100;
    public double PrimaryVolume
    {
        get => _primaryVolume;
        set
        {
            if (SetProperty(ref _primaryVolume, value))
            {
                _audioService.Settings.PrimaryVolume = value;
                _audioService.SaveSettings();
                _audioService.SetMasterVolume((float)(Volume / 100.0));
            }
        }
    }

    private AudioDeviceInfo? _selectedSecondaryDevice;
    public AudioDeviceInfo? SelectedSecondaryDevice
    {
        get => _selectedSecondaryDevice;
        set
        {
            if (SetProperty(ref _selectedSecondaryDevice, value))
            {
                _audioService.Settings.SecondaryDeviceId = value?.Id;
                _audioService.SaveSettings();
                UpdateSecondaryDeviceBadge();
                _audioService.UpdateMicPassthrough();
            }
        }
    }

    private bool _isSecondaryEnabled = true;
    public bool IsSecondaryEnabled
    {
        get => _isSecondaryEnabled;
        set
        {
            if (SetProperty(ref _isSecondaryEnabled, value))
            {
                _audioService.Settings.IsSecondaryEnabled = value;
                _audioService.SaveSettings();
                UpdateSecondaryDeviceBadge();
            }
        }
    }

    private double _secondaryVolume = 100;
    public double SecondaryVolume
    {
        get => _secondaryVolume;
        set
        {
            if (SetProperty(ref _secondaryVolume, value))
            {
                _audioService.Settings.SecondaryVolume = value;
                _audioService.SaveSettings();
                _audioService.SetMasterVolume((float)(Volume / 100.0));
            }
        }
    }

    private AudioDeviceInfo? _selectedMicrophoneDevice;
    public AudioDeviceInfo? SelectedMicrophoneDevice
    {
        get => _selectedMicrophoneDevice;
        set
        {
            if (SetProperty(ref _selectedMicrophoneDevice, value))
            {
                _audioService.Settings.MicrophoneDeviceId = value?.Id;
                _audioService.SaveSettings();
                _audioService.UpdateMicPassthrough();
            }
        }
    }

    private bool _isMicPassthroughEnabled;
    public bool IsMicPassthroughEnabled
    {
        get => _isMicPassthroughEnabled;
        set
        {
            if (SetProperty(ref _isMicPassthroughEnabled, value))
            {
                _audioService.Settings.IsMicPassthroughEnabled = value;
                _audioService.SaveSettings();
                _audioService.UpdateMicPassthrough();
            }
        }
    }

    private double _micVolume = 100;
    public double MicVolume
    {
        get => _micVolume;
        set
        {
            if (SetProperty(ref _micVolume, value))
            {
                _audioService.Settings.MicVolume = value;
                _audioService.SaveSettings();
                _audioService.UpdateMicVolume();
            }
        }
    }

    private bool _isMicMuted;
    public bool IsMicMuted
    {
        get => _isMicMuted;
        set
        {
            if (SetProperty(ref _isMicMuted, value))
            {
                _audioService.Settings.IsMicMuted = value;
                _audioService.SaveSettings();
                _audioService.UpdateMicVolume();
                OnPropertyChanged(nameof(MicMuteButtonText));
            }
        }
    }

    public string MicMuteButtonText => IsMicMuted ? "🔇 Mikrofon stumm" : "🎤 Mikrofon aktiv";

    private string _secondaryDeviceStatusText = "2. Ausgang: Nicht aktiv";
    public string SecondaryDeviceStatusText
    {
        get => _secondaryDeviceStatusText;
        set => SetProperty(ref _secondaryDeviceStatusText, value);
    }

    private bool _isSecondaryDeviceActive;
    public bool IsSecondaryDeviceActive
    {
        get => _isSecondaryDeviceActive;
        set => SetProperty(ref _isSecondaryDeviceActive, value);
    }

    private string? _audioStatusMessage;
    public string? AudioStatusMessage
    {
        get => _audioStatusMessage;
        set => SetProperty(ref _audioStatusMessage, value);
    }

    // ==========================================
    // RENAME DIALOG
    // ==========================================

    private bool _isRenameDialogOpen;
    public bool IsRenameDialogOpen
    {
        get => _isRenameDialogOpen;
        set => SetProperty(ref _isRenameDialogOpen, value);
    }

    private string _renameInputText = string.Empty;
    public string RenameInputText
    {
        get => _renameInputText;
        set => SetProperty(ref _renameInputText, value);
    }

    private SoundItemViewModel? _soundBeingRenamed;

    public ObservableCollection<SoundItemViewModel> Sounds { get; }
    public ObservableCollection<SoundItemViewModel> FavoriteSounds { get; }

    public MainViewModel()
    {
        Sounds = [];
        FavoriteSounds = [];

        _audioService = new AudioService();
        _audioService.PlaybackStopped += OnAudioPlaybackStopped;
        _audioService.StatusMessageChanged += msg => Dispatcher.UIThread.Post(() => AudioStatusMessage = msg);

        _volume = _audioService.Settings.MasterVolume;

        _progressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _progressTimer.Tick += OnProgressTimerTick;

        LoadAudioDevices();
        LoadSoundsFromFolder();

        _isShowingFavorites = false;
        _currentSounds = new ObservableCollection<SoundItemViewModel>(Sounds);

        // Start mic passthrough if it was previously enabled
        if (_isMicPassthroughEnabled)
        {
            _audioService.UpdateMicPassthrough();
        }
    }

    private void OnAudioPlaybackStopped()
    {
        Dispatcher.UIThread.Post(() =>
        {
            _progressTimer.Stop();
            IsPlaying = false;
            CurrentProgress = 0;
            CurrentTimeText = "00:00";
        });
    }

    private void OnProgressTimerTick(object? sender, EventArgs e)
    {
        if (!_audioService.IsPlaying)
        {
            _progressTimer.Stop();
            IsPlaying = false;
            return;
        }

        _isUpdatingProgressFromTimer = true;
        try
        {
            var cur = _audioService.CurrentTime;
            var total = _audioService.TotalTime;

            CurrentProgress = cur.TotalSeconds;
            if (total.TotalSeconds > 0)
            {
                MaxProgress = total.TotalSeconds;
                TotalTimeText = total.ToString(@"mm\:ss");
            }
            CurrentTimeText = cur.ToString(@"mm\:ss");
        }
        finally
        {
            _isUpdatingProgressFromTimer = false;
        }
    }

    [RelayCommand]
    public void LoadAudioDevices()
    {
        OutputDevices.Clear();
        InputDevices.Clear();

        // Leeres/Deaktiviertes Dummy-Element für 2. Gerät & Mikrofon
        OutputDevices.Add(new AudioDeviceInfo("", "-- Kein 2. Gerät ausgewählt --", false));
        InputDevices.Add(new AudioDeviceInfo("", "-- Kein Mikrofon ausgewählt --", false));

        var outputs = AudioService.GetOutputDevices();
        foreach (var d in outputs) OutputDevices.Add(d);

        var inputs = AudioService.GetInputDevices();
        foreach (var d in inputs) InputDevices.Add(d);

        // 1. Primäres Gerät
        SelectedPrimaryDevice = OutputDevices.FirstOrDefault(d => !string.IsNullOrEmpty(_audioService.Settings.PrimaryDeviceId) && d.Id == _audioService.Settings.PrimaryDeviceId)
            ?? OutputDevices.FirstOrDefault(d => d.IsDefault)
            ?? OutputDevices.FirstOrDefault(d => !string.IsNullOrEmpty(d.Id));

        // 2. Sekundäres Gerät (z.B. VB-CABLE)
        SelectedSecondaryDevice = OutputDevices.FirstOrDefault(d => !string.IsNullOrEmpty(_audioService.Settings.SecondaryDeviceId) && d.Id == _audioService.Settings.SecondaryDeviceId)
            ?? OutputDevices.FirstOrDefault(d => d.Name.Contains("CABLE", StringComparison.OrdinalIgnoreCase))
            ?? OutputDevices.FirstOrDefault(d => d.Id == "");

        // 3. Mikrofon
        SelectedMicrophoneDevice = InputDevices.FirstOrDefault(d => !string.IsNullOrEmpty(_audioService.Settings.MicrophoneDeviceId) && d.Id == _audioService.Settings.MicrophoneDeviceId)
            ?? InputDevices.FirstOrDefault(d => d.IsDefault)
            ?? InputDevices.FirstOrDefault(d => d.Id == "");

        IsPrimaryEnabled = _audioService.Settings.IsPrimaryEnabled;
        PrimaryVolume = _audioService.Settings.PrimaryVolume;

        IsSecondaryEnabled = _audioService.Settings.IsSecondaryEnabled;
        SecondaryVolume = _audioService.Settings.SecondaryVolume;

        IsMicPassthroughEnabled = _audioService.Settings.IsMicPassthroughEnabled;
        MicVolume = _audioService.Settings.MicVolume;
        IsMicMuted = _audioService.Settings.IsMicMuted;

        UpdateSecondaryDeviceBadge();
    }

    private void UpdateSecondaryDeviceBadge()
    {
        if (IsSecondaryEnabled && !string.IsNullOrEmpty(SelectedSecondaryDevice?.Id))
        {
            IsSecondaryDeviceActive = true;
            SecondaryDeviceStatusText = $"2. Ausgang: {SelectedSecondaryDevice.Name}";
        }
        else
        {
            IsSecondaryDeviceActive = false;
            SecondaryDeviceStatusText = "2. Ausgang: Nicht aktiv";
        }
    }

    [RelayCommand]
    private void OpenAudioSettings()
    {
        LoadAudioDevices();
        IsAudioSettingsOpen = true;
    }

    [RelayCommand]
    private void CloseAudioSettings()
    {
        IsAudioSettingsOpen = false;
        _audioService.SaveSettings();
    }

    [RelayCommand]
    private void ToggleMicMute()
    {
        IsMicMuted = !IsMicMuted;
    }

    [RelayCommand]
    private void PlayTestSound()
    {
        var sound = CurrentSounds.FirstOrDefault() ?? Sounds.FirstOrDefault();
        if (sound != null)
        {
            PlaySound(sound);
        }
        else
        {
            AudioStatusMessage = "Keine Sound-Datei zum Testen vorhanden.";
        }
    }

    [RelayCommand]
    private void PlaySound(SoundItemViewModel sound)
    {
        ActiveSound = sound;
        _audioService.Play(sound.FilePath, (float)(Volume / 100.0));
        IsPlaying = _audioService.IsPlaying;

        _isUpdatingProgressFromTimer = true;
        try
        {
            CurrentProgress = 0;
            double totalSec = _audioService.TotalTime.TotalSeconds;
            MaxProgress = totalSec > 0 ? totalSec : 100;
            CurrentTimeText = "00:00";
            TotalTimeText = totalSec > 0 ? _audioService.TotalTime.ToString(@"mm\:ss") : "--:--";
        }
        finally
        {
            _isUpdatingProgressFromTimer = false;
        }

        _progressTimer.Start();
        UpdateNavigationState();
    }

    [RelayCommand]
    private void TogglePlayPause()
    {
        if (ActiveSound == null) return;

        if (_audioService.IsPlaying)
        {
            _audioService.Pause();
            IsPlaying = false;
            _progressTimer.Stop();
        }
        else
        {
            _audioService.Resume();
            IsPlaying = true;
            _progressTimer.Start();
        }
    }

    [RelayCommand]
    private void PreviousSound()
    {
        if (ActiveSound == null || !CanGoPrevious) return;

        int currentIndex = CurrentSounds.IndexOf(ActiveSound);
        if (currentIndex > 0)
        {
            PlaySound(CurrentSounds[currentIndex - 1]);
        }
    }

    [RelayCommand]
    private void NextSound()
    {
        if (ActiveSound == null || !CanGoNext) return;

        int currentIndex = CurrentSounds.IndexOf(ActiveSound);
        if (currentIndex >= 0 && currentIndex < CurrentSounds.Count - 1)
        {
            PlaySound(CurrentSounds[currentIndex + 1]);
        }
    }

    private void UpdateNavigationState()
    {
        if (ActiveSound == null || CurrentSounds.Count == 0)
        {
            CanGoPrevious = false;
            CanGoNext = false;
            return;
        }

        int index = CurrentSounds.IndexOf(ActiveSound);
        CanGoPrevious = index > 0;
        CanGoNext = index >= 0 && index < CurrentSounds.Count - 1;
    }

    private static HashSet<string> LoadFavoriteNames()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var list = JsonSerializer.Deserialize<List<string>>(json);
                return list != null ? new HashSet<string>(list, StringComparer.OrdinalIgnoreCase) : [];
            }
        }
        catch { }
        return [];
    }

    private void SaveFavorites()
    {
        try
        {
            var favoriteFileNames = FavoriteSounds
                .Select(s => Path.GetFileName(s.FilePath))
                .ToList();

            string json = JsonSerializer.Serialize(favoriteFileNames, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Speichern der Favoriten: {ex.Message}");
        }
    }

    private void LoadSoundsFromFolder()
    {
        string soundsDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Sounds");

        if (!Directory.Exists(soundsDirectory))
        {
            Directory.CreateDirectory(soundsDirectory);
        }

        EnsureDemoSoundsExist(soundsDirectory);

        var favoriteFileNames = LoadFavoriteNames();
        string[] supportedExtensions = [".mp3", ".wav", ".ogg", ".m4a", ".flac"];

        var audioFiles = Directory.EnumerateFiles(soundsDirectory)
            .Where(file => supportedExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()));

        foreach (var filePath in audioFiles)
        {
            string fileName = Path.GetFileName(filePath);
            string soundName = Path.GetFileNameWithoutExtension(filePath);
            bool isFav = favoriteFileNames.Contains(fileName);

            var soundModel = new SoundItem
            {
                Name = soundName,
                FilePath = filePath,
                IsFavorite = isFav
            };

            var viewModel = new SoundItemViewModel(soundModel);
            Sounds.Add(viewModel);

            if (isFav)
            {
                FavoriteSounds.Add(viewModel);
            }
        }
    }

    private static void EnsureDemoSoundsExist(string soundsDirectory)
    {
        if (Directory.GetFiles(soundsDirectory).Length > 0) return;

        try
        {
            // Erstelle zwei angenehme Demo-Sounds, falls der Ordner noch leer ist
            string notifPath = Path.Combine(soundsDirectory, "Notification Ping.wav");
            CreateToneWav(notifPath, 880, 0.35);

            string chimePath = Path.Combine(soundsDirectory, "Success Chime.wav");
            CreateChordWav(chimePath, [523.25, 659.25, 783.99, 1046.5], 0.6);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Demo-Sounds konnten nicht erzeugt werden: {ex.Message}");
        }
    }

    private static void CreateToneWav(string path, double freq, double seconds)
    {
        var format = new WaveFormat(44100, 16, 2);
        using var writer = new WaveFileWriter(path, format);
        int totalSamples = (int)(44100 * seconds);
        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / 44100.0;
            double envelope = Math.Exp(-5.0 * t / seconds);
            short sample = (short)(Math.Sin(2.0 * Math.PI * freq * t) * envelope * 24000);
            writer.WriteSample((float)sample / 32768f);
            writer.WriteSample((float)sample / 32768f);
        }
    }

    private static void CreateChordWav(string path, double[] frequencies, double seconds)
    {
        var format = new WaveFormat(44100, 16, 2);
        using var writer = new WaveFileWriter(path, format);
        int totalSamples = (int)(44100 * seconds);
        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / 44100.0;
            double envelope = Math.Exp(-3.5 * t / seconds);
            double sum = 0;
            foreach (var f in frequencies)
            {
                sum += Math.Sin(2.0 * Math.PI * f * t);
            }
            sum /= frequencies.Length;
            short sample = (short)(sum * envelope * 24000);
            writer.WriteSample((float)sample / 32768f);
            writer.WriteSample((float)sample / 32768f);
        }
    }

    private void ApplyFilter()
    {
        var sourceList = IsShowingFavorites ? FavoriteSounds : Sounds;

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            CurrentSounds = new ObservableCollection<SoundItemViewModel>(sourceList);
        }
        else
        {
            var filtered = sourceList.Where(s => s.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase));
            CurrentSounds = new ObservableCollection<SoundItemViewModel>(filtered);
        }

        UpdateNavigationState();
    }

    [RelayCommand]
    private void ShowAllSounds()
    {
        IsShowingFavorites = false;
        ApplyFilter();
    }

    [RelayCommand]
    private void ShowFavorites()
    {
        IsShowingFavorites = true;
        ApplyFilter();
    }

    [RelayCommand]
    private void ToggleFavorite(SoundItemViewModel sound)
    {
        sound.IsFavorite = !sound.IsFavorite;

        if (sound.IsFavorite)
        {
            if (!FavoriteSounds.Contains(sound))
                FavoriteSounds.Add(sound);
        }
        else
        {
            FavoriteSounds.Remove(sound);
        }

        SaveFavorites();
        ApplyFilter();
    }

    [RelayCommand]
    private void DeleteSound(SoundItemViewModel sound)
    {
        if (ActiveSound == sound)
        {
            _audioService.Stop();
            _progressTimer.Stop();
            IsPlaying = false;
            ActiveSound = null;
        }

        try
        {
            if (File.Exists(sound.FilePath))
            {
                File.Delete(sound.FilePath);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Löschen der Datei: {ex.Message}");
        }

        Sounds.Remove(sound);
        FavoriteSounds.Remove(sound);

        SaveFavorites();
        ApplyFilter();
    }

    [RelayCommand]
    private async Task UploadSoundAsync(IStorageProvider? storageProvider)
    {
        if (storageProvider == null) return;

        var options = new FilePickerOpenOptions
        {
            Title = "Sound auswählen",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Audio-Dateien")
                {
                    Patterns = ["*.mp3", "*.wav", "*.ogg", "*.m4a", "*.flac"]
                }
            ]
        };

        var result = await storageProvider.OpenFilePickerAsync(options);
        if (result.Count == 0) return;

        var selectedFile = result[0];
        string originalPath = selectedFile.Path.LocalPath;
        string fileName = Path.GetFileName(originalPath);

        string targetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Sounds");
        if (!Directory.Exists(targetDirectory))
        {
            Directory.CreateDirectory(targetDirectory);
        }

        string destinationPath = Path.Combine(targetDirectory, fileName);
        File.Copy(originalPath, destinationPath, overwrite: true);

        string soundName = Path.GetFileNameWithoutExtension(fileName);
        var newSound = new SoundItemViewModel(new SoundItem
        {
            Name = soundName,
            FilePath = destinationPath,
            IsFavorite = false
        });

        Sounds.Add(newSound);
        ApplyFilter();
    }

    [RelayCommand]
    private void OpenRenameDialog(SoundItemViewModel sound)
    {
        _soundBeingRenamed = sound;
        RenameInputText = sound.Name;
        IsRenameDialogOpen = true;
    }

    [RelayCommand]
    private void ConfirmRename()
    {
        if (_soundBeingRenamed != null && !string.IsNullOrWhiteSpace(RenameInputText))
        {
            string newName = RenameInputText.Trim();

            if (!string.Equals(_soundBeingRenamed.Name, newName, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    string oldPath = _soundBeingRenamed.FilePath;
                    string extension = Path.GetExtension(oldPath);
                    string directory = Path.GetDirectoryName(oldPath) ?? string.Empty;
                    string newPath = Path.Combine(directory, newName + extension);

                    if (File.Exists(oldPath) && !File.Exists(newPath))
                    {
                        File.Move(oldPath, newPath);
                        _soundBeingRenamed.FilePath = newPath;
                    }

                    _soundBeingRenamed.Name = newName;
                    SaveFavorites();
                    ApplyFilter();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Fehler beim Umbenennen der Datei: {ex.Message}");
                }
            }
        }

        IsRenameDialogOpen = false;
        _soundBeingRenamed = null;
    }

    [RelayCommand]
    private void CancelRename()
    {
        IsRenameDialogOpen = false;
        _soundBeingRenamed = null;
    }

    public void Dispose()
    {
        _progressTimer.Stop();
        _audioService.Dispose();
    }
}