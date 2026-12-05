namespace PcTvConsoleBridge.App.Ui;

/// <summary>
/// A window that only shows something (a notification, the TV loading screen). The app creates it once and reuses
/// it, so it must outlive any close request (B / ○, Alt+F4, another program's WM_CLOSE): it hides instead, and only
/// <see cref="CloseForGood"/> (app exit) really closes it. Controller navigation never acts on it.
/// </summary>
internal interface IDisplayOnlyWindow
{
    void CloseForGood();
}
