using System.Text.Json;
using EmbedIO;
using EmbedIO.WebApi;

public abstract class Controller : WebApiController {
    static readonly JsonSerializerOptions JsonOptions = new() {
        ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler
            .IgnoreCycles
        ,
    };

    protected override void OnBeforeHandler() {
        base.OnBeforeHandler();

        if (!ApiServer.IsAuthorized(Request.Headers["X-Urd-Api-Key"])) {
            throw HttpException.Unauthorized("A valid API key is required.");
        }
    }

    protected async Task SendJson(object data) {
        Response.ContentType = "application/json";

        await HttpContext.SendStringAsync(
            JsonSerializer.Serialize(data, JsonOptions),
            "application/json",
            System.Text.Encoding.UTF8
        );
    }

    protected async Task SendOk() {
        Response.StatusCode = 200;
        await SendJson(new { status = "ok" });
    }

    protected async Task SendBadRequest(string? message = null) {
        Response.StatusCode = 400;
        await SendJson(new { error = message ?? "Bad Request" });
    }

    protected async Task SendNotFound() {
        Response.StatusCode = 404;
        await SendJson(new { error = "Not Found" });
    }

    protected async Task SendInternalServerError(Exception? e = null) {
        Response.StatusCode = 500;
        await SendJson(new { error = e?.Message ?? "Internal Server Error" });
    }
}
