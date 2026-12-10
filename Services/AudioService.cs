using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Soundboard.Models;

namespace Soundboard.Services;

public class AudioService : IDisposable
{
    private static readonly string SettingsFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "audio_settings.json");

    private WasapiOut? _primaryPlayer;
    private AudioFileReader? _primaryReader;

    private WasapiOut? _secondaryPlayer;
    private AudioFileReader? _secondaryReader;

    // Mic passthrough fields
    private WasapiCapture? _micCapture;
    private BufferedWaveProvider? _micBuffer;
    private WasapiOut? _micPlayer;
    private VolumeSampleProvider? _micVolumeProvider;

    public AudioSettings Settings { get; private set; }

    public event Action? PlaybackStopped;
    public event Action<string>? StatusMessageChanged;

    public bool IsPlaying => (_primaryPlayer?.PlaybackState == PlaybackState.Playing) ||
                             (_secondaryPlayer?.PlaybackState == PlaybackState.Playing);

    public TimeSpan TotalTime
    {
        get
        {
            if (_primaryReader != null) return _primaryReader.TotalTime;
            if (_secondaryReader != null) return _secondaryReader.TotalTime;
            return TimeSpan.Zero;
        }
    }

    public TimeSpan CurrentTime
    {
        get
        {
            if (_primaryReader != null) return _primaryReader.CurrentTime;
            if (_secondaryReader != null) return _secondaryReader.CurrentTime;
            return TimeSpan.Zero;
        }
        set
        {
            if (_primaryReader != null) _primaryReader.CurrentTime = value;
            if (_secondaryReader != null) _secondaryReader.CurrentTime = value;
        }
    }

    public AudioService()
    {
        Settings = LoadSettings();
    }

    public static List<AudioDeviceInfo> GetOutputDevices()
    {
        var devices = new List<AudioDeviceInfo>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            MMDevice? defaultDevice = null;
            try
            {
                defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            }
            catch { }

            var endpoints = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            foreach (var endpoint in endpoints)
            {
                bool isDefault = defaultDevice != null && endpoint.ID == defaultDevice.ID;
                string displayName = isDefault ? $"{endpoint.FriendlyName} (Standard)" : endpoint.FriendlyName;
                devices.Add(new AudioDeviceInfo(endpoint.ID, displayName, isDefault));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Auflisten der Ausgabegeräte: {ex.Message}");
        }
        return devices;
    }

    public static List<AudioDeviceInfo> GetInputDevices()
    {
        var devices = new List<AudioDeviceInfo>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            MMDevice? defaultDevice = null;
            try
            {
                defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
            }
            catch { }

            var endpoints = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            foreach (var endpoint in endpoints)
            {
                bool isDefault = defaultDevice != null && endpoint.ID == defaultDevice.ID;
                string displayName = isDefault ? $"{endpoint.FriendlyName} (Standard)" : endpoint.FriendlyName;
                devices.Add(new AudioDeviceInfo(endpoint.ID, displayName, isDefault));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Auflisten der Eingabegeräte: {ex.Message}");
        }
        return devices;
    }

    public void Play(string filePath, float masterVolume = 1.0f)
    {
        Stop();

        if (!File.Exists(filePath)) return;

        bool playedOnAny = false;

        // 1. Primäres Ausgabegerät (Kopfhörer / Lautsprecher)
        if (Settings.IsPrimaryEnabled)
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                MMDevice? targetDevice = null;

                if (!string.IsNullOrEmpty(Settings.PrimaryDeviceId))
                {
                    try { targetDevice = enumerator.GetDevice(Settings.PrimaryDeviceId); } catch { }
                }

                targetDevice ??= enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

                if (targetDevice != null)
                {
                    _primaryReader = new AudioFileReader(filePath);
                    float primaryVol = Math.Clamp(masterVolume * (float)(Settings.PrimaryVolume / 100.0), 0f, 1f);
                    var waveProvider = BuildCompatibleProvider(_primaryReader, targetDevice, primaryVol);

                    _primaryPlayer = new WasapiOut(targetDevice, AudioClientShareMode.Shared, useEventSync: true, latency: 100);
                    _primaryPlayer.PlaybackStopped += OnPlayerPlaybackStopped;
                    _primaryPlayer.Init(waveProvider);
                    _primaryPlayer.Play();
                    playedOnAny = true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Fehler beim Abspielen auf Primärgerät: {ex.Message}");
                StatusMessageChanged?.Invoke($"Warnung: Primärgerät konnte nicht angesprochen werden ({ex.Message})");
            }
        }

        // 2. Sekundäres Ausgabegerät (z.B. Virtuelles Audiokabel für andere Programme)
        if (Settings.IsSecondaryEnabled && !string.IsNullOrEmpty(Settings.SecondaryDeviceId))
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                MMDevice? targetDevice = null;
                try { targetDevice = enumerator.GetDevice(Settings.SecondaryDeviceId); } catch { }

                if (targetDevice != null)
                {
                    _secondaryReader = new AudioFileReader(filePath);
                    float secVol = Math.Clamp(masterVolume * (float)(Settings.SecondaryVolume / 100.0), 0f, 1f);
                    var waveProvider = BuildCompatibleProvider(_secondaryReader, targetDevice, secVol);

                    _secondaryPlayer = new WasapiOut(targetDevice, AudioClientShareMode.Shared, useEventSync: true, latency: 100);
                    _secondaryPlayer.PlaybackStopped += OnPlayerPlaybackStopped;
                    _secondaryPlayer.Init(waveProvider);
                    _secondaryPlayer.Play();
                    playedOnAny = true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Fehler beim Abspielen auf Sekundärgerät: {ex.Message}");
                StatusMessageChanged?.Invoke($"Warnung: 2. Ausgabegerät konnte nicht angesprochen werden ({ex.Message})");
            }
        }

        if (!playedOnAny)
        {
            StatusMessageChanged?.Invoke("Kein aktives Ausgabegerät verfügbar.");
        }
    }

    private void OnPlayerPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (!IsPlaying)
        {
            PlaybackStopped?.Invoke();
        }
    }

    public void Pause()
    {
        _primaryPlayer?.Pause();
        _secondaryPlayer?.Pause();
    }

    public void Resume()
    {
        _primaryPlayer?.Play();
        _secondaryPlayer?.Play();
    }

    public void Stop()
    {
        if (_primaryPlayer != null)
        {
            _primaryPlayer.PlaybackStopped -= OnPlayerPlaybackStopped;
            _primaryPlayer.Stop();
            _primaryPlayer.Dispose();
            _primaryPlayer = null;
        }

        if (_secondaryPlayer != null)
        {
            _secondaryPlayer.PlaybackStopped -= OnPlayerPlaybackStopped;
            _secondaryPlayer.Stop();
            _secondaryPlayer.Dispose();
            _secondaryPlayer = null;
        }

        _primaryReader?.Dispose();
        _primaryReader = null;

        _secondaryReader?.Dispose();
        _secondaryReader = null;
    }

    public void SetMasterVolume(float masterVolume)
    {
        if (_primaryReader != null)
        {
            _primaryReader.Volume = Math.Clamp(masterVolume * (float)(Settings.PrimaryVolume / 100.0), 0f, 1f);
        }

        if (_secondaryReader != null)
        {
            _secondaryReader.Volume = Math.Clamp(masterVolume * (float)(Settings.SecondaryVolume / 100.0), 0f, 1f);
        }
    }

    // ==========================================
    // MIKROFON-PASSTHROUGH (DURCHSCHLEIFEN)
    // ==========================================

    public void UpdateMicPassthrough()
    {
        if (Settings.IsMicPassthroughEnabled &&
            !string.IsNullOrEmpty(Settings.SecondaryDeviceId))
        {
            StartMicPassthrough();
        }
        else
        {
            StopMicPassthrough();
        }
    }

    private void StartMicPassthrough()
    {
        StopMicPassthrough();

        try
        {
            using var enumerator = new MMDeviceEnumerator();

            // Mikrofon ermitteln
            MMDevice? micDevice = null;
            if (!string.IsNullOrEmpty(Settings.MicrophoneDeviceId))
            {
                try { micDevice = enumerator.GetDevice(Settings.MicrophoneDeviceId); } catch { }
            }
            micDevice ??= enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);

            // Sekundäres Ausgabegerät ermitteln (z.B. CABLE Input)
            if (string.IsNullOrEmpty(Settings.SecondaryDeviceId)) return;
            MMDevice? secDevice = null;
            try { secDevice = enumerator.GetDevice(Settings.SecondaryDeviceId); } catch { }
            if (secDevice == null) return;

            if (micDevice == null) return;

            _micCapture = new WasapiCapture(micDevice);
            _micBuffer = new BufferedWaveProvider(_micCapture.WaveFormat)
            {
                DiscardOnBufferOverflow = true,
                BufferDuration = TimeSpan.FromMilliseconds(200),
                ReadFully = true
            };

            float micVol = Settings.IsMicMuted ? 0f : (float)(Settings.MicVolume / 100.0);
            var waveProvider = BuildCompatibleProviderFromWaveProvider(_micBuffer, secDevice, micVol, out _micVolumeProvider);

            _micPlayer = new WasapiOut(secDevice, AudioClientShareMode.Shared, useEventSync: true, latency: 60);
            _micPlayer.Init(waveProvider);
            _micPlayer.Play();

            _micCapture.DataAvailable += (s, e) =>
            {
                if (_micBuffer != null && e.BytesRecorded > 0)
                {
                    _micBuffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
                }
            };

            _micCapture.StartRecording();
            StatusMessageChanged?.Invoke("Mikrofon wird an das 2. Gerät durchgeschleift.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Starten des Mikrofon-Durchschleifens: {ex.Message}");
            StatusMessageChanged?.Invoke($"Mikrofon-Durchschleifen fehlgeschlagen: {ex.Message}");
            StopMicPassthrough();
        }
    }

    public void StopMicPassthrough()
    {
        try
        {
            if (_micCapture != null)
            {
                _micCapture.StopRecording();
                _micCapture.Dispose();
                _micCapture = null;
            }

            if (_micPlayer != null)
            {
                _micPlayer.Stop();
                _micPlayer.Dispose();
                _micPlayer = null;
            }

            _micBuffer = null;
            _micVolumeProvider = null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Stoppen des Mikrofon-Durchschleifens: {ex.Message}");
        }
    }

    public void UpdateMicVolume()
    {
        if (_micVolumeProvider != null)
        {
            _micVolumeProvider.Volume = Settings.IsMicMuted ? 0f : (float)(Settings.MicVolume / 100.0);
        }
    }

    // ==========================================
    // AUDIO PROVIDER FORMAT-ADAPTATION
    // ==========================================

    private static IWaveProvider BuildCompatibleProvider(AudioFileReader reader, MMDevice device, float volume)
    {
        ISampleProvider sampleProvider = reader;
        reader.Volume = volume;

        var mixFormat = device.AudioClient.MixFormat;

        // Sample-Rate anpassen, falls abweichend
        if (sampleProvider.WaveFormat.SampleRate != mixFormat.SampleRate)
        {
            sampleProvider = new WdlResamplingSampleProvider(sampleProvider, mixFormat.SampleRate);
        }

        // Kanalanzahl anpassen (Mono -> Stereo)
        if (sampleProvider.WaveFormat.Channels == 1 && mixFormat.Channels == 2)
        {
            sampleProvider = new MonoToStereoSampleProvider(sampleProvider);
        }

        // Format an Device MixFormat anpassen
        if (mixFormat.BitsPerSample == 16 && mixFormat.Encoding == WaveFormatEncoding.Pcm)
        {
            return sampleProvider.ToWaveProvider16();
        }

        return sampleProvider.ToWaveProvider();
    }

    private static IWaveProvider BuildCompatibleProviderFromWaveProvider(
        IWaveProvider inputProvider,
        MMDevice device,
        float volume,
        out VolumeSampleProvider volumeSampleProvider)
    {
        ISampleProvider sampleProvider = inputProvider.ToSampleProvider();
        volumeSampleProvider = new VolumeSampleProvider(sampleProvider) { Volume = volume };
        sampleProvider = volumeSampleProvider;

        var mixFormat = device.AudioClient.MixFormat;

        if (sampleProvider.WaveFormat.SampleRate != mixFormat.SampleRate)
        {
            sampleProvider = new WdlResamplingSampleProvider(sampleProvider, mixFormat.SampleRate);
        }

        if (sampleProvider.WaveFormat.Channels == 1 && mixFormat.Channels == 2)
        {
            sampleProvider = new MonoToStereoSampleProvider(sampleProvider);
        }

        if (mixFormat.BitsPerSample == 16 && mixFormat.Encoding == WaveFormatEncoding.Pcm)
        {
            return sampleProvider.ToWaveProvider16();
        }

        return sampleProvider.ToWaveProvider();
    }

    // ==========================================
    // SETTINGS PERSISTENZ
    // ==========================================

    private static AudioSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                string json = File.ReadAllText(SettingsFilePath);
                var settings = JsonSerializer.Deserialize<AudioSettings>(json);
                if (settings != null) return settings;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Laden der Audio-Einstellungen: {ex.Message}");
        }

        return new AudioSettings();
    }

    public void SaveSettings()
    {
        try
        {
            string json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsFilePath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Fehler beim Speichern der Audio-Einstellungen: {ex.Message}");
        }
    }

    public void Dispose()
    {
        Stop();
        StopMicPassthrough();
    }
}