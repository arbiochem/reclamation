using System.Net;
using System.Text.Json;
namespace Reclamation.Services;
public class Glpi(HttpClient http, IConfiguration cfg)
{
    async Task<JsonElement> Send(HttpMethod m, string path, object? body, string header, string value)
    {
        var r = new HttpRequestMessage(m, cfg["Glpi:Url"] + path);
        r.Headers.Add("App-Token", cfg["Glpi:AppToken"]);
        r.Headers.TryAddWithoutValidation(header, value);
        if (body != null) r.Content = JsonContent.Create(new { input = body });
        var res = await http.SendAsync(r);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }
    async Task<JsonElement> Session(HttpMethod m, string path, object body)
    {
        var s = (await Send(HttpMethod.Get, "initSession", null, "Authorization", "user_token " + cfg["Glpi:UserToken"])).GetProperty("session_token").GetString()!;
        return await Send(m, path, body, "Session-Token", s);
    }
    bool Actif => cfg.GetValue<bool>("Glpi:Actif");

    public async Task<int> Creer(string titre, string contenu) => !Actif ? 0 :
        (await Session(HttpMethod.Post, "Ticket", new { name = titre, content = WebUtility.HtmlEncode(contenu), type = 1 })).GetProperty("id").GetInt32();

    public Task Resoudre(int id, string tech) => !Actif || id == 0 ? Task.CompletedTask :
        Session(HttpMethod.Post, "ITILSolution",
            new { itemtype = "Ticket", items_id = id, content = WebUtility.HtmlEncode("Résolu par " + tech) });

    public Task Cloturer(int id) => !Actif || id == 0 ? Task.CompletedTask :
        Session(HttpMethod.Put, $"Ticket/{id}", new { status = 6 });
}
