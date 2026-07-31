namespace XwbTool;

internal static class AudioProcessor
{
    /// <summary>
    /// Decode raw PCM bytes (8-bit unsigned or 16-bit signed, per the
    /// entry's MiniWaveFormat) into interleaved 16-bit signed samples.
    /// </summary>
    public static short[] DecodeToInt16(byte[] raw, MiniWaveFormat fmt)
    {
        if (fmt.Tag != FormatTag.Pcm)
            throw new InvalidOperationException("DecodeToInt16 only supports PCM entries.");

        if (fmt.Is16Bit)
        {
            int count = raw.Length / 2;
            var outp = new short[count];
            Buffer.BlockCopy(raw, 0, outp, 0, count * 2);
            return outp;
        }
        else
        {
            // 8-bit PCM WAV/XACT data is unsigned, 128 = zero.
            var outp = new short[raw.Length];
            for (int i = 0; i < raw.Length; i++)
                outp[i] = (short)((raw[i] - 128) << 8);
            return outp;
        }
    }

    /// <summary>
    /// Downmix interleaved multi-channel samples to mono by averaging
    /// channels per frame. No-op if already mono.
    /// </summary>
    public static short[] DownmixToMono(short[] interleaved, int channels)
    {
        if (channels <= 1) return interleaved;

        int frames = interleaved.Length / channels;
        var outp = new short[frames];
        for (int f = 0; f < frames; f++)
        {
            long sum = 0;
            for (int c = 0; c < channels; c++)
                sum += interleaved[f * channels + c];
            outp[f] = (short)Utils.Clamp(sum / channels, short.MinValue, short.MaxValue);
        }
        return outp;
    }

    /// <summary>
    /// Linear-interpolation resample. Good enough for game SFX/music at
    /// these target rates — not audiophile-grade, but this whole pipeline
    /// is already lossy (ADPCM) so a sinc resampler wouldn't buy much.
    /// Operates on interleaved data at any channel count.
    /// </summary>
    public static short[] Resample(short[] interleaved, int channels, int fromRate, int toRate)
    {
        if (fromRate == toRate) return interleaved;
        if (fromRate <= 0 || toRate <= 0)
            throw new ArgumentException("Sample rates must be positive.");

        int framesIn = interleaved.Length / channels;
        if (framesIn == 0) return Array.Empty<short>();

        double ratio = (double)fromRate / toRate;
        int framesOut = (int)Math.Round(framesIn / ratio);
        if (framesOut < 1) framesOut = 1;

        var outp = new short[framesOut * channels];
        for (int f = 0; f < framesOut; f++)
        {
            double srcPos = f * ratio;
            int i0 = (int)Math.Floor(srcPos);
            int i1 = Math.Min(i0 + 1, framesIn - 1);
            i0 = Math.Min(i0, framesIn - 1);
            double frac = srcPos - i0;

            for (int c = 0; c < channels; c++)
            {
                double s0 = interleaved[i0 * channels + c];
                double s1 = interleaved[i1 * channels + c];
                double v = s0 + (s1 - s0) * frac;
                outp[f * channels + c] = (short)Utils.Clamp((long)Math.Round(v), short.MinValue, short.MaxValue);
            }
        }
        return outp;
    }

    /// <summary>Rescale a sample-position value (Duration, LoopStart, LoopTotal) between sample rates.</summary>
    public static uint RescaleSampleCount(uint value, int fromRate, int toRate)
    {
        if (fromRate == toRate) return value;
        return (uint)Math.Round((double)value * toRate / fromRate);
    }
}
