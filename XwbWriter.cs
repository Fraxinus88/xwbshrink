namespace XwbTool;

internal static class XwbWriter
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

    public static void Write(WaveBank bank, string path)
    {
        // --- Lay out the wave data segment, respecting entry alignment ---
        uint alignment = bank.Alignment == 0 ? 1 : bank.Alignment;
        var playOffsets = new uint[bank.Entries.Count];
        var playLengths = new uint[bank.Entries.Count];

        using var waveMs = new MemoryStream();
        for (int i = 0; i < bank.Entries.Count; i++)
        {
            uint aligned = Utils.AlignUp((uint)waveMs.Position, alignment);
            if (aligned > waveMs.Position)
            {
                byte[] pad = new byte[aligned - waveMs.Position];
                waveMs.Write(pad, 0, pad.Length);
            }

            playOffsets[i] = (uint)waveMs.Position;
            var data = bank.Entries[i].Data;
            waveMs.Write(data, 0, data.Length);
            playLengths[i] = (uint)data.Length;
        }
        byte[] waveData = waveMs.ToArray();

        // --- Segment offsets (fixed physical order: header, bankdata, entries, seektables, names, wavedata) ---
        uint offBankData = HeaderSize;
        uint offEntries = offBankData + BankDataSize;
        uint offSeekTables = offEntries + (uint)(EntrySize * bank.Entries.Count);
        uint offNames = offSeekTables + (uint)bank.SeekTablesRaw.Length;
        uint offWaveData = offNames + (uint)bank.EntryNamesRaw.Length;
        // Wave data segment itself gets its own alignment relative to file start
        offWaveData = Utils.AlignUp(offWaveData, Math.Max(alignment, 16));

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var bw = new BinaryWriter(fs);

        // --- Header ---
        bw.Write(WaveBank.Signature);
        bw.Write(bank.ToolVersion);
        bw.Write(bank.HeaderVersion);

        var segments = new (uint offset, uint length)[SegmentCount];
        segments[SegIdxBankData] = (offBankData, BankDataSize);
        segments[SegIdxEntryMetadata] = (offEntries, (uint)(EntrySize * bank.Entries.Count));
        segments[SegIdxSeekTables] = (offSeekTables, (uint)bank.SeekTablesRaw.Length);
        segments[SegIdxEntryNames] = (offNames, (uint)bank.EntryNamesRaw.Length);
        segments[SegIdxEntryWaveData] = (offWaveData, (uint)waveData.Length);

        foreach (var (offset, length) in segments)
        {
            bw.Write(offset);
            bw.Write(length);
        }

        // --- Bank data ---
        System.Diagnostics.Debug.Assert(fs.Position == offBankData);
        bw.Write(bank.Flags);
        bw.Write((uint)bank.Entries.Count);
        byte[] nameBytes = new byte[64];
        var nameSrc = System.Text.Encoding.ASCII.GetBytes(bank.BankName);
        Array.Copy(nameSrc, nameBytes, Math.Min(nameSrc.Length, 63));
        bw.Write(nameBytes);
        bw.Write((uint)EntrySize);
        bw.Write(bank.EntryNameElementSize);
        bw.Write(alignment);
        bw.Write(bank.CompactFormat.Pack());
        bw.Write(bank.BuildTimeRaw);

        // --- Entries ---
        System.Diagnostics.Debug.Assert(fs.Position == offEntries);
        for (int i = 0; i < bank.Entries.Count; i++)
        {
            var e = bank.Entries[i];
            uint flagsAndDuration = (e.Flags & 0xF) | (e.Duration << 4);
            bw.Write(flagsAndDuration);
            bw.Write(e.Format.Pack());
            bw.Write(playOffsets[i]);
            bw.Write(playLengths[i]);
            bw.Write(e.LoopStartSample);
            bw.Write(e.LoopTotalSamples);
        }

        // --- Seek tables (pass-through) ---
        System.Diagnostics.Debug.Assert(fs.Position == offSeekTables);
        bw.Write(bank.SeekTablesRaw);

        // --- Entry names (pass-through) ---
        System.Diagnostics.Debug.Assert(fs.Position == offNames);
        bw.Write(bank.EntryNamesRaw);

        // --- Wave data ---
        if (fs.Position < offWaveData)
            bw.Write(new byte[offWaveData - fs.Position]);
        bw.Write(waveData);
    }
}
