using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Web;

namespace TestProject;

// Pretends to be Auth0. Nothing leaves your computer
public class FakeAuth0 : HttpMessageHandler
{
    private readonly Lock _lock = new();
    public List<JsonObject> Users { get; } = [];
    public List<JsonObject> Patches { get; } = [];
    public List<string> Requests { get; } = [];
    public bool IsDown { get; set; }

    public void AddUser(string id, string email, object metadata = null) =>
        Users.Add(JsonSerializer.SerializeToNode(new { user_id = id, email, user_metadata = metadata }).AsObject());

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (_lock)
        {
            Requests.Add($"{request.Method} {request.RequestUri.PathAndQuery}");
            if (IsDown)
                return Respond(HttpStatusCode.ServiceUnavailable, new { });

            var id = Uri.UnescapeDataString(request.RequestUri.AbsolutePath["/api/v2/users".Length..].TrimStart('/'));
            if (id == "")
            {
                var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
                var pageSize = int.Parse(query["per_page"] ?? "50");
                return Respond(HttpStatusCode.OK, Users.Skip(int.Parse(query["page"] ?? "0") * pageSize).Take(pageSize));
            }

            var user = Users.Find(user => (string)user["user_id"] == id);
            if (request.Method == HttpMethod.Delete)
            {
                Users.Remove(user);
                return new HttpResponseMessage(HttpStatusCode.NoContent) { RequestMessage = request };
            }
            if (user == null)
                return Respond(HttpStatusCode.NotFound, new { });
            if (request.Method == HttpMethod.Patch)
                Patches.Add(JsonNode.Parse(body).AsObject());
            return Respond(HttpStatusCode.OK, user);
        }

        HttpResponseMessage Respond(HttpStatusCode status, object content) => new(status)
        {
            RequestMessage = request,
            Content = new StringContent(JsonSerializer.Serialize(content), Encoding.UTF8, "application/json")
        };
    }
}
