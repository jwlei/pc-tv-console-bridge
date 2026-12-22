namespace PcTvConsoleBridge.Core.Input;

/// <summary>
/// Pages are built again after each choice, which throws away the focused control. This finds its successor, so
/// keyboard, controller and screen reader users stay where they were. Controls are known by an ID without their state
/// ("Notifications", not "Notifications: on").
/// </summary>
public static class FocusMemory
{
    /// <summary>
    /// Which of the <paramref name="after"/> controls takes the focus <paramref name="focused"/> (an index in
    /// <paramref name="before"/>) had: the same one (the n-th of those with the same ID), else whatever is in its
    /// place now (its row was removed). -1 when nothing can have it.
    /// </summary>
    public static int Successor(IReadOnlyList<string> before, int focused, IReadOnlyList<string> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (focused < 0 || focused >= before.Count || after.Count == 0)
        {
            return -1;
        }
        string id = before[focused];
        int earlier = before.Take(focused).Count(b => b == id);
        int[] same = [.. Enumerable.Range(0, after.Count).Where(i => after[i] == id)];
        return earlier < same.Length ? same[earlier] : Math.Min(focused, after.Count - 1);
    }
}
