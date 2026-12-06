using Microsoft.Maui;
using Microsoft.Maui.Hosting;
using Microsoft.UI.Xaml;
using OrderOrange.AppLink;
using OrderOrange.ClientCore.Services;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace OrderOrange.PartnerApp.WinUI;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : MauiWinUIApplication
{
	/// <summary>
	/// Initializes the singleton application object.  This is the first line of authored code
	/// executed, and as such is the logical equivalent of main() or WinMain().
	/// </summary>
	public App()
	{
		// Windows starts a second copy of the exe to bring the browser's sign-in back
		// (orderorange-partner://auth?code=…). That copy hands the address to the open app and
		// ends here, before it has a window.
		if (WindowsBrowserAuth.Deliver(new System.Uri(OrderOrange.ClientCore.Components.AppHandoff.CallbackUrl).Scheme)) System.Environment.Exit(0);
		this.InitializeComponent();
	}

	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}

