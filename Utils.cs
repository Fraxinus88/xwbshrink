namespace XwbTool;

internal static class Utils
{
    public static int Clamp(int value, int min, int max)
        => value < min ? min : (value > max ? max : value);

    public static long Clamp(long value, long min, long max)
        => value < min ? min : (value > max ? max : value);

    public static string HumanBytes(long bytes)
    {
        double b = bytes;
        string[] units = { "B", "KB", "MB", "GB" };
        int i = 0;
        while (b >= 1024 && i < units.Length - 1)
        {
            b /= 1024;
            i++;
        }
        return $"{b:0.0} {units[i]}";
    }

    /// <summary>
    /// Round up an integer alignment, matching how XACT wave banks pad
    /// each entry's PlayRegion offset to a multiple of dwAlignment.
    /// </summary>
    public static uint AlignUp(uint value, uint alignment)
    {
        if (alignment <= 1) return value;
        uint rem = value % alignment;
        return rem == 0 ? value : value + (alignment - rem);
    }
}
