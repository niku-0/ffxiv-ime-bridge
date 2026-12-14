namespace FfxivImeBridge;

internal readonly record struct UserText
{
    private readonly string? text;

    public UserText(string text) => this.text = text ?? throw new ArgumentNullException(nameof(text));

    public int Length => text?.Length ?? 0;

    public string Reveal() => text ?? "";

    public override string ToString() => $"UserText({Length} chars)";
}
