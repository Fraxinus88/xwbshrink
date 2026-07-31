namespace XwbTool;

/// <summary>
/// Format tags used by XACT3 wave banks' MiniWaveFormat.
/// </summary>
internal enum FormatTag : uint
{
    Pcm = 0,
    Xma = 1,
    Adpcm = 2,
    Wma = 3,
}

/// <summary>
/// Packs/unpacks the 32-bit MiniWaveFormat field exactly as defined by
/// FAudio's FACTWaveBankMiniWaveFormat / DirectXTK's MINIWAVEFORMAT:
///
///   bits  0-1  : wFormatTag   (2 bits)
///   bits  2-4  : nChannels    (3 bits)
///   bits  5-22 : nSamplesPerSec (18 bits)
///   bits 23-30 : wBlockAlign  (8 bits)
///   bit  31    : wBitsPerSample (1 bit) — PCM only (0=8bit, 1=16bit)
///
/// For ADPCM, wBlockAlign does NOT hold a byte count directly — it holds
/// (perChannelBlockBytes - 22), per ADPCM_BLOCKALIGN_CONVERSION_OFFSET.
/// </summary>
internal readonly struct MiniWaveFormat
{
    public const uint AdpcmBlockAlignConversionOffset = 22;

    public FormatTag Tag { get; init; }
    public int Channels { get; init; }
    public int SamplesPerSec { get; init; }
    public int BlockAlignField { get; init; } // raw 8-bit field value, meaning depends on Tag
    public bool Is16Bit { get; init; }         // PCM only

    public static MiniWaveFormat Unpack(uint value)
    {
        return new MiniWaveFormat
        {
            Tag = (FormatTag)(value & 0x3),
            Channels = (int)((value >> 2) & 0x7),
            SamplesPerSec = (int)((value >> 5) & 0x3FFFF),
            BlockAlignField = (int)((value >> 23) & 0xFF),
            Is16Bit = ((value >> 31) & 0x1) != 0,
        };
    }

    public uint Pack()
    {
        uint value = 0;
        value |= (uint)Tag & 0x3;
        value |= ((uint)Channels & 0x7) << 2;
        value |= ((uint)SamplesPerSec & 0x3FFFF) << 5;
        value |= ((uint)BlockAlignField & 0xFF) << 23;
        value |= (Is16Bit ? 1u : 0u) << 31;
        return value;
    }

    /// <summary>Total bytes for one ADPCM block across all channels combined.</summary>
    public int AdpcmBlockAlignBytes()
        => (BlockAlignField + (int)AdpcmBlockAlignConversionOffset) * Channels;

    /// <summary>Samples per block, per channel, for ADPCM.</summary>
    public int AdpcmSamplesPerBlock()
        => AdpcmBlockAlignBytes() * 2 / Channels - 12;

    public static MiniWaveFormat ForPcm(int channels, int sampleRate, bool is16Bit)
        => new()
        {
            Tag = FormatTag.Pcm,
            Channels = channels,
            SamplesPerSec = sampleRate,
            BlockAlignField = channels * (is16Bit ? 2 : 1), // PCM: field IS the block align in bytes
            Is16Bit = is16Bit,
        };

    public static MiniWaveFormat ForAdpcm(int channels, int sampleRate, int samplesPerBlock)
    {
        // AdpcmSamplesPerBlock() = (perChannelBytes*2/nChannels) - 12, where
        // perChannelBytes = (field + 22) * nChannels.
        // Solve for field: field = (samplesPerBlock + 12) / 2 - 22
        int field = (samplesPerBlock + 12) / 2 - (int)AdpcmBlockAlignConversionOffset;
        if (field < 0 || field > 255)
            throw new ArgumentOutOfRangeException(nameof(samplesPerBlock),
                $"samplesPerBlock={samplesPerBlock} doesn't fit the 8-bit wBlockAlign field (valid range yields field 0-255, got {field})");

        return new MiniWaveFormat
        {
            Tag = FormatTag.Adpcm,
            Channels = channels,
            SamplesPerSec = sampleRate,
            BlockAlignField = field,
            Is16Bit = false, // meaningless for ADPCM but keep deterministic
        };
    }
}
