namespace PurviewCopilot.Application.Safety;

/// <summary>
/// A deliberate, one-shot confirmation for a single live deployment or provisioning run. It is
/// intentionally not part of persisted settings: once consumed, the next run needs a new one.
/// </summary>
public sealed class ProductionConfirmation
{
    private int _confirmed;

    public ProductionConfirmation(bool confirmed = false) => _confirmed = confirmed ? 1 : 0;

    public bool IsConfirmed => Volatile.Read(ref _confirmed) == 1;

    public void Confirm() => Interlocked.Exchange(ref _confirmed, 1);

    public void Reset() => Interlocked.Exchange(ref _confirmed, 0);

    public bool Consume() => Interlocked.Exchange(ref _confirmed, 0) == 1;

    /// <summary>
    /// Spends the operator's confirmation and returns a fresh token for exactly one execution
    /// attempt. Callers pass the token to the gate, so an attempt refused before the gate still
    /// spends the confirmation and a retry needs a new one.
    /// </summary>
    public ProductionConfirmation? BeginAttempt() =>
        Consume() ? new ProductionConfirmation(true) : null;
}
