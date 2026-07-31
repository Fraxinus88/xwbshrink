# xwbshrink

Shrinks XACT wave banks (`.xwb`) for low-memory handhelds. By default:
downsamples PCM audio to 22050Hz, mixes stereo down to mono, and encodes
everything as MS-ADPCM (~4:1 vs 16-bit PCM, on top of the sample-rate/channel
savings). Already-ADPCM entries are left alone. No FFmpeg, no SoX, no NuGet
packages — resampling, downmixing, and the ADPCM codec are all hand-written
against the .NET base class library.

## Build

Requires the .NET 6 SDK (for the `dotnet` CLI/compiler) **and** the
.NET Framework 4.8 Targeting Pack (reference assemblies for the older BCL
surface — ships with Visual Studio, or a small standalone download from
Microsoft if you don't have VS installed).

```
.\build.ps1
```

Output: `bin\Release\net48\xwbshrink.exe` — a single small file (no bundled
runtime, no dependencies beyond what Mono/the .NET Framework CLR already
provide). This exact same file runs on both platforms:

```
# Windows (uses the .NET Framework CLR already on your machine)
.\bin\Release\net48\xwbshrink.exe optimize path\to\SFXWaveBank.xwb

# Device (uses the Mono already shipped for the game itself — no separate
# arm64 build or publish step needed at all)
mono xwbshrink.exe optimize Content/Audio/SFXWaveBank.xwb
```

Just copy `xwbshrink.exe` over to the device (USB/SD/network share) — that's
the entire deployment.

## Usage

```
xwbshrink optimize soundbank.xwb                  # in-place, backs up to soundbank.xwb.bak
xwbshrink optimize soundbank.xwb small.xwb        # write to a different file
xwbshrink optimize Content\Audio\*.xwb            # every match, in-place

Options:
  --rate <Hz>              default 22050
  --keep-stereo            skip the mono downmix
  --no-backup
  --samples-per-block <n>  ADPCM block size, default 496
```

## Status

The net6.0 version of this was built and tested: it correctly processed a
real SFXWaveBank.xwb (471 entries, 100.3MB → 8.0MB with default settings).
The core encoding math was separately verified before that — a Python/numpy
prototype round-tripped through a hand-written decoder (59dB SNR on a clean
tone), then the C# port was cross-checked line-for-line against that
verified prototype and produced byte-identical output.

**The net48 retarget (for running directly under Mono) is new and
unbuilt** — the changes were mechanical (swap a few .NET Core-only APIs for
Framework-compatible equivalents: `Contains(char)`→`IndexOf`, `Span<T>`→
`Buffer.BlockCopy`, the 3-arg `File.Move`→delete+move, plus an `init`-accessor
compiler shim) but I have no way to compile C# in this environment, so
this specific build hasn't been test-compiled the way the net6.0 one was.
Rebuild and re-run the same SFXWaveBank test before trusting it further —
if the numbers come back matching what you got before (471 entries, ~92%
reduction with defaults), the retarget was clean.

## Known limitations

- Only header version 44 (standard XACT3, non-compact) is supported —
  compact wave banks and other header versions raise a clear error rather
  than silently producing something wrong.
- Big-endian (Xbox 360) wave banks are rejected outright.
- XMA/WMA entries are left untouched (those need console-specific or
  licensed decoders this tool doesn't have).
- Loop points are rescaled proportionally when the sample rate changes;
  this assumes loop start/length were originally sample-accurate. Worth an
  ear on any looping ambience/music specifically.
