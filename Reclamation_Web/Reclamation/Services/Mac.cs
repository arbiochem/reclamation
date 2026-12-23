using System.Net;
using System.Runtime.InteropServices;

namespace Reclamation.Services;

public static class Mac
{
    [DllImport("iphlpapi.dll")]
    static extern int SendARP(uint dest, uint src, byte[] mac, ref int len);

    public static string? Lire(HttpContext c)
    {
        // 1. MAC envoyées par le pop-up (en-tête) ou mémorisées dans le navigateur (cookie)
        string? recu = c.Request.Headers["X-Mac"].FirstOrDefault() ?? c.Request.Cookies["mac"];
        if (!string.IsNullOrWhiteSpace(recu))
        {
            var liste = recu.ToUpperInvariant().Replace(':', '-').Split(',', StringSplitOptions.RemoveEmptyEntries);
            var db = c.RequestServices.GetRequiredService<Db>();
            // un PC a plusieurs cartes : on garde celle enregistrée dans Paramètres
            return db.Postes.Select(p => p.Mac).AsEnumerable().FirstOrDefault(m => liste.Contains(m)) ?? liste.FirstOrDefault();
        }

        var ip = c.Connection.RemoteIpAddress;
        if (ip == null) return null;
        var mac = new byte[6];
        var len = 6;
        // 2. même sous-réseau : ARP ; sinon on identifie le poste par son IP
        return SendARP(BitConverter.ToUInt32(ip.MapToIPv4().GetAddressBytes()), 0, mac, ref len) == 0
            ? BitConverter.ToString(mac) : "IP-" + ip.MapToIPv4();
    }
}
