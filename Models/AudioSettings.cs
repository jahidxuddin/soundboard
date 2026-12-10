namespace Soundboard.Models;

public class AudioSettings
{
    public string? PrimaryDeviceId { get; set; }
    public bool IsPrimaryEnabled { get; set; } = true;
    public double PrimaryVolume { get; set; } = 100;

    public string? SecondaryDeviceId { get; set; }
    public bool IsSecondaryEnabled { get; set; } = true;
    public double SecondaryVolume { get; set; } = 100;

    public string? MicrophoneDeviceId { get; set; }
    public bool IsMicPassthroughEnabled { get; set; } = false;
    public double MicVolume { get; set; } = 100;
    public bool IsMicMuted { get; set; } = false;

    public double MasterVolume { get; set; } = 80;
}
