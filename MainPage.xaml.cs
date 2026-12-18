namespace Urd;

public partial class MainPage : ContentPage {
    public MainPage() {
        InitializeComponent();

#if ANDROID
        // Fix status bar overlap on Android
        Android.Content.Context context = Android.App.Application.Context;
        Android.Content.Res.Resources resources = context.Resources!;

        int statusBarHeightResource = resources.GetIdentifier(
            "status_bar_height",
            "dimen",
            "android"
        );

        int resourceHeight = resources.GetDimensionPixelSize(
            statusBarHeightResource
        );

        float statusBarHeight = resourceHeight /
            resources.DisplayMetrics!.Density
        ;

        RootGrid.Padding = new Thickness(0, statusBarHeight, 0, 0);
#endif

#if DEBUG
        string apiKey = Uri.EscapeDataString(ApiServer.GetApiKey());
        RootGrid.Children.Add(new WebView {
            Source = $"http://localhost:5173/?urdApiKey={apiKey}"
        });
#else
        HybridWebView hybridWebView = new() {
            HybridRoot = "wwwroot",
            DefaultFile = "index.html"
        };
        hybridWebView.SetInvokeJavaScriptTarget(new ApiAuthBridge());
        RootGrid.Children.Add(hybridWebView);
#endif
    }
}

public sealed class ApiAuthBridge {
    public string GetApiKey() => ApiServer.GetApiKey();
}
