using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Reclamation.Services;

public record Utilisateur(int Id, string Nom);
public record Lieu(int Id, string Nom);

public class Glpi(HttpClient http, IConfiguration cfg)
{
    bool Actif => cfg.GetValue<bool>("Glpi:Actif");

    async Task<JsonElement> Send(HttpMethod method, string path, object? body, string header, string value)
    {
        var request = new HttpRequestMessage(method, cfg["Glpi:Url"] + path);
        request.Headers.Add("App-Token", cfg["Glpi:AppToken"]);
        request.Headers.TryAddWithoutValidation(header, value);
        if (body != null)
        {
            request.Content = JsonContent.Create(new { input = body });
            await request.Content.LoadIntoBufferAsync();
        }
        var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"GLPI {(int)response.StatusCode} : {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    async Task<JsonElement> Session(HttpMethod method, string path, object? body = null)
    {
        var init = await Send(HttpMethod.Get, "initSession", null, "Authorization", "user_token " + cfg["Glpi:UserToken"]);
        return await Send(method, path, body, "Session-Token", init.GetProperty("session_token").GetString()!);
    }

    // Utilisateurs GLPI actifs, triés par nom
    public async Task<List<Utilisateur>> Utilisateurs()
    {
        if (!Actif) return new();
        var liste = await Session(HttpMethod.Get, "User?range=0-999");
        return liste.EnumerateArray()
            .Where(u => u.GetProperty("is_active").ToString() == "1" && u.GetProperty("is_deleted").ToString() != "1")
            .Select(u =>
            {
                var nom = $"{u.GetProperty("realname").GetString()} {u.GetProperty("firstname").GetString()}".Trim();
                return new Utilisateur(u.GetProperty("id").GetInt32(), nom != "" ? nom : u.GetProperty("name").GetString() ?? "");
            })
            .OrderBy(u => u.Nom).ToList();
    }

    public async Task<List<Lieu>> Lieux()
    {
        if (!Actif) return new();
        var liste = await Session(HttpMethod.Get, "Location?range=0-999");
        return liste.EnumerateArray()
            .Select(l => new Lieu(l.GetProperty("id").GetInt32(), WebUtility.HtmlDecode(l.GetProperty("completename").GetString() ?? "")))
            .OrderBy(l => l.Nom).ToList();
    }

    // Avant la solution : technicien attribué, TTO, TTR et lieu de résolution
    public async Task Completer(int id, int technicien, DateTime prisLe, DateTime resoluLe, int lieu)
    {
        if (!Actif || id == 0) return;
        if (technicien > 0)
        {
            try { await Session(HttpMethod.Post, "Ticket_User", new { tickets_id = id, users_id = technicien, type = 2 }); }
            catch (HttpRequestException) { /* déjà attribué */ }
        }
        var champs = new Dictionary<string, object>
        {
            ["time_to_own"] = prisLe.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
            ["time_to_resolve"] = resoluLe.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
        };
        if (lieu > 0) champs["locations_id"] = lieu;
        await Session(HttpMethod.Put, $"Ticket/{id}", champs);
    }

    public async Task<int> Creer(string titre, string contenu, int demandeur, int[] observateurs, int nature, int lieu)
    {
        if (!Actif) return 0;
        var result = await Session(HttpMethod.Post, "Ticket", new
        {
            name = titre, content = WebUtility.HtmlEncode(contenu), type = nature == 2 ? 2 : 1, locations_id = lieu,
            _users_id_requester = demandeur, _users_id_observer = observateurs
        });
        return result.GetProperty("id").GetInt32();
    }

    // L'ajout d'une solution passe le ticket en « Résolu »
    public async Task Resoudre(int id, string tech)
    {
        if (!Actif || id == 0) return;
        await Session(HttpMethod.Post, "ITILSolution",
            new { itemtype = "Ticket", items_id = id, content = WebUtility.HtmlEncode("Résolu par " + tech) });
    }

    public async Task Cloturer(int id)
    {
        if (!Actif || id == 0) return;
        await Session(HttpMethod.Put, $"Ticket/{id}", new { status = 6 });
    }
}
