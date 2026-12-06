using FluentAssertions;
using IAConector.Application.Services.Approvals;
using Maxxa.Shared.Abstractions.Chat;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Services;

public class ApprovalGateTests {

    private readonly Mock<IChatApprovalPrompt> _promptMock = new();
    private Guid _approvalId;

    public ApprovalGateTests() {
        _promptMock.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _promptMock.Setup(x => x.SendAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, Guid, string, string, CancellationToken>((_, id, _, _, _) => _approvalId = id)
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task TryResolve_FromAnotherUser_DoesNotResolveTheRequest() {
        var gate = new ApprovalGate([_promptMock.Object], NullLogger<ApprovalGate>.Instance);
        var pending = gate.RequestApprovalAsync("Telegram", "chat-1", "herdr_delegate_task", "resumen", "1001");

        gate.TryResolve(_approvalId, true, "9999").Should().BeFalse();
        pending.IsCompleted.Should().BeFalse();

        gate.TryResolve(_approvalId, true, "1001").Should().BeTrue();
        (await pending).Should().Be(ApprovalDecision.Approved);
    }
}
