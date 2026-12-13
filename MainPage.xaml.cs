namespace Urd;

public partial class MainPage : ContentPage {
    public MainPage() {
        InitializeComponent();

#if DEBUG
        string apiKey = Uri.EscapeDataString(ApiServer.GetApiKey());

        WebView webView = new() {
            Source = $"http://localhost:5173/?urdApiKey={apiKey}"
        };

        webView.Navigating += async (_, e) => {
            if (
                !Uri.TryCreate(e.Url, UriKind.Absolute, out Uri? uri) ||
                (
                    uri.Scheme != Uri.UriSchemeHttp &&
                    uri.Scheme != Uri.UriSchemeHttps
                ) ||
                (
                    uri.Host.Equals(
                        "localhost",
                        StringComparison.OrdinalIgnoreCase
                    ) &&
                    uri.Port == 5173
                )
            ) return;

            e.Cancel = true;

            try {
                await OpenExternalUrlAsync(uri.AbsoluteUri);
            } catch (Exception exception) {
                await DisplayAlertAsync(
                    "Unable to open link",
                    exception.Message,
                    "OK"
                );
            }
        };

        RootGrid.Children.Add(webView);
#else
        HybridWebView hybridWebView = new() {
            HybridRoot = "wwwroot",
            DefaultFile = "index.html"
        };
        hybridWebView.SetInvokeJavaScriptTarget(new ApiAuthBridge());
        RootGrid.Children.Add(hybridWebView);
#endif
    }

    internal static async Task OpenExternalUrlAsync(string url) {
        if (
            !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            (
                uri.Scheme != Uri.UriSchemeHttp &&
                uri.Scheme != Uri.UriSchemeHttps
            )
        ) {
            throw new ArgumentException(
                "Only absolute HTTP and HTTPS links can be opened.",
                nameof(url)
            );
        }

        if (!await Launcher.Default.OpenAsync(uri)) {
            throw new InvalidOperationException(
                "No browser is available to open this link."
            );
        }
    }
}

public sealed class ApiAuthBridge {
    public string GetApiKey() => ApiServer.GetApiKey();

    public Task OpenExternalUrl(string url) {
        return MainPage.OpenExternalUrlAsync(url);
    }
}
