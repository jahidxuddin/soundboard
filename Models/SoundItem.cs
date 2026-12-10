using System;

namespace Soundboard.Models;

public class SoundItem
{
    public required string Name { get; set; }
    public required string FilePath { get; set; }
    public required bool IsFavorite { get; set; }
    public TimeSpan Duration { get; set; }
}