using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reclamation.Services;
namespace Reclamation.Controllers;
public class HomeController(Db db, Glpi glpi) : Controller
{
    string? MacClient => Mac.Lire(HttpContext);

    // Appelé par le pop-up : mémorise la MAC du PC dans le navigateur
    public IActionResult Identifier(string mac)
    {
        Response.Cookies.Append("mac", mac ?? "", new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true, SameSite = SameSiteMode.Lax });
        return RedirectToAction("Index");
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.Mac = MacClient;
        return View(await db.Types.ToListAsync());
    }

    public async Task<IActionResult> Liste()
    {
        var mac = MacClient;
        if (mac == null) return Json(Array.Empty<object>());
        var mes = await db.Postes.Where(p => p.Mac == mac).Select(p => p.TypeReclId).ToListAsync();
        var l = await db.Demandes.Include(d => d.TypeRecl)
            .Where(d => d.Statut != Statut.Cloture && (d.MacExpediteur == mac || mes.Contains(d.TypeReclId)))
            .OrderByDescending(d => d.Id).ToListAsync();
        return Json(l.Select(d => new {
            d.Id, type = d.TypeRecl!.Nom, d.Expediteur, d.Message, d.Technicien, d.GlpiId,
            statut = d.Statut.ToString(), d.Solution,
            duree = d.ResoluLe == null ? null : Duree(d.ResoluLe.Value - d.CreeLe), tech = mes.Contains(d.TypeReclId), mien = d.MacExpediteur == mac }));
    }

    static string Duree(TimeSpan t) => $"{(int)t.TotalHours} h {t.Minutes:00} min";

    [HttpPost]
    public async Task<IActionResult> Envoyer(int type, string nom, string message)
    {
        var mac = MacClient;
        var t = await db.Types.FindAsync(type);
        if (mac == null || t == null || string.IsNullOrWhiteSpace(nom) || string.IsNullOrWhiteSpace(message))
            return BadRequest("Champs manquants ou adresse MAC introuvable.");
        var id = await glpi.Creer($"[{t.Nom}] Réclamation de {nom}", message);
        db.Demandes.Add(new Demande { TypeReclId = type, Expediteur = nom, MacExpediteur = mac, Message = message, GlpiId = id });
        await db.SaveChangesAsync();
        return Ok();
    }

    [HttpPost]
    public async Task<IActionResult> Agir(int id, string action2, string? solution)
    {
        var mac = MacClient;
        var d = await db.Demandes.FindAsync(id);
        if (mac == null || d == null) return NotFound();
        var p = await db.Postes.FirstOrDefaultAsync(x => x.Mac == mac && x.TypeReclId == d.TypeReclId);
        if (action2 == "prendre" && p != null)
        {
            // mise à jour atomique : un seul technicien peut prendre la demande
            var n = await db.Demandes.Where(x => x.Id == id && x.Statut == Statut.Nouveau)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.Statut, Statut.Pris)
                    .SetProperty(x => x.Technicien, p.Nom).SetProperty(x => x.PrisLe, DateTime.UtcNow));
            return n == 1 ? Ok() : Conflict("Demande déjà prise.");
        }
        if (action2 == "resoudre" && p != null && d.Statut == Statut.Pris)
        {
            if (string.IsNullOrWhiteSpace(solution)) return BadRequest("Indiquez ce que vous avez fait.");
            d.Solution = solution.Trim();
            await glpi.Resoudre(d.GlpiId, p.Nom + " : " + d.Solution);
            d.Statut = Statut.Resolu; d.ResoluLe = DateTime.UtcNow;
        }
        else if (action2 == "cloturer" && d.MacExpediteur == mac && d.Statut == Statut.Resolu)
        {
            await glpi.Cloturer(d.GlpiId);
            d.Statut = Statut.Cloture; d.ClotureLe = DateTime.UtcNow;
        }
        else return BadRequest("Action non autorisée.");
        await db.SaveChangesAsync();
        return Ok();
    }
}
