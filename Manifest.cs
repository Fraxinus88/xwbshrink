namespace XwbTool;

internal sealed class ConversionManifest
{
    public int TotalEntries { get; set; }
    public int ConvertedToMono { get; set; }
    public int Resampled { get; set; }
    public int ConvertedToAdpcm { get; set; }
    public int SkippedAlreadyAdpcm { get; set; }
    public int SkippedOtherCodec { get; set; }

    public long OriginalSize { get; set; }
    public long NewSize { get; set; }

    public void PrintSummary(string bankName)
    {
        Console.WriteLine($"Found {TotalEntries} sounds in '{bankName}'");
        Console.WriteLine();
        Console.WriteLine("Converting:");
        if (ConvertedToMono > 0) Console.WriteLine($"  {ConvertedToMono,4} -> mono");
        if (Resampled > 0) Console.WriteLine($"  {Resampled,4} -> resampled");
        if (ConvertedToAdpcm > 0) Console.WriteLine($"  {ConvertedToAdpcm,4} -> ADPCM");
        if (SkippedAlreadyAdpcm > 0) Console.WriteLine($"  {SkippedAlreadyAdpcm,4} already ADPCM, left as-is");
        if (SkippedOtherCodec > 0) Console.WriteLine($"  {SkippedOtherCodec,4} unrecognized codec, left as-is");
        Console.WriteLine();

        long saved = OriginalSize - NewSize;
        double pct = OriginalSize > 0 ? (100.0 * saved / OriginalSize) : 0;
        Console.WriteLine($"Original size : {Utils.HumanBytes(OriginalSize)}");
        Console.WriteLine($"New size      : {Utils.HumanBytes(NewSize)}");
        Console.WriteLine($"Saved         : {Utils.HumanBytes(saved)} ({pct:0.0}%)");
        Console.WriteLine();
    }
}
