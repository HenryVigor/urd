using EmbedIO;
using EmbedIO.Routing;

public class ChangesController : Controller {
    [Route(HttpVerbs.Get, "/changes")]
    public async Task Wait() {
        if (!long.TryParse(Request.QueryString["since"], out long since)) {
            await SendBadRequest("A valid change version is required.");
            return;
        }

        long version = await DataChangeSignal.WaitForChange(since);
        await SendJson(new { version });
    }
}
