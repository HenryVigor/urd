using System.Text.Json;
using System.Text.Json.Serialization;
using EmbedIO;
using EmbedIO.Routing;

#if ANDROID
using Bridge = Com.Hank.Urd.Shizuku.UrdShizukuBridge;
#endif

public class ShizukuController : Controller {
    [Route(HttpVerbs.Get, "/shizuku/status")]
    public async Task Status() {
        await SendJson(GetStatusResult());
    }

    [Route(HttpVerbs.Post, "/shizuku/permission")]
    public async Task RequestPermission() {
#if ANDROID
        if (!IsSupported()) {
            await SendJson(GetStatusResult());
            return;
        }

        await SendJson(CreateStatusResult(Bridge.RequestPermission()));
#else
        await SendJson(GetStatusResult());
#endif
    }

    [Route(HttpVerbs.Post, "/shizuku/open")]
    public async Task Open() {
#if ANDROID
        if (!IsSupported()) {
            await SendBadRequest(
                "Shizuku access requires Android 7.0 or later."
            );
            return;
        }

        Android.App.Activity? activity = Platform.CurrentActivity;

        if (activity == null) {
            await SendInternalServerError(new InvalidOperationException(
                "The Android activity is not available."
            ));
            return;
        }

        Android.Content.PM.PackageManager? packageManager =
            activity.PackageManager
        ;

        if (packageManager == null) {
            await SendInternalServerError(new InvalidOperationException(
                "The Android package manager is not available."
            ));
            return;
        }

        Android.Content.Intent? launchIntent = packageManager
            .GetLaunchIntentForPackage("moe.shizuku.privileged.api")
        ;

        if (launchIntent == null) {
            await SendBadRequest("Shizuku installation not found.");
            return;
        }

        try {
            await MainThread.InvokeOnMainThreadAsync(
                () => activity.StartActivity(launchIntent)
            );

            await SendOk();
        } catch (Exception exception) {
            await SendInternalServerError(exception);
        }
#else
        await SendBadRequest("Shizuku access is only available on Android.");
#endif
    }

    [Route(HttpVerbs.Post, "/shizuku/probe")]
    public async Task Probe() {
        ProbeRequest? request;
        try {
            request = await JsonSerializer.DeserializeAsync<ProbeRequest>(
                Request.InputStream
            );
        } catch (JsonException exception) {
            await SendBadRequest(exception.Message);
            return;
        }

        if (request == null || string.IsNullOrWhiteSpace(request.Path)) {
            await SendBadRequest("A folder path is required.");
            return;
        }

#if ANDROID
        if (!IsSupported()) {
            await SendBadRequest(
                "Shizuku access requires Android 7.0 or later."
            );
            return;
        }

        try {
            string? result = Bridge.Probe(request.Path);

            if (string.IsNullOrWhiteSpace(result)) {
                throw new InvalidOperationException(
                    "Shizuku returned an empty probe result."
                );
            }

            using JsonDocument document = JsonDocument.Parse(result);
            await SendJson(document.RootElement);
        } catch (Java.Lang.IllegalArgumentException exception) {
            await SendBadRequest(exception.Message);
        } catch (Exception exception) {
            await SendInternalServerError(exception);
        }
#else
        await SendBadRequest("Shizuku access is only available on Android.");
#endif
    }

    static object GetStatusResult() {
#if ANDROID
        if (!IsSupported()) {
            return new {
                supported = false,
                installed = false,
                status = "unsupported",
                message = "Shizuku access requires Android 7.0 or later.",
            };
        }

        return CreateStatusResult(Bridge.Status);
#else
        return new {
            supported = false,
            installed = false,
            status = "unsupported",
            message = "Shizuku access is only available on Android.",
        };
#endif
    }

#if ANDROID
    static bool IsSupported() {
        return OperatingSystem.IsAndroidVersionAtLeast(24);
    }

    internal static bool IsInstalled() {
        Android.Content.PM.PackageManager? packageManager = Android
            .App
            .Application
            .Context
            .PackageManager
        ;

        if (packageManager == null) {
            string exceptionMessage = "" +
                "There was an issue detecting Shizuku installation status"
            ;

            throw new InvalidOperationException(exceptionMessage);
        }

        try {
            _ = packageManager.GetPackageInfo(
                "moe.shizuku.privileged.api",
                0
            );

            return true;
        } catch (Android.Content.PM.PackageManager.NameNotFoundException) {
            return false;
        }
    }

    static object CreateStatusResult(int status) {
        bool installed = IsInstalled();

        string statusName = status switch {
            Bridge.StatusUnavailable => "unavailable",
            Bridge.StatusPermissionRequired => "permission_required",
            Bridge.StatusConnecting => "connecting",
            Bridge.StatusReady => "ready",
            Bridge.StatusError => "error",
            _ => "error",
        };

        string? message = status switch {
            Bridge.StatusError => Bridge.LastError,
            Bridge.StatusUnavailable => "" +
                $"{(installed ? "Start" : "Install")} Shizuku to enable " +
                "protected folder access."
            ,
            Bridge.StatusPermissionRequired => "" +
                "Grant Urd permission in Shizuku."
            ,
            _ => null,
        };

        return new {
            supported = true,
            installed,
            status = statusName,
            message,
        };
    }
#endif

    public sealed record ProbeRequest(
        [property: JsonPropertyName("path")] string? Path
    );
}
