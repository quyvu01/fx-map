using Amazon.SQS.Model;

namespace FxMap.Aws.Sqs.Extensions;

/// <summary>
/// Null-safe reads of what AWSSDK.SQS returns. From AWSSDK 4 on, a collection of a response or a model that has no
/// element is null (it was an empty collection in version 3), so <c>response.Messages</c> is null when the long polling
/// receives nothing, and <c>message.MessageAttributes</c> is null when a message has no attribute.
/// </summary>
internal static class SqsMessageExtensions
{
    /// <summary>The messages of the response, or an empty list when there is none.</summary>
    public static List<Message> MessagesOrEmpty(this ReceiveMessageResponse response) => response?.Messages ?? [];

    /// <summary>The string value of the attribute, or null when the message does not have it.</summary>
    public static string GetStringAttribute(this Message message, string name) =>
        message.MessageAttributes?.GetValueOrDefault(name)?.StringValue;

    /// <summary>The string attributes of the message as headers (empty when the message has none).</summary>
    public static Dictionary<string, string> AttributesAsHeaders(this Message message) =>
        message.MessageAttributes?.ToDictionary(a => a.Key, a => a.Value.StringValue) ?? [];
}
