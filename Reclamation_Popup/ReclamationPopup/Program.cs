using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.NetworkInformation;

using var unique = new Mutex(true, "ReclamationPopup", out var premier);
if (!premier) return;
ApplicationConfiguration.Initialize();
var config = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "serveur.txt"));
var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
var macs = string.Join(",", NetworkInterface.GetAllNetworkInterfaces()
    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
    .Select(n => n.GetPhysicalAddress().GetAddressBytes())
    .Where(b => b.Length == 6)
    .Select(b => BitConverter.ToString(b)));
if (config.Length > 2 && !string.IsNullOrWhiteSpace(config[2]))
    macs = config[2].Trim().ToUpperInvariant().Replace(':', '-');

http.DefaultRequestHeaders.Add("X-Mac", macs);
var ouvertes = new List<Form>();
HashSet<string>? vus = null;

void Ouvrir() => Process.Start(new ProcessStartInfo(config[1].Trim().TrimEnd('/') + "/Home/Identifier?mac=" + macs) { UseShellExecute = true });
var icone = new NotifyIcon { Icon = SystemIcons.Information, Visible = true, Text = "Réclamations", ContextMenuStrip = new() };
icone.ContextMenuStrip.Items.Add("Ouvrir l'application", null, (_, _) => Ouvrir());
icone.ContextMenuStrip.Items.Add("Mes adresses MAC", null, (_, _) => MessageBox.Show(macs.Replace(",", "\n"), "Adresses MAC de ce PC"));
icone.ContextMenuStrip.Items.Add("Quitter", null, (_, _) => { icone.Visible = false; Application.Exit(); });

void Placer()
{
    var zone = Screen.PrimaryScreen!.WorkingArea;
    var bas = zone.Bottom;
    foreach (var f in ouvertes) { bas -= f.Height + 8; f.Location = new Point(zone.Right - f.Width - 8, bas); }
}

var minuteur = new System.Windows.Forms.Timer { Interval = 1000 };
minuteur.Tick += async (_, _) =>
{
    minuteur.Stop();
    minuteur.Interval = 5000;
    try
    {
        var liste = await http.GetFromJsonAsync<List<Demande>>(config[0].Trim().TrimEnd('/') + "/Home/Liste") ?? new();
        // au démarrage : seulement les demandes en attente pour ce technicien
        var nouvelles = liste.Where(d => vus == null ? d.Tech && d.Statut == "Nouveau" : !vus.Contains(d.Id + d.Statut)).ToList();
        vus = liste.Select(d => d.Id + d.Statut).ToHashSet();
        foreach (var d in nouvelles)
        {
            if (ouvertes.Count >= 4) ouvertes[0].Close();
            var p = new Popup(d, Ouvrir);
            p.FormClosed += (_, _) => { ouvertes.Remove(p); Placer(); };
            ouvertes.Add(p); Placer(); p.Show();
        }
        if (nouvelles.Count > 0) System.Media.SystemSounds.Exclamation.Play();
        icone.Text = "Réclamations : connecté";
    }
    catch { icone.Text = "Réclamations : serveur injoignable"; }
    minuteur.Start();
};
minuteur.Start();
Application.Run();

record Demande(int Id, string Type, string Expediteur, string Message, string? Technicien, string Statut, bool Tech);

class Popup : Form
{
    protected override bool ShowWithoutActivation => true;
    public Popup(Demande d, Action ouvrir)
    {
        FormBorderStyle = FormBorderStyle.FixedToolWindow; StartPosition = FormStartPosition.Manual;
        TopMost = true; ShowInTaskbar = false; BackColor = Color.White;
        Text = $"{d.Type} : {d.Expediteur}"; ClientSize = new Size(340, 150); Font = new Font("Segoe UI", 10);
        var etat = d.Statut switch { "Pris" => "Prise en main par " + d.Technicien, "Resolu" => "Résolue par " + d.Technicien, _ => "En attente" };
        var texte = new Label { Text = $"{etat}\n\n{d.Message}", Dock = DockStyle.Fill, Padding = new Padding(12), AutoEllipsis = true };
        var bouton = new Button { Text = "Ouvrir", Dock = DockStyle.Bottom, Height = 36, FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(15, 118, 110), ForeColor = Color.White };
        bouton.Click += (_, _) => { ouvrir(); Close(); };
        Controls.Add(texte); Controls.Add(bouton);
    }
}
