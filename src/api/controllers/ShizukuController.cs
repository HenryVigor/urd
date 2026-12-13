using System.Text.Json;
using System.Text.Json.Serialization;
using EmbedIO;
using EmbedIO.Routing;

using Bridge = Com.Hank.Urd.Shizuku.UrdShizukuBridge;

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
                status = "unsupported",
                message = "Shizuku access requires Android 7.0 or later.",
            };
        }

        return CreateStatusResult(Bridge.Status);
#else
        return new {
            supported = false,
            status = "unsupported",
            message = "Shizuku access is only available on Android.",
        };
#endif
    }

#if ANDROID
    static bool IsSupported() {
        return OperatingSystem.IsAndroidVersionAtLeast(24);
    }

    static object CreateStatusResult(int status) {
        string? message = status switch {
            Bridge.StatusError => Bridge.LastError,
            Bridge.StatusUnavailable => "" +
                "Start Shizuku to enable protected folder access."
            ,
            Bridge.StatusPermissionRequired => "" +
                "Grant Urd permission in Shizuku."
            ,
            _ => null,
        };

        string statusName = status switch {
            Bridge.StatusUnavailable => "unavailable",
            Bridge.StatusPermissionRequired => "permission_required",
            Bridge.StatusConnecting => "connecting",
            Bridge.StatusReady => "ready",
            Bridge.StatusError => "error",
            _ => "error",
        };

        return new { supported = true, status = statusName, message };
    }
#endif

    public sealed record ProbeRequest(
        [property: JsonPropertyName("path")] string? Path
    );
}
