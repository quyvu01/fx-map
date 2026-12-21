using Amazon.SQS.Model;
using FxMap.Aws.Sqs.Extensions;
using Shouldly;
using Xunit;

namespace FxMap.Tests.UnitTests.Sqs;

/// <summary>
/// From AWSSDK 4 on, a collection of a response or a model that has no element is null (it was empty in version 3):
/// an empty long polling and a message without attributes must not throw.
/// </summary>
public class SqsMessageExtensionsTests
{
    [Fact]
    public void A_response_without_messages_gives_an_empty_list()
    {
        var response = new ReceiveMessageResponse();
        response.Messages.ShouldBeNull("AWSSDK 4 leaves the collections of a response null");

        response.MessagesOrEmpty().ShouldBeEmpty();
    }

    [Fact]
    public void The_messages_of_a_response_are_returned()
    {
        var message = new Message { ReceiptHandle = "r1" };
        var response = new ReceiveMessageResponse { Messages = [message] };

        response.MessagesOrEmpty().ShouldBe([message]);
    }

    [Fact]
    public void A_message_without_attributes_has_no_attribute_and_no_header()
    {
        var message = new Message { Body = "{}" };
        message.MessageAttributes.ShouldBeNull("AWSSDK 4 leaves the collections of a model null");

        message.GetStringAttribute("CorrelationId").ShouldBeNull();
        message.AttributesAsHeaders().ShouldBeEmpty();
    }

    [Fact]
    public void The_string_attributes_of_a_message_are_read()
    {
        var message = new Message
        {
            MessageAttributes = new Dictionary<string, MessageAttributeValue>
            {
                ["CorrelationId"] = new() { DataType = "String", StringValue = "c-1" },
                ["Tenant"] = new() { DataType = "String", StringValue = "acme" }
            }
        };

        message.GetStringAttribute("CorrelationId").ShouldBe("c-1");
        message.GetStringAttribute("Missing").ShouldBeNull();
        message.AttributesAsHeaders().ShouldBe(new Dictionary<string, string>
        {
            ["CorrelationId"] = "c-1", ["Tenant"] = "acme"
        });
    }
}
