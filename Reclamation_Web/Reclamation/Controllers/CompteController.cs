using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reclamation.Services;
namespace Reclamation.Controllers;

[AllowAnonymous]
public class CompteController(Glpi glpi) : Controller
{
    async Task<IActionResult> Formulaire(string? erreur, int id = 0)
    {
        var users = new List<Utilisateur>();
        try { users = await glpi.Utilisateurs(); }
        catch (HttpRequestException) { erreur = "GLPI ne répond pas."; }
        ViewBag.Erreur = erreur;
        ViewBag.Id = id;
        return View("Connexion", users);
    }

    public Task<IActionResult> Connexion() => Formulaire(null);

    [HttpPost]
    public async Task<IActionResult> Connexion(int id, string? mdp)
    {
        try
        {
            var u = (await glpi.Utilisateurs()).FirstOrDefault(x => x.Id == id);
            if (u == null || string.IsNullOrEmpty(mdp)) return await Formulaire("Choisissez un utilisateur et saisissez le mot de passe.", id);
            await glpi.Connexion(u.Login, mdp);
            var identite = new ClaimsIdentity(new[] {
                new Claim(ClaimTypes.NameIdentifier, u.Id.ToString()),
                new Claim(ClaimTypes.Name, u.Nom) }, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(new ClaimsPrincipal(identite));
            return RedirectToAction("Index", "Home");
        }
        catch (HttpRequestException ex)
        {
            return await Formulaire(ex.Message.Contains("CREDENTIALS_DISABLED")
                ? "La connexion avec identifiants est désactivée dans GLPI."
                : "Connexion refusée par GLPI.", id);
        }
    }

    [HttpPost]
    public async Task<IActionResult> Deconnexion()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction("Connexion");
    }
}
