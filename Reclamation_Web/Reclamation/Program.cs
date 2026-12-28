using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reclamation;
using Reclamation.Services;
var b = WebApplication.CreateBuilder(args);
b.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
b.Services.AddDbContext<Db>(o => o.UseSqlServer(b.Configuration.GetConnectionString("Sql"), s => s.UseCompatibilityLevel(120)));
b.Services.AddHttpClient<Glpi>();
b.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.LoginPath = "/Compte/Connexion";
    o.ExpireTimeSpan = TimeSpan.FromHours(10);
    // session expirée pendant un envoi : erreur 401 au lieu d'une redirection silencieuse
    o.Events.OnRedirectToLogin = c =>
    {
        if (c.Request.Method == "GET") c.Response.Redirect(c.RedirectUri);
        else c.Response.StatusCode = 401;
        return Task.CompletedTask;
    };
});
b.Services.AddAuthorization(o =>
{
    if (b.Configuration.GetValue<bool>("Auth:Actif"))
        o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});
var app = b.Build();
using (var s = app.Services.CreateScope()) s.ServiceProvider.GetRequiredService<Db>().Database.EnsureCreated();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();
