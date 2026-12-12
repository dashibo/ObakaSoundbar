namespace ObakaSoundbar.Core.Audio;

/// <summary>
/// Decides from peak samples whether an app is really audible. Many apps keep an "Active"
/// session open while silent, so the peak level is what counts:
/// audible after <see cref="Attack"/> above <see cref="Threshold"/>, silent after <see cref="Release"/>
/// below it, and still "active" (shown in the mixer) for <see cref="Hold"/> after the last sound.
/// </summary>
internal sealed class AudibilityTracker
{
    public const float Threshold = 0.001f;
    public static readonly TimeSpan Attack = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan Release = TimeSpan.FromMilliseconds(600);
    public static readonly TimeSpan Hold = TimeSpan.FromSeconds(10);

    DateTime? aboveSince, belowSince;

    public bool IsAudible { get; private set; }
    public DateTime? LastAudible { get; private set; }

    public void Update(float peak, DateTime now)
    {
        if (peak > Threshold)
        {
            belowSince = null;
            aboveSince ??= now;
            if (!IsAudible && now - aboveSince.Value >= Attack) IsAudible = true;
            if (IsAudible) LastAudible = now;
        }
        else
        {
            aboveSince = null;
            belowSince ??= now;
            if (IsAudible && now - belowSince.Value >= Release) IsAudible = false;
        }
    }

    public bool IsActive(DateTime now) => IsAudible || (LastAudible is { } t && now - t < Hold);
}
