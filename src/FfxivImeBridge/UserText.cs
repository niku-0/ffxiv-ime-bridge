namespace FfxivImeBridge;

/// <summary>
/// Text the user typed, held so that it cannot reach a log line by accident:
/// <see cref="ToString"/> prints only its length, which is what a structured
/// log argument or a string interpolation calls. The characters come out only
/// through <see cref="Reveal"/>, so every line that prints them can be found by
/// searching for it. <c>dalamud.log</c> is a file users upload to support
/// channels.
/// </summary>
internal readonly record struct UserText
{
    private readonly string? text;

    public UserText(string text) => this.text = text ?? throw new ArgumentNullException(nameof(text));

    public int Length => text?.Length ?? 0;

    public string Reveal() => text ?? "";

    public override string ToString() => $"UserText({Length} chars)";
}
