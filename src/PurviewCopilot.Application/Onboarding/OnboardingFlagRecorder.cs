using PurviewCopilot.Application.Abstractions;

namespace PurviewCopilot.Application.Onboarding;

/// <summary>Outcome of an attempt to persist the first-run flag, in words the UI can show.</summary>
public sealed record OnboardingFlagResult(bool Persisted, bool AlreadyRecorded, string Message);

/// <summary>
/// Persists the "onboarding is done" flag and reports failures instead of swallowing them. A failed
/// save leaves the flag unset, so the next attempt retries; the caller only treats the flag as
/// recorded when <see cref="OnboardingFlagResult.Persisted"/> is true.
/// </summary>
public sealed class OnboardingFlagRecorder(ISettingsStore store)
{
    public async Task<OnboardingFlagResult> RecordAsync()
    {
        try
        {
            var settings = await store.LoadAsync().ConfigureAwait(false);
            if (settings.OnboardingCompleted)
            {
                return new OnboardingFlagResult(
                    true,
                    true,
                    "Onboarding was already recorded; later launches open the dashboard.");
            }

            settings.OnboardingCompleted = true;
            await store.SaveAsync(settings).ConfigureAwait(false);

            return new OnboardingFlagResult(
                true,
                false,
                "First-run flag saved; later launches open the dashboard.");
        }
        catch (Exception ex)
        {
            return new OnboardingFlagResult(
                false,
                false,
                $"Onboarding is complete, but the first-run flag could not be saved ({ex.Message}). " +
                "You may see onboarding again next launch; the save will be retried.");
        }
    }
}
