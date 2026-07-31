namespace XwbTool;

internal sealed class WaveBankEntry
{
    public uint Flags { get; set; }          // 4-bit entry flags (loop cache, read-ahead, etc.)
    public uint Duration { get; set; }        // in samples, at this entry's own sample rate
    public MiniWaveFormat Format { get; set; }

    public uint LoopStartSample { get; set; }
    public uint LoopTotalSamples { get; set; }

    /// <summary>Raw audio bytes for this entry, in whatever codec Format.Tag says.</summary>
    public byte[] Data { get; set; } = Array.Empty<byte>();

    public string? Name { get; set; } // from the entry names segment, if present

    public bool IsPcm => Format.Tag == FormatTag.Pcm;
    public bool IsAdpcm => Format.Tag == FormatTag.Adpcm;
}
