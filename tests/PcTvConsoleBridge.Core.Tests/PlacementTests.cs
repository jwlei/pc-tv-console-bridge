using PcTvConsoleBridge.Core.Geometry;
using PcTvConsoleBridge.Core.Placement;
using PcTvConsoleBridge.Core.Windows;
using static PcTvConsoleBridge.Core.Tests.TestScreens;

namespace PcTvConsoleBridge.Core.Tests;

public class PlacementTests
{
    private readonly ScreenLayout _layout = Layout();

    [Fact]
    public void Capture_and_resolve_round_trip_relative_to_the_screen()
    {
        SavedPlacement p = SavedPlacement.Capture(ScreenRect.FromSize(3000, 200, 1280, 720), maximized: false, _layout)!;
        Assert.Equal(new SavedPlacement(TvId, 440, 200, 1280, 720, false), p);
        Assert.Equal(ScreenRect.FromSize(3000, 200, 1280, 720), p.Resolve(Side.Tv, _layout));
    }

    [Fact]
    public void Resolve_follows_the_screen_when_windows_rearranges_it()
    {
        SavedPlacement p = new(TvId, 440, 200, 1280, 720, false);
        var movedTv = TvScreen with { Bounds = new(-3840, 0, 0, 2160), WorkArea = new(-3840, 0, 0, 2160) };
        var layout = new ScreenLayout([DeskScreen, movedTv], TvId, DeskId);
        Assert.Equal(ScreenRect.FromSize(-3400, 200, 1280, 720), p.Resolve(Side.Tv, layout));
    }

    [Fact]
    public void Resolve_shrinks_and_keeps_the_window_inside_the_screen()
    {
        SavedPlacement p = new(SideId, 1500, 900, 3000, 1000, false);   // too wide, too far right
        ScreenRect r = p.Resolve(Side.Desk, _layout)!.Value;
        Assert.Equal(ScreenRect.FromSize(-1920, 200, 1920, 1000), r);
    }

    [Fact]
    public void Resolve_refuses_the_wrong_side_or_a_missing_screen()
    {
        SavedPlacement onTv = new(TvId, 0, 0, 100, 100, false);
        Assert.Null(onTv.Resolve(Side.Desk, _layout));
        Assert.Null(onTv.Resolve(Side.Tv, Layout(tvConnected: false)));
        Assert.Null(new SavedPlacement("GONE001", 0, 0, 100, 100, false).Resolve(Side.Desk, _layout));
    }

    [Fact]
    public void Capture_off_screen_returns_null()
    {
        Assert.Null(SavedPlacement.Capture(ScreenRect.FromSize(-30000, 0, 100, 100), false, _layout));
        Assert.Null(SavedPlacement.Capture(ScreenRect.FromSize(0, 0, 0, 100), false, _layout));
    }

    [Fact]
    public void Store_prefers_the_window_then_its_program()
    {
        var store = new PlacementStore();
        SavedPlacement a = new(TvId, 1, 1, 100, 100, false), b = new(TvId, 2, 2, 100, 100, false);
        store.Remember(1, "Foo.exe", Side.Tv, a);
        store.Remember(2, "foo.exe", Side.Tv, b);

        Assert.Equal(a, store.Find(1, "foo.exe", Side.Tv));      // its own spot
        Assert.Equal(b, store.Find(3, "FOO.EXE", Side.Tv));      // a new window: program's latest spot
        Assert.Null(store.Find(1, "foo.exe", Side.Desk));

        store.ForgetWindow(1);
        Assert.Equal(b, store.Find(1, "foo.exe", Side.Tv));
    }

    [Fact]
    public void Store_export_import_round_trip_and_skips_bad_entries()
    {
        var store = new PlacementStore();
        store.Remember(1, "foo.exe", Side.Tv, new(TvId, 1, 2, 300, 400, true));
        store.Remember(1, "foo.exe", Side.Desk, new(DeskId, 5, 6, 700, 800, false));
        IReadOnlyDictionary<string, SavedPlacement> saved = store.ExportPrograms();
        Assert.Equal(["foo.exe|desk", "foo.exe|tv"], saved.Keys.Order(StringComparer.Ordinal));

        var copy = new PlacementStore();
        var withJunk = new Dictionary<string, SavedPlacement>(saved)
        {
            ["nobar"] = new(TvId, 0, 0, 1, 1, false),
            ["x.exe|side"] = new(TvId, 0, 0, 1, 1, false),
            ["y.exe|tv"] = new("", 0, 0, 1, 1, false),
            ["z.exe|tv"] = new(TvId, 0, 0, 0, 1, false),
        };
        copy.ImportPrograms(withJunk);
        Assert.Equal(saved, copy.ExportPrograms());
    }

