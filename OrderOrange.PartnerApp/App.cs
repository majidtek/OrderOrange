using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using OrderOrange.PartnerApp.Components;

namespace OrderOrange.PartnerApp;

/// <summary>One window, one full-screen WebView running the portal.</summary>
public sealed class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var web = new BlazorWebView { HostPage = "wwwroot/index.html" };
        web.RootComponents.Add(new RootComponent { Selector = "#app", ComponentType = typeof(HybridRoot) });
        web.RootComponents.Add(new RootComponent { Selector = "head::after", ComponentType = typeof(HeadOutlet) });

        var page = new ContentPage { Content = web, Title = "OrderOrange Partner" };
        var window = new Window(page) { Title = "OrderOrange Partner" };
#if WINDOWS
        // Majed 2026-12-06 "full screen on load": on a PC the window opens filling the screen
        // (maximised: the title bar and the taskbar stay, so it can still be closed or left).
        window.HandlerChanged += (_, _) =>
        {
            if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window native
                && native.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
                presenter.Maximize();
        };
#endif
        return window;
    }
}
