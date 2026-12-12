using System.ComponentModel.DataAnnotations;
using System.Reflection;
using AwesomeAssertions;
using IAConector.Domain.Models;
using Xunit;

namespace IAConector.Tests.Domain;

public class HerdrDelegationRecordTests {
    [Theory]
    [InlineData("spaces/AAAAbCdEfGh/messages/AbCdEfGhIjK.AbCdEfGhIjKlMnOpQrStUv")]
    [InlineData("wamid.HBgLNTY5MTIzNDU2NzgVAgARGBI5QTNDQTVCM0Q0Q0Q2RTRGQjIA")]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e")]
    public void The_reply_to_column_fits_the_message_ids_of_every_channel(string messageId) {
        var maxLength = typeof(HerdrDelegationRecord).GetProperty(nameof(HerdrDelegationRecord.ReplyToMessageId))!.GetCustomAttribute<MaxLengthAttribute>()!.Length;

        messageId.Length.Should().BeLessThanOrEqualTo(maxLength);
        maxLength.Should().BeGreaterThanOrEqualTo(typeof(HerdrDelegationRecord).GetProperty(nameof(HerdrDelegationRecord.ConversationId))!.GetCustomAttribute<MaxLengthAttribute>()!.Length);
    }
}