    [Fact]
    public void Store_raises_changed_only_when_a_program_spot_changes()
    {
        var store = new PlacementStore();
        int raised = 0;
        store.ProgramPlacementsChanged += (_, _) => raised++;
        SavedPlacement p = new(TvId, 1, 1, 100, 100, false);
        store.Remember(1, "foo.exe", Side.Tv, p);
        store.Remember(2, "foo.exe", Side.Tv, p);
        Assert.Equal(1, raised);
    }
}

public class MovePlannerTests
{
    private readonly ScreenLayout _layout = Layout();
    private readonly PlacementStore _store = new();

    [Fact]
    public void Already_on_that_side_does_nothing()
    {
        Assert.IsType<MovePlan.AlreadyThere>(MovePlanner.Plan(GameOnTv(), Side.Tv, _layout, _store).Plan);
    }

    [Fact]
    public void First_move_centres_on_the_tv_and_remembers_the_desk_spot()
    {
        MoveResult r = MovePlanner.Plan(GameOnDesk(), Side.Tv, _layout, _store);
        // 1280×720 centred in the TV's 3840×2160 work area
        Assert.Equal(new MovePlan.Center(ScreenRect.FromSize(2560 + 1280, 720, 1280, 720)), r.Plan);
        Assert.Equal(new SavedPlacement(DeskId, 200, 100, 1280, 720, false), r.SavedForFrom);
        Assert.Equal(r.SavedForFrom, _store.Find(1, "foo.exe", Side.Desk));
    }

    [Fact]
    public void Moving_back_uses_the_remembered_spot()
    {
        MovePlanner.Plan(GameOnDesk(), Side.Tv, _layout, _store);
        WindowInfo nowOnTv = GameOnTv(handle: 1);
        MoveResult back = MovePlanner.Plan(nowOnTv, Side.Desk, _layout, _store);
        Assert.Equal(new MovePlan.Restore(ScreenRect.FromSize(200, 100, 1280, 720), false, false), back.Plan);
    }

    [Fact]
    public void Maximised_window_is_maximised_again_on_the_target()
    {
        WindowInfo w = GameOnDesk() with { IsMaximized = true, Bounds = DeskScreen.WorkArea };
        MovePlan plan = MovePlanner.Plan(w, Side.Tv, _layout, _store).Plan;
        Assert.IsType<MovePlan.Maximize>(plan);
        Assert.True(TvScreen.WorkArea.Covers(((MovePlan.Maximize)plan).Rect));
    }

    [Fact]
    public void Borderless_fullscreen_window_fills_the_tv()
    {
        WindowInfo w = GameOnDesk() with { Bounds = DeskScreen.Bounds, RestoreBounds = DeskScreen.Bounds };
        Assert.Equal(new MovePlan.Fill(TvScreen.Bounds), MovePlanner.Plan(w, Side.Tv, _layout, _store).Plan);
    }

    [Fact]
    public void Big_window_is_shrunk_to_the_target_work_area()
    {
        WindowInfo w = GameOnTv() with { Bounds = ScreenRect.FromSize(2600, 10, 3000, 1800), RestoreBounds = ScreenRect.FromSize(2600, 10, 3000, 1800) };
        Assert.Equal(new MovePlan.Center(DeskScreen.WorkArea), MovePlanner.Plan(w, Side.Desk, _layout, _store).Plan);
    }

    [Fact]
    public void Minimised_window_on_the_tv_gets_a_desk_restore_spot_and_stays_minimised()
    {
        WindowInfo w = GameOnTv() with { IsMinimized = true };
        Assert.Equal(new MovePlan.SetMinimizedRestore(DeskScreen.WorkArea.CenterSized(1280, 720)),
            MovePlanner.Plan(w, Side.Desk, _layout, _store).Plan);
    }

    [Fact]
    public void Minimised_window_with_a_remembered_desk_spot_restores_there_minimised()
    {
        _store.Remember(2, "foo.exe", Side.Desk, new(SideId, 10, 10, 800, 600, false));
        WindowInfo w = GameOnTv() with { IsMinimized = true };
        Assert.Equal(new MovePlan.Restore(ScreenRect.FromSize(-1910, 10, 800, 600), false, KeepMinimized: true),
            MovePlanner.Plan(w, Side.Desk, _layout, _store).Plan);
    }

    [Fact]
    public void Minimised_window_is_not_sent_to_the_tv()
    {
        WindowInfo w = GameOnDesk() with { IsMinimized = true };
        Assert.IsType<MovePlan.CannotMove>(MovePlanner.Plan(w, Side.Tv, _layout, _store).Plan);
    }

    [Fact]
    public void No_tv_cannot_move_to_tv()
    {
        Assert.IsType<MovePlan.CannotMove>(MovePlanner.Plan(GameOnDesk(), Side.Tv, Layout(tvConnected: false), _store).Plan);
    }

    [Fact]
    public void Desk_main_falls_back_to_windows_main_display()
    {
        ScreenLayout layout = Layout(deskMain: "UNPLUGGED");
        Assert.Equal(DeskId, layout.DeskMain!.HardwareId);
    }
}
