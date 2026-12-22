using PcTvConsoleBridge.Core.Input;

namespace PcTvConsoleBridge.Core.Tests;

public class FocusMemoryTests
{
    [Fact]
    public void The_same_control_keeps_the_focus_when_others_appear_above_it() =>
        Assert.Equal(2, FocusMemory.Successor(["Notifications", "Updates"], 1, ["Notifications", "Notification size", "Updates"]));

    [Fact]
    public void Of_several_with_the_same_name_the_same_one_is_taken() =>
        Assert.Equal(3, FocusMemory.Successor(["Browse…", "Test", "Browse…"], 2, ["Browse…", "New", "Test", "Browse…"]));

    [Fact]
    public void After_removing_a_row_the_next_one_gets_it()
    {
        Assert.Equal(1, FocusMemory.Successor(["Remove a.exe", "Remove b.exe", "Remove c.exe"], 1, ["Remove a.exe", "Remove c.exe"]));
        Assert.Equal(0, FocusMemory.Successor(["Remove a.exe", "Remove b.exe"], 1, ["Remove a.exe"]));   // it was the last one
    }

    [Fact]
    public void Nothing_focused_or_nothing_left_gives_nothing()
    {
        Assert.Equal(-1, FocusMemory.Successor(["a"], -1, ["a"]));
        Assert.Equal(-1, FocusMemory.Successor(["a"], 0, []));
    }
}
