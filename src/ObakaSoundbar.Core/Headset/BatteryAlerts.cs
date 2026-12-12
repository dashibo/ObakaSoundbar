namespace ObakaSoundbar.Core.Headset;

public sealed record BatteryAlert(string Title, string Message, bool IsWarning);

/// <summary>
/// Decides when to notify: once at 15 % and once at 5 % per discharge, and once when fully charged.
/// Warnings re-arm after charging or when the level is back above 20 %.
/// </summary>
public sealed class BatteryAlerts
{
    static readonly int[] Thresholds = [5, 15];   // most severe first
    const int ReArmAbove = 20;

    int lowestWarned = int.MaxValue;
    bool fullNotified;

    public BatteryAlert? Check(HeadsetState? s)
    {
        if (s is not { Connected: true, Battery: int level }) return null;

        if (s.Charging)
        {
            lowestWarned = int.MaxValue;
            if (level >= 100 && !fullNotified)
            {
                fullNotified = true;
                return new BatteryAlert("Headset voll geladen", $"{s.Name} ist bei 100 %.", false);
            }
            return null;
        }

        if (level < 100) fullNotified = false;
        if (level > ReArmAbove) lowestWarned = int.MaxValue;
        foreach (int t in Thresholds)
        {
            if (level <= t && t < lowestWarned)
            {
                lowestWarned = t;
                return new BatteryAlert("Headset-Akku schwach", $"{s.Name} hat noch {level} %. Bald aufladen.", true);
            }
        }
        return null;
    }
}
