using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Reclamation.Services;
namespace Reclamation.Controllers;

public class ParametresController(Db db, IConfiguration cfg, Glpi glpi) : Controller
{
    // Utilisateur : admin / mot de passe : AdminPassword (appsettings.json)
    public override void OnActionExecuting(ActionExecutingContext c)
    {
        var mdp = cfg["AdminPassword"];
        var attendu = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:" + mdp));
        if (string.IsNullOrEmpty(mdp) || Request.Headers.Authorization != attendu)
        {
            Response.Headers.WWWAuthenticate = "Basic realm=\"Parametres\"";
            c.Result = Unauthorized();
        }
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.Mac = Mac.Lire(HttpContext);
        try { ViewBag.Users = await glpi.Utilisateurs(); }
        catch (HttpRequestException) { ViewBag.Users = new List<Utilisateur>(); }
        ViewBag.Postes = await db.Postes.Include(p => p.TypeRecl).ToListAsync();
        return View(await db.Types.ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> Type(string nom)
    {
        if (!string.IsNullOrWhiteSpace(nom))
        {
            db.Types.Add(new TypeRecl { Nom = nom.Trim() });
            await db.SaveChangesAsync();
        }
        return RedirectToAction("Index");
    }

    [HttpPost]
    public async Task<IActionResult> Ajouter(string mac, string? nom, int type, int glpiUser)
    {
        if (glpiUser > 0) nom = (await glpi.Utilisateurs()).FirstOrDefault(u => u.Id == glpiUser)?.Nom;
        mac = (mac ?? "").Trim().ToUpper().Replace(':', '-');
        if (mac.Length == 17 && !string.IsNullOrWhiteSpace(nom) && await db.Types.AnyAsync(t => t.Id == type))
        {
            db.Postes.Add(new Poste { Mac = mac, Nom = nom.Trim(), GlpiUserId = glpiUser, TypeReclId = type });
            await db.SaveChangesAsync();
        }
        return RedirectToAction("Index");
    }

    [HttpPost]
    public async Task<IActionResult> Supprimer(int id)
    {
        await db.Postes.Where(p => p.Id == id).ExecuteDeleteAsync();
        return RedirectToAction("Index");
    }

    public async Task<IActionResult> Export(DateTime? du, DateTime? au)
    {
        var requete = db.Demandes.Include(d => d.TypeRecl).AsQueryable();
        if (du != null)
        {
            var debut = du.Value.Date.ToUniversalTime();
            requete = requete.Where(d => d.CreeLe >= debut);
        }
        if (au != null)
        {
            var fin = au.Value.Date.AddDays(1).ToUniversalTime();   // jour « au » inclus
            requete = requete.Where(d => d.CreeLe < fin);
        }
        var l = await requete.ToListAsync();

        static string Moy(IEnumerable<double> v) => v.Any() ? v.Average().ToString("0.0") : "";
        static string Txt(string? v) => (v ?? "").Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ').TrimStart('=', '+', '-', '@', ' ', '\t');
        static string Heure(DateTime? d) => d?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "";
        static string Nature(int n) => n == 2 ? "Demande" : "Incident";

        var sb = new StringBuilder("Type;Nature;Nombre;Prise en main moyenne (min);Résolution moyenne (min)\n");
        foreach (var g in l.GroupBy(d => new { Type = d.TypeRecl!.Nom, d.Nature }))
        {
            sb.AppendLine(string.Join(';', Txt(g.Key.Type), Nature(g.Key.Nature), g.Count(),
                Moy(g.Where(d => d.PrisLe != null).Select(d => (d.PrisLe!.Value - d.CreeLe).TotalMinutes)),
                Moy(g.Where(d => d.ResoluLe != null).Select(d => (d.ResoluLe!.Value - d.CreeLe).TotalMinutes))));
        }

        sb.AppendLine().AppendLine("Type;Nature;Demandeur;Message;Technicien;Solution;Créée le;Prise le;Résolue le;Clôturée le;Durée de résolution (min)");
        foreach (var d in l.OrderBy(d => d.Id))
            sb.AppendLine(string.Join(';', Txt(d.TypeRecl!.Nom), Nature(d.Nature), Txt(d.Expediteur), Txt(d.Message), Txt(d.Technicien), Txt(d.Solution),
                Heure(d.CreeLe), Heure(d.PrisLe), Heure(d.ResoluLe), Heure(d.ClotureLe),
                d.ResoluLe == null ? "" : (d.ResoluLe.Value - d.CreeLe).TotalMinutes.ToString("0")));

        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", "reclamations.csv");
    }
}