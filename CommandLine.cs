namespace XwbTool;

internal sealed class Options
{
    public string Command { get; set; } = "";
    public List<string> InputPatterns { get; set; } = new();
    public string? ExplicitOutput { get; set; } // only valid with a single, non-glob input
    public int TargetSampleRate { get; set; } = 22050;
    public bool ForceMono { get; set; } = true;
    public bool MakeBackup { get; set; } = true;
    public int SamplesPerBlock { get; set; } = AdpcmEncoder.DefaultSamplesPerBlock;
}

internal static class CommandLine
{
    public static Options? Parse(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return null;
        }

        var opts = new Options { Command = args[0].ToLowerInvariant() };
        var positional = new List<string>();

        for (int i = 1; i < args.Length; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "--rate":
                    opts.TargetSampleRate = int.Parse(args[++i]);
                    break;
                case "--keep-stereo":
                    opts.ForceMono = false;
                    break;
                case "--no-backup":
                    opts.MakeBackup = false;
                    break;
                case "--samples-per-block":
                    opts.SamplesPerBlock = int.Parse(args[++i]);
                    break;
                case "-h":
                case "--help":
                    PrintUsage();
                    return null;
                default:
                    positional.Add(a);
                    break;
            }
        }

        if (opts.Command != "optimize")
        {
            Console.WriteLine($"Unknown command '{opts.Command}'.");
            PrintUsage();
            return null;
        }

        if (positional.Count == 0)
        {
            Console.WriteLine("No input file(s) given.");
            PrintUsage();
            return null;
        }

        bool hasGlob = positional[0].IndexOf('*') >= 0 || positional[0].IndexOf('?') >= 0;

        if (positional.Count == 1)
        {
            opts.InputPatterns.Add(positional[0]);
        }
        else if (positional.Count == 2 && !hasGlob)
        {
            opts.InputPatterns.Add(positional[0]);
            opts.ExplicitOutput = positional[1];
        }
        else
        {
            // Multiple explicit files, or a glob with extra args: treat all as input patterns.
            opts.InputPatterns.AddRange(positional);
        }

        return opts;
    }

    public static void PrintUsage()
    {
        Console.WriteLine(@"
xwbshrink — shrink XACT wave banks (.xwb) for low-memory devices.
By default: downsample to 22050Hz, mix to mono, encode as MS-ADPCM.

Usage:
  xwbshrink optimize <file.xwb>                 In-place (backs up original as file.xwb.bak)
  xwbshrink optimize <in.xwb> <out.xwb>          Write to a different file
  xwbshrink optimize <pattern*.xwb>              Process every match, in-place

Options:
  --rate <Hz>              Target sample rate (default: 22050)
  --keep-stereo            Don't downmix stereo to mono
  --no-backup              Don't write a .bak copy when converting in-place
  --samples-per-block <n>  ADPCM block size in samples (default: 496)
");
    }
}
