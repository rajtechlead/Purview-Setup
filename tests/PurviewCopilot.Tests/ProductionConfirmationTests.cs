using PurviewCopilot.Application.Safety;
using Xunit;

namespace PurviewCopilot.Tests;

public class ProductionConfirmationTests
{
    [Fact]
    public void BeginAttempt_SpendsTheOperatorConfirmation_AndReturnsAFreshToken()
    {
        var operatorConfirmation = new ProductionConfirmation(true);

        var attempt = operatorConfirmation.BeginAttempt();

        Assert.False(operatorConfirmation.IsConfirmed);
        Assert.Null(operatorConfirmation.BeginAttempt());
        Assert.NotNull(attempt);
        Assert.True(attempt!.IsConfirmed);
        Assert.True(attempt.Consume());
        Assert.False(attempt.Consume());
    }

    [Fact]
    public void BeginAttempt_WithoutAConfirmation_ReturnsNull()
    {
        Assert.Null(new ProductionConfirmation().BeginAttempt());
        Assert.Null(new ProductionConfirmation(false).BeginAttempt());
    }
}
