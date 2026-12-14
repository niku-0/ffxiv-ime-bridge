using FfxivImeBridge.NativeWrite;

namespace FfxivImeBridge.Tests;

internal static class ChatBoxStateTestExtensions
{
    extension(ChatBoxState state)
    {
        public ChatBoxLimits Limits => ChatBoxLimits.Of(state.HandlerMaxChar, state.HandlerMaxByte, state.MaxChar, state.MaxByte, state.InputMaxLength);
    }
}
