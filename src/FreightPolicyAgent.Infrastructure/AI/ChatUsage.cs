using FreightPolicyAgent.Core.Usage;
using Microsoft.SemanticKernel;
using ChatTokenUsage = OpenAI.Chat.ChatTokenUsage;

namespace FreightPolicyAgent.Infrastructure.AI;

/// <summary>
/// Adds up the usage of every model request of a turn. With automatic function calling, Semantic Kernel appends each
/// intermediate assistant message (the ones that ask for tools) to the chat history, with its own usage in the metadata.
/// The final reply is returned, not appended.
/// </summary>
internal static class ChatUsage
{
    public static TokenUsage Sum(IEnumerable<ChatMessageContent> messages) =>
        messages.Distinct(ReferenceEqualityComparer.Instance).Cast<ChatMessageContent>().Aggregate(TokenUsage.None, (total, message) => total + Read(message));

    private static TokenUsage Read(ChatMessageContent message) =>
        message.Metadata is not null && message.Metadata.TryGetValue("Usage", out var value) && value is ChatTokenUsage usage
            ? new TokenUsage(
                ModelRequests: 1,
                InputTokens: usage.InputTokenCount,
                CachedInputTokens: usage.InputTokenDetails?.CachedTokenCount ?? 0,
                OutputTokens: usage.OutputTokenCount,
                ReasoningTokens: usage.OutputTokenDetails?.ReasoningTokenCount ?? 0)
            : TokenUsage.None;
}
