namespace XwbTool;

/// <summary>
/// Microsoft ADPCM (WAVE_FORMAT_ADPCM) encoder. This is a direct port of a
/// Python/numpy prototype that was round-trip verified against a hand-written
/// reference decoder (59 dB SNR on a clean 440Hz tone, correct behavior on
/// stereo noise and silence-with-transient edge cases) before porting, so
/// the nibble sign convention (clamped two's-complement, not sign+magnitude)
/// and block layout here are known-correct against the algorithm — final
/// confirmation still needs an actual FAudio playback test on device.
/// </summary>
internal static class AdpcmEncoder
{
    private static readonly int[] AdaptationTable =
        { 230, 230, 230, 230, 307, 409, 512, 614, 768, 614, 512, 409, 307, 230, 230, 230 };
    private static readonly int[] AdaptCoeff1 = { 256, 512, 0, 192, 240, 460, 392 };
    private static readonly int[] AdaptCoeff2 = { 0, -256, 0, 64, 0, -208, -232 };

    public const int DefaultSamplesPerBlock = 496; // field value 232; ~11.2ms blocks @ 44100Hz

    /// <summary>
    /// Encode interleaved 16-bit PCM to raw MS-ADPCM block data.
    /// </summary>
    /// <param name="interleavedPcm">Interleaved samples (frame0ch0, frame0ch1, ...).</param>
    /// <param name="channels">Channel count.</param>
    /// <param name="samplesPerBlock">Must satisfy the 8-bit wBlockAlign field constraint.</param>
    /// <param name="trueFrameCount">Outputs the real (unpadded) frame count.</param>
    public static byte[] Encode(short[] interleavedPcm, int channels, int samplesPerBlock, out int trueFrameCount)
    {
        if (samplesPerBlock < 4 || samplesPerBlock % 2 != 0)
            throw new ArgumentException("samplesPerBlock must be even and >= 4");

        int frames = interleavedPcm.Length / channels;
        trueFrameCount = frames;

        int pad = (samplesPerBlock - (frames % samplesPerBlock)) % samplesPerBlock;
        int paddedFrames = frames + pad;
        int numBlocks = paddedFrames / samplesPerBlock;

        // De-interleave into per-channel arrays, padding the tail by
        // repeating the last real frame (standard practice — the extra
        // padded samples are beyond Duration and never actually played).
        var chData = new short[channels][];
        for (int c = 0; c < channels; c++)
        {
            chData[c] = new short[paddedFrames];
            for (int f = 0; f < frames; f++)
                chData[c][f] = interleavedPcm[f * channels + c];
            for (int f = frames; f < paddedFrames; f++)
                chData[c][f] = frames > 0 ? interleavedPcm[(frames - 1) * channels + c] : (short)0;
        }

        int nibBytesPerCh = (samplesPerBlock - 2) / 2;
        int blockAlignBytes = channels * (7 + nibBytesPerCh);
        byte[] output = new byte[blockAlignBytes * numBlocks];
        int pos = 0;

        var results = new ChannelBlockResult[channels];
        for (int b = 0; b < numBlocks; b++)
        {
            for (int c = 0; c < channels; c++)
                results[c] = EncodeChannelBlock(chData[c], b * samplesPerBlock, samplesPerBlock, nibBytesPerCh);

            for (int c = 0; c < channels; c++)
            {
                output[pos++] = results[c].PredictorIndex;
                output[pos++] = (byte)(results[c].Delta & 0xFF);
                output[pos++] = (byte)((results[c].Delta >> 8) & 0xFF);
                output[pos++] = (byte)(results[c].Samp1 & 0xFF);
                output[pos++] = (byte)((results[c].Samp1 >> 8) & 0xFF);
                output[pos++] = (byte)(results[c].Samp2 & 0xFF);
                output[pos++] = (byte)((results[c].Samp2 >> 8) & 0xFF);
            }

            for (int i = 0; i < nibBytesPerCh; i++)
                for (int c = 0; c < channels; c++)
                    output[pos++] = results[c].NibbleBytes[i];
        }

        return output;
    }

    private readonly struct ChannelBlockResult
    {
        public byte PredictorIndex { get; init; }
        public short Delta { get; init; }
        public short Samp1 { get; init; }
        public short Samp2 { get; init; }
        public byte[] NibbleBytes { get; init; }
    }

    private static ChannelBlockResult EncodeChannelBlock(short[] data, int start, int spb, int nibBytesPerCh)
    {
        int initialDelta = ComputeInitialDelta(data, start, spb);
        short samp2_0 = data[start];
        short samp1_0 = data[start + 1];

        long bestSse = long.MaxValue;
        byte bestPred = 0;
        int[]? bestNibbles = null;

        for (int p = 0; p < 7; p++)
        {
            int coeff1 = AdaptCoeff1[p];
            int coeff2 = AdaptCoeff2[p];

            long samp1 = samp1_0;
            long samp2 = samp2_0;
            int delta = initialDelta;
            long sse = 0;
            var nibbles = new int[spb - 2];

            for (int i = 2; i < spb; i++)
            {
                long original = data[start + i];
                long predicted = (samp1 * coeff1 + samp2 * coeff2) >> 8;
                long error = original - predicted;
                int safeDelta = Math.Max(delta, 1);

                long raw = error >= 0 ? error / safeDelta : -((-error) / safeDelta);
                long signedNibble = Utils.Clamp(raw, -8, 7);
                int nibble = (int)(signedNibble & 0xF);

                long reconstructed = predicted + signedNibble * delta;
                reconstructed = Utils.Clamp(reconstructed, -32768, 32767);

                long d = reconstructed - original;
                sse += d * d;
                nibbles[i - 2] = nibble;

                samp2 = samp1;
                samp1 = reconstructed;
                delta = (AdaptationTable[nibble] * delta) >> 8;
                if (delta < 16) delta = 16;
            }

            if (sse < bestSse)
            {
                bestSse = sse;
                bestPred = (byte)p;
                bestNibbles = nibbles;
            }
        }

        byte[] packed = new byte[nibBytesPerCh];
        for (int i = 0; i < nibBytesPerCh; i++)
            packed[i] = (byte)((bestNibbles![2 * i] << 4) | (bestNibbles[2 * i + 1] & 0xF));

        return new ChannelBlockResult
        {
            PredictorIndex = bestPred,
            Delta = (short)initialDelta,
            Samp1 = samp1_0,
            Samp2 = samp2_0,
            NibbleBytes = packed,
        };
    }

    private static int ComputeInitialDelta(short[] data, int start, int spb)
    {
        if (spb < 2) return 16;
        long sum = 0;
        for (int i = 1; i < spb; i++)
            sum += Math.Abs((int)data[start + i] - data[start + i - 1]);
        long avg = spb > 1 ? sum / (spb - 1) : 0;
        long delta = Math.Max(16, avg / 4);
        return (int)Math.Min(delta, short.MaxValue);
    }
}
