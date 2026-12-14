using FfxivImeBridge.NativeWrite;

namespace FfxivImeBridge.Tests;

/// <summary>The limits a Chat Box state reports, as the tests read them. The splice reads them through the ChatBoxText it is handed.</summary>
internal static class ChatBoxStateTestExtensions
{
    extension(ChatBoxState state)
    {
        /// <summary>The limits the splice checks: a non-zero handler value wins over the ULD data, as <c>ChatBoxLimits.Of</c> states.</summary>
        public ChatBoxLimits Limits => ChatBoxLimits.Of(state.HandlerMaxChar, state.HandlerMaxByte, state.MaxChar, state.MaxByte, state.InputMaxLength);
    }
}
