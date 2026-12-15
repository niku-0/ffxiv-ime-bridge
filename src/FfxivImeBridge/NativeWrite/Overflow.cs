namespace FfxivImeBridge.NativeWrite;

internal static class Overflow
{
    private const int BytesPerKana = 3;

    public static string Describe(SplicePlan.Overflow plan, ChatBoxLimits limits)
    {
        var parts = new List<string>(2);
        if (plan.CharsOver > 0)
            parts.Add($"{Count(plan.CharsOver, "character")} over the limit of {limits.MaxChars} characters");
        if (plan.BytesOver > 0)
        {
            var about = (plan.BytesOver + BytesPerKana - 1) / BytesPerKana;
            parts.Add(
                $"{Count(plan.BytesOver, "byte")} (about {Count(about, "character")}) over the limit of {limits.MaxBytes} bytes{(limits.PerLine ? " a line" : "")}"
            );
        }
        if (plan.LinesOver > 0)
            parts.Add($"{Count(plan.LinesOver, "line")} over the limit of {limits.MaxLines} lines");
        return string.Join(", ", parts);
    }

    internal static string Count(int n, string unit) => n == 1 ? $"1 {unit}" : $"{n} {unit}s";
}
