namespace Urd;

public partial class MainPage : ContentPage {
    public MainPage() {
        InitializeComponent();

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
