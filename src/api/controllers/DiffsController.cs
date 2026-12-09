using System.Text.Json;
using EmbedIO;
using EmbedIO.Routing;
using SQLiteNetExtensions.Extensions;

public class DiffsController : Controller {
    [Route(HttpVerbs.Post, "/diffs/revert")]
    public async Task Store() {
        RevertDiffRequest? data = await JsonSerializer
            .DeserializeAsync<RevertDiffRequest>(Request.InputStream)
        ;

        if (data == null) {
            await SendBadRequest();
            return;
        }

        FileDiff? diff = Database.Connection.Find<FileDiff>(data.diffId);

        if (diff == null) {
            await SendBadRequest();
            return;
        }

        Database.Connection.GetChild(diff, d => d.File);

        if (diff.File == null) {
            await SendNotFound();
            return;
        }

        if (diff.File.Archived) {
            await SendBadRequest();
            return;
        }

        try {
            await Diff.Revert(diff);
        } catch {
            await SendInternalServerError();
            return;
        }

        await SendOk();
    }

    [Route(HttpVerbs.Patch, "/diffs/{diff}/update")]
    public async Task Update() {
        UpdateDiffRequest? data = await JsonSerializer
            .DeserializeAsync<UpdateDiffRequest>(Request.InputStream)
        ;

        if (data == null) {
            await SendBadRequest();
            return;
        }

        int diffId;

        try {
            diffId = int.Parse(Route["diff"]);
        } catch {
            await SendBadRequest();
            return;
        }

        FileDiff? diff = Database.Connection.Find<FileDiff>(diffId);

        if (diff == null) {
            await SendNotFound();
            return;
        }

        try {
            diff.Message = data.message ?? "";
            Database.Connection.Update(diff);
        } catch {
            await SendInternalServerError();
            return;
        }

        DataChangeSignal.Notify();
        await SendOk();
    }

    public sealed record RevertDiffRequest(int diffId);

    public sealed record UpdateDiffRequest(string message);
}
