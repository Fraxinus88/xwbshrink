namespace XwbTool;

/// <summary>
/// Full in-memory representation of a wave bank, enough to round-trip a
/// file: entries with their audio data, plus the raw bytes of any segment
/// we don't need to interpret (seek tables, entry names) so they pass
/// through unchanged.
/// </summary>
internal sealed class WaveBank
{
    public const uint Signature = 0x444E4257; // 'WBND' little-endian read as uint32
    public const uint ExpectedHeaderVersion = 44;

    public uint ToolVersion { get; set; }
    public uint HeaderVersion { get; set; }

    public uint Flags { get; set; }
    public string BankName { get; set; } = "";
    public uint Alignment { get; set; }
    public bool IsCompact { get; set; }
    public MiniWaveFormat CompactFormat { get; set; } // only meaningful if IsCompact
    public byte[] BuildTimeRaw { get; set; } = new byte[8];

    public List<WaveBankEntry> Entries { get; set; } = new();

    public uint EntryNameElementSize { get; set; }
    public byte[] EntryNamesRaw { get; set; } = Array.Empty<byte>(); // pass-through

    public byte[] SeekTablesRaw { get; set; } = Array.Empty<byte>(); // pass-through

    public long OriginalFileSize { get; set; }
}

internal static class XwbReader
{
    private const int HeaderSize = 52;
    private const int BankDataSize = 96;
    private const int EntrySize = 24;
    private const int SegmentCount = 5;

    private const int SegIdxBankData = 0;
    private const int SegIdxEntryMetadata = 1;
    private const int SegIdxSeekTables = 2;
    private const int SegIdxEntryNames = 3;
    private const int SegIdxEntryWaveData = 4;

    private const uint FlagsCompact = 0x00020000;

    public static WaveBank Read(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        using var ms = new MemoryStream(data);
        using var br = new BinaryReader(ms);

        uint signature = br.ReadUInt32();
        if (signature != WaveBank.Signature)
        {
            if (signature == 0x574E4244) // 'DNBW' — big-endian (Xbox 360) file
                throw new NotSupportedException(
                    $"{path}: this is a big-endian (Xbox 360) wave bank. Not supported — this tool targets PC/desktop XACT3 wave banks.");
            throw new InvalidDataException($"{path}: not a recognized XWB file (bad signature).");
        }

        uint toolVersion = br.ReadUInt32();
        uint headerVersion = br.ReadUInt32();
        if (headerVersion != WaveBank.ExpectedHeaderVersion)
        {
            throw new NotSupportedException(
                $"{path}: header version {headerVersion} (expected {WaveBank.ExpectedHeaderVersion}). " +
                "This wave bank uses a different XACT header layout than this tool supports — " +
                "aborting rather than guessing at the format.");
        }

        var segments = new (uint offset, uint length)[SegmentCount];
        for (int i = 0; i < SegmentCount; i++)
            segments[i] = (br.ReadUInt32(), br.ReadUInt32());

        // --- Bank data ---
        ms.Position = segments[SegIdxBankData].offset;
        uint flags = br.ReadUInt32();
        uint entryCount = br.ReadUInt32();
        byte[] bankNameBytes = br.ReadBytes(64);
        int nameLen = Array.IndexOf(bankNameBytes, (byte)0);
        string bankName = System.Text.Encoding.ASCII.GetString(bankNameBytes, 0, nameLen < 0 ? bankNameBytes.Length : nameLen);
        uint entryMetaDataElementSize = br.ReadUInt32();
        uint entryNameElementSize = br.ReadUInt32();
        uint alignment = br.ReadUInt32();
        uint compactFormatRaw = br.ReadUInt32();
        byte[] buildTimeRaw = br.ReadBytes(8);

        bool isCompact = (flags & FlagsCompact) != 0;
        if (isCompact)
        {
            throw new NotSupportedException(
                $"{path}: this is a COMPACT wave bank (all entries share one format). " +
                "Compact banks aren't supported by this tool yet — the entries don't have " +
                "individual PlayRegions the way this converter expects.");
        }
        if (entryMetaDataElementSize != EntrySize)
        {
            throw new NotSupportedException(
                $"{path}: entry metadata element size is {entryMetaDataElementSize}, expected {EntrySize}. " +
                "Unrecognized entry layout — aborting.");
        }

        var bank = new WaveBank
        {
            ToolVersion = toolVersion,
            HeaderVersion = headerVersion,
            Flags = flags,
            BankName = bankName,
            Alignment = alignment,
            IsCompact = false,
            CompactFormat = MiniWaveFormat.Unpack(compactFormatRaw),
            BuildTimeRaw = buildTimeRaw,
            EntryNameElementSize = entryNameElementSize,
            OriginalFileSize = data.Length,
        };

        // --- Entries ---
        ms.Position = segments[SegIdxEntryMetadata].offset;
        var entries = new List<WaveBankEntry>((int)entryCount);
        var playRegions = new List<(uint offset, uint length)>((int)entryCount);
        for (int i = 0; i < entryCount; i++)
        {
            uint flagsAndDuration = br.ReadUInt32();
            uint entryFlags = flagsAndDuration & 0xF;
            uint duration = flagsAndDuration >> 4;

            uint formatRaw = br.ReadUInt32();
            uint playOffset = br.ReadUInt32();
            uint playLength = br.ReadUInt32();
            uint loopStart = br.ReadUInt32();
            uint loopTotal = br.ReadUInt32();

            entries.Add(new WaveBankEntry
            {
                Flags = entryFlags,
                Duration = duration,
                Format = MiniWaveFormat.Unpack(formatRaw),
                LoopStartSample = loopStart,
                LoopTotalSamples = loopTotal,
                // Data filled in below once we know the wave data segment offset
            });
            playRegions.Add((playOffset, playLength));
        }

        // --- Entry names (pass-through) ---
        var namesSeg = segments[SegIdxEntryNames];
        bank.EntryNamesRaw = namesSeg.length > 0
            ? Slice(data, (int)namesSeg.offset, (int)namesSeg.length)
            : Array.Empty<byte>();

        // --- Seek tables (pass-through) ---
        var seekSeg = segments[SegIdxSeekTables];
        bank.SeekTablesRaw = seekSeg.length > 0
            ? Slice(data, (int)seekSeg.offset, (int)seekSeg.length)
            : Array.Empty<byte>();

        // --- Wave data ---
        var waveSeg = segments[SegIdxEntryWaveData];
        for (int i = 0; i < entries.Count; i++)
        {
            var (playOffset, playLength) = playRegions[i];
            entries[i].Data = Slice(data, (int)(waveSeg.offset + playOffset), (int)playLength);
        }

        bank.Entries = entries;
        return bank;
    }

    private static byte[] Slice(byte[] source, int offset, int length)
    {
        var result = new byte[length];
        Buffer.BlockCopy(source, offset, result, 0, length);
        return result;
    }
}
