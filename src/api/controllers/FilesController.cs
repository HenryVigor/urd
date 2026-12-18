using System.Text.Json;
using EmbedIO;
using EmbedIO.Routing;
using SQLiteNetExtensions.Extensions;

public class FilesController : Controller {
    [Route(HttpVerbs.Patch, "/files/{file}/rename")]
    public async Task Rename() {
        UpdateFileRequest? data = await JsonSerializer
            .DeserializeAsync<UpdateFileRequest>(Request.InputStream)
        ;

        if (data == null || string.IsNullOrWhiteSpace(data.name)) {
            await SendBadRequest();
            return;
        }

        int fileId;

        try {
            fileId = int.Parse(Route["file"]);
        } catch {
            await SendBadRequest();
            return;
        }

        File? file = Database.Connection.Find<File>(fileId);

        if (file == null) {
            await SendNotFound();
            return;
        }

        try {
            file.Name = data.name;
            Database.Connection.Update(file);
        } catch {
            await SendInternalServerError();
            return;
        }

        DataChangeSignal.Notify();
        await SendOk();
    }

    [Route(HttpVerbs.Post, "/files/{file}/restore")]
    public async Task Restore() {
        int fileId;

        try {
            fileId = int.Parse(Route["file"]);
        } catch {
            await SendBadRequest();
            return;
        }

        File? file = Database.Connection.Find<File>(fileId);

        if (file == null) {
            await SendNotFound();
            return;
        }

        try {
            await Backup.Restore(file);
        } catch (Exception e) {
            await SendInternalServerError(e);
            return;
        }

        await SendOk();
    }

    [Route(HttpVerbs.Get, "/files/{file}")]
    public async Task Show() {
        int fileId;

        try {
            fileId = int.Parse(Route["file"]);
        } catch {
            await SendBadRequest();
            return;
        }

        File? file = Database.Connection.FindWithChildren<File>(fileId);

        if (file == null) {
            await SendNotFound();
            return;
        }

        if (file.Diffs == null) {
            await SendInternalServerError(new Exception(
                "Something went wrong retrieving the file's diffs"
            ));
            return;
        }

        Branch[] branches;
        if (file.Diffs.Length != 0) {
            string diffIds = string.Join(',', file.Diffs.Select(diff => diff.Id));
            string query = "SELECT branches.* " +
                "FROM branches " +
                "JOIN file_diffs ON file_diffs.id = branches.first_diff_id " +
                $"WHERE branches.first_diff_id IN ({diffIds}) " +
                "ORDER BY file_diffs.created_at"
            ;
            branches = Database.Connection.Query<Branch>(query).ToArray();
        } else branches = [];

        await SendJson(new { file });
    }

    [Route(HttpVerbs.Delete, "/files/{file}")]
    public async Task Destroy() {
        int fileId;

        try {
            fileId = int.Parse(Route["file"]);
        } catch {
            await SendBadRequest();
            return;
        }

        File? file = Database.Connection.Find<File>(fileId);

        if (file == null) {
            await SendNotFound();
            return;
        }

        if (!file.Archived) {
            await SendBadRequest();
            return;
        }

        try {
            Backup.Delete(file);
        } catch {
            await SendInternalServerError();
            return;
        }

        await SendOk();
    }

    public sealed record UpdateFileRequest(string name);
}
