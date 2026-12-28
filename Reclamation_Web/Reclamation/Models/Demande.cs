namespace Reclamation;
public class Demande
{
    public int Id { get; set; }
    public int TypeReclId { get; set; }
    public TypeRecl? TypeRecl { get; set; }
    public string Expediteur { get; set; } = "";
    public string MacExpediteur { get; set; } = "";
    public string Message { get; set; } = "";
    public string? Technicien { get; set; }
    public int GlpiId { get; set; }
    public Statut Statut { get; set; }
    public DateTime CreeLe { get; set; } = DateTime.UtcNow;
    public DateTime? PrisLe { get; set; }
    public DateTime? ResoluLe { get; set; }
    public DateTime? ClotureLe { get; set; }
    public string? Solution { get; set; }
    public string? Justification { get; set; }
    public int Nature { get; set; } = 1;
}
