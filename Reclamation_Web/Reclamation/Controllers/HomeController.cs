using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reclamation.Services;
using System.Security.Claims;
namespace Reclamation.Controllers;
public class HomeController(Db db, Glpi glpi) : Controller
{
    string? MacClient => Mac.Lire(HttpContext);

    // Appelé par le pop-up : mémorise la MAC du PC dans le navigateur
    [AllowAnonymous]
    public IActionResult Identifier(string mac)
    {
        Response.Cookies.Append("mac", mac ?? "", new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), HttpOnly = true, SameSite = SameSiteMode.Lax });
        return RedirectToAction("Index");
    }

    public async Task<IActionResult> Index()
    {
        ViewBag.Mac = MacClient;
        // la page reste accessible même si GLPI ne répond pas
        try { ViewBag.Users = await glpi.Utilisateurs(); }
        catch (HttpRequestException) { ViewBag.Users = new List<Utilisateur>(); }
        try { ViewBag.Lieux = await glpi.Lieux(); }
        catch (HttpRequestException) { ViewBag.Lieux = new List<Lieu>(); }
        return View(await db.Types.ToListAsync());
    }

    [AllowAnonymous]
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
            statut = d.Statut.ToString(), d.Solution, d.Justification,
            duree = d.ResoluLe == null ? null : Duree(d.ResoluLe.Value - d.CreeLe), tech = mes.Contains(d.TypeReclId), mien = d.MacExpediteur == mac }));
    }

    static string Duree(TimeSpan t) => $"{(int)t.TotalHours} h {t.Minutes:00} min";

    [HttpPost]
    public async Task<IActionResult> Envoyer(int type, int demandeur, int[] observateurs, string message, int nature, int lieu)
    {
        if (User.Identity?.IsAuthenticated == true)
            demandeur = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var mac = MacClient;
        var t = await db.Types.FindAsync(type);
        var nom = (await glpi.Utilisateurs()).FirstOrDefault(u => u.Id == demandeur)?.Nom;
        if (mac == null || t == null || nom == null || string.IsNullOrWhiteSpace(message))
            return BadRequest("Champs manquants ou adresse MAC introuvable.");
        var id = await glpi.Creer($"[{t.Nom}] Réclamation de {nom}", message, demandeur, observateurs, nature, lieu);
        db.Demandes.Add(new Demande { TypeReclId = type, Nature = nature, Expediteur = nom, MacExpediteur = mac, Message = message, GlpiId = id });
        await db.SaveChangesAsync();
        return Ok();
    }

    [HttpPost]
    public async Task<IActionResult> Agir(int id, string action2, string? solution, int lieu)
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
        if (action2 == "attendre" && p != null && d.Statut == Statut.Pris)
        {
            if (string.IsNullOrWhiteSpace(solution)) return BadRequest("La justification est obligatoire.");
            try { await glpi.Attendre(d.GlpiId, p.Nom + " : " + solution.Trim()); }
            catch (HttpRequestException ex) { return BadRequest(ex.Message); }
            d.Justification = solution.Trim(); d.Statut = Statut.Attente;
        }
        else if (action2 == "reprendre" && p != null && d.Statut == Statut.Attente)
        {
            try { await glpi.Reprendre(d.GlpiId); }
            catch (HttpRequestException ex) { return BadRequest(ex.Message); }
            d.Statut = Statut.Pris;
        }
        else if (action2 == "resoudre" && p != null && d.Statut == Statut.Pris)
        {
            if (string.IsNullOrWhiteSpace(solution)) return BadRequest("Indiquez ce que vous avez fait.");
            d.Solution = solution.Trim();
            var fin = DateTime.UtcNow;
            try
            {
                await glpi.Completer(d.GlpiId, p.GlpiUserId, d.PrisLe ?? fin, fin, lieu);
                await glpi.Resoudre(d.GlpiId, p.Nom + " : " + d.Solution);
            }
            catch (HttpRequestException ex) { return BadRequest(ex.Message); }
            d.Statut = Statut.Resolu; d.ResoluLe = fin;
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
