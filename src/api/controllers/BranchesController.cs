using System.Text.Json;
using EmbedIO;
using EmbedIO.Routing;

public class BranchesController : Controller {
    [Route(HttpVerbs.Patch, "/branches/{branch}/rename")]
    public async Task Rename() {
        UpdateBranchRequest? data = await JsonSerializer
            .DeserializeAsync<UpdateBranchRequest>(Request.InputStream)
        ;

        if (data == null || string.IsNullOrWhiteSpace(data.name)) {
            await SendBadRequest();
            return;
        }

        int branchId;

        try {
            branchId = int.Parse(Route["branch"]);
        } catch {
            await SendBadRequest();
            return;
        }

        Branch? branch = Database.Connection.Find<Branch>(branchId);

        if (branch == null) {
            await SendNotFound();
            return;
        }

        try {
            branch.Name = data.name;
            Database.Connection.Update(branch);
        } catch {
            await SendInternalServerError();
            return;
        }

        DataChangeSignal.Notify();
        await SendOk();
    }

    public sealed record UpdateBranchRequest(string name);
}
