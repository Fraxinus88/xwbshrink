using System.Linq;
using XwbTool;

var opts = CommandLine.Parse(args);
if (opts is null) return 1;

var files = new List<string>();
foreach (var pattern in opts.InputPatterns)
{
    string dir = Path.GetDirectoryName(pattern) is { Length: > 0 } d ? d : ".";
    string filePattern = Path.GetFileName(pattern);
    if (filePattern.IndexOf('*') >= 0 || filePattern.IndexOf('?') >= 0)
    {
        if (Directory.Exists(dir))
            files.AddRange(Directory.GetFiles(dir, filePattern).OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
    }
    else
    {
        files.Add(pattern);
    }
}

if (files.Count == 0)
{
    Console.WriteLine("No matching .xwb files found.");
    return 1;
}

if (opts.ExplicitOutput != null && files.Count > 1)
{
    Console.WriteLine("An explicit output path only makes sense with a single input file.");
    return 1;
}

int failures = 0;
foreach (var file in files)
{
    try
    {
        ProcessFile(file, opts);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"!! Failed on {file}: {ex.Message}");
        failures++;
    }
}

return failures == 0 ? 0 : 1;


static void ProcessFile(string inputPath, Options opts)
{
    string outputPath = opts.ExplicitOutput ?? inputPath;
    bool inPlace = string.Equals(Path.GetFullPath(outputPath), Path.GetFullPath(inputPath), StringComparison.OrdinalIgnoreCase);

    Console.WriteLine($"Reading {Path.GetFileName(inputPath)}...");
    var bank = XwbReader.Read(inputPath);

    var manifest = new ConversionManifest
    {
        TotalEntries = bank.Entries.Count,
        OriginalSize = bank.OriginalFileSize,
    };

    foreach (var entry in bank.Entries)
    {
        if (entry.Format.Tag == FormatTag.Adpcm)
        {
            manifest.SkippedAlreadyAdpcm++;
            continue;
        }
        if (entry.Format.Tag != FormatTag.Pcm)
        {
            manifest.SkippedOtherCodec++;
            continue;
        }

        int origChannels = entry.Format.Channels;
        int origRate = entry.Format.SamplesPerSec;

        short[] samples = AudioProcessor.DecodeToInt16(entry.Data, entry.Format);

        int channels = origChannels;
        if (opts.ForceMono && channels > 1)
        {
            samples = AudioProcessor.DownmixToMono(samples, channels);
            channels = 1;
            manifest.ConvertedToMono++;
        }

        int targetRate = opts.TargetSampleRate;
        if (targetRate != origRate)
        {
            samples = AudioProcessor.Resample(samples, channels, origRate, targetRate);
            manifest.Resampled++;
        }
        else
        {
            targetRate = origRate;
        }

        byte[] encoded = AdpcmEncoder.Encode(samples, channels, opts.SamplesPerBlock, out int trueFrames);

        if (entry.LoopTotalSamples > 0 || entry.LoopStartSample > 0)
        {
            entry.LoopStartSample = AudioProcessor.RescaleSampleCount(entry.LoopStartSample, origRate, targetRate);
            entry.LoopTotalSamples = AudioProcessor.RescaleSampleCount(entry.LoopTotalSamples, origRate, targetRate);
        }

        entry.Duration = (uint)trueFrames;
        entry.Format = MiniWaveFormat.ForAdpcm(channels, targetRate, opts.SamplesPerBlock);
        entry.Data = encoded;
        manifest.ConvertedToAdpcm++;
    }

    manifest.NewSize = HeaderOverheadEstimate(bank) + bank.Entries.Sum(e => (long)e.Data.Length);

    if (inPlace && opts.MakeBackup)
    {
        string backupPath = inputPath + ".bak";
        if (!File.Exists(backupPath))
            File.Copy(inputPath, backupPath);
        Console.WriteLine($"Backed up original to {Path.GetFileName(backupPath)}");
    }

    Console.WriteLine();
    manifest.PrintSummary(bank.BankName);

    Console.WriteLine($"Writing {Path.GetFileName(outputPath)}...");
    string tmpPath = outputPath + ".tmp";
    XwbWriter.Write(bank, tmpPath);
    if (File.Exists(outputPath)) File.Delete(outputPath);
    File.Move(tmpPath, outputPath);
    Console.WriteLine("Done.");
    Console.WriteLine();
}

static long HeaderOverheadEstimate(WaveBank bank)
    => 52 + 96 + (24 * bank.Entries.Count) + bank.SeekTablesRaw.Length + bank.EntryNamesRaw.Length;
