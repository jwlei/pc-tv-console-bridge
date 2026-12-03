namespace PcTvConsoleBridge.Core.Input;

/// <summary>One Xbox-style (XInput) slot: is a controller there, and is its Xbox button held.</summary>
public readonly record struct XInputSlot(bool Connected, bool GuideDown);

/// <summary>Which controller pressed the console button.</summary>
/// <param name="Down">The button that counts is held.</param>
/// <param name="XInputSlot">The Xbox-style slot (0–3) it came from, for a short rumble; null for other controllers.</param>
public readonly record struct GuideReading(bool Down, int? XInputSlot);

/// <summary>
/// Decides whose Xbox / PS / Home button counts. By default only player 1's: the Xbox-style controller in the lowest
/// connected slot (Windows gives the first controller slot 1, its ring lights up in the top-left quarter), or, with no
/// Xbox-style controller connected, the PlayStation / Switch controller connected first. So a second player can't
/// switch the TV or open the console home by accident. With <c>anyController</c> every controller counts.
/// </summary>
/// <remarks>
/// Tools such as DS4Windows show a PlayStation controller to Windows as an Xbox controller as well. Then it is player 1
/// through its Xbox-style slot, and its own PS button (read directly) doesn't count twice: an Xbox-style controller is
/// connected, so other controllers aren't player 1.
/// </remarks>
public static class GuideSources
{
    /// <param name="slots">The four XInput slots, in order.</param>
    /// <param name="otherPadsDown">The PS / Home button of each other controller, in the order they were connected.</param>
    public static GuideReading Read(IReadOnlyList<XInputSlot> slots, IReadOnlyList<bool> otherPadsDown, bool anyController)
    {
        ArgumentNullException.ThrowIfNull(slots);
        ArgumentNullException.ThrowIfNull(otherPadsDown);
        if (anyController)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].Connected && slots[i].GuideDown)
                {
                    return new GuideReading(true, i);
                }
            }
            return new GuideReading(otherPadsDown.Any(d => d), null);
        }
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].Connected)
            {
                return new GuideReading(slots[i].GuideDown, i);   // player 1 is the first connected slot
            }
        }
        return new GuideReading(otherPadsDown.Count > 0 && otherPadsDown[0], null);
    }
}
